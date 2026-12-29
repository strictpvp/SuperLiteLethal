using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>Removes Debug.Log calls together with the code that builds their argument. Warnings and errors are kept.</summary>
    public static class DebugLogStripper
    {
        private static readonly HashSet<string> PureMethods = new HashSet<string>
        {
            "ToString", "Concat", "Format", "Distance", "Angle", "Linecast", "GetComponent"
        };

        private static readonly string[] RepeatedMethods = { "Update", "LateUpdate", "FixedUpdate", "DoAIInterval" };

        /// <summary>Types that log from methods that run every frame or AI interval.</summary>
        private static readonly Type[] RepeatedLoggers =
        {
            typeof(BaboonBirdAI), typeof(BridgeTrigger), typeof(BushWolfEnemy), typeof(ButlerEnemyAI), typeof(CadaverBloomAI),
            typeof(CaveDwellerPhysicsProp), typeof(CrawlerAI), typeof(DepositItemsDesk), typeof(FlowermanAI), typeof(ForestGiantAI),
            typeof(HauntedMaskItem), typeof(HoarderBugAI), typeof(ItemDropship), typeof(KiwiBabyItem), typeof(LassoManAI),
            typeof(MineshaftElevatorController), typeof(RedLocustBees), typeof(SoundManager), typeof(SprayPaintItem), typeof(Turret),
            typeof(VehicleController)
        };

        public static void PatchRepeatedMethods(Harmony harmony)
        {
            foreach (Type type in RepeatedLoggers)
            {
                foreach (string name in RepeatedMethods)
                {
                    MethodInfo method = AccessTools.DeclaredMethod(type, name);
                    if (method == null) continue;
                    try
                    {
                        PatchIfLogging(harmony, method);
                    }
                    catch (Exception e)
                    {
                        Plugin.Log?.LogWarning($"Logs in {type.Name}.{name} were kept: {e.Message}");
                    }
                }
            }
        }

        public static void Patch(Harmony harmony, params Type[] types)
        {
            foreach (Type type in types)
            {
                foreach (MethodInfo method in AccessTools.GetDeclaredMethods(type))
                {
                    PatchIfLogging(harmony, method);
                }
            }
        }

        private static void PatchIfLogging(Harmony harmony, MethodInfo method)
        {
            if (method.GetMethodBody() == null || method.ContainsGenericParameters) return;
            if (!PatchProcessor.GetOriginalInstructions(method).Any(IsLog)) return;
            // Remove the logs after other mods that search the original code have finished.
            harmony.Patch(method, transpiler: new HarmonyMethod(typeof(DebugLogStripper), nameof(Strip)) { priority = Priority.Last });
        }

        public static IEnumerable<CodeInstruction> Strip(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            for (int i = code.Count - 1; i >= 0; i--)
            {
                if (!IsLog(code[i])) continue;
                int argumentCount = ((MethodInfo)code[i].operand).GetParameters().Length;
                int start = FindArgumentStart(code, i, argumentCount);
                if (start >= 0)
                {
                    var nop = new CodeInstruction(OpCodes.Nop) { labels = code[start].labels };
                    code.RemoveRange(start, i - start + 1);
                    code.Insert(start, nop);
                    i = start;
                    continue;
                }
                // If the argument has branches or side effects, keep computing it and drop only the output.
                code[i].opcode = OpCodes.Pop;
                code[i].operand = null;
                if (argumentCount == 2) code.Insert(i + 1, new CodeInstruction(OpCodes.Pop));
            }
            return code;
        }

        public static bool IsLog(CodeInstruction instruction)
        {
            return instruction.operand is MethodInfo method && method.DeclaringType == typeof(Debug) && method.Name == nameof(Debug.Log);
        }

        /// <summary>Walks back from the call to the instruction that starts building the argument. -1 if it cannot be removed safely.</summary>
        private static int FindArgumentStart(List<CodeInstruction> code, int callIndex, int argumentCount)
        {
            if (code[callIndex].labels.Count > 0 || code[callIndex].blocks.Count > 0) return -1;
            int needed = argumentCount;
            for (int i = callIndex - 1; i >= 0; i--)
            {
                CodeInstruction instruction = code[i];
                if (instruction.blocks.Count > 0 || !TryGetStackChange(instruction, out int pops, out int pushes)) return -1;
                if (pushes > needed) return -1;
                needed += pops - pushes;
                if (needed == 0) return i;
                if (instruction.labels.Count > 0) return -1;
            }
            return -1;
        }

        private static bool TryGetStackChange(CodeInstruction instruction, out int pops, out int pushes)
        {
            pops = 0;
            pushes = 0;
            OpCode opcode = instruction.opcode;
            if (instruction.operand is MethodInfo method && (opcode == OpCodes.Call || opcode == OpCodes.Callvirt))
            {
                if (!IsPure(method)) return false;
                pops = method.GetParameters().Length + (method.IsStatic ? 0 : 1);
                pushes = method.ReturnType == typeof(void) ? 0 : 1;
                return pushes == 1;
            }
            if (opcode.FlowControl != FlowControl.Next) return false;
            if (opcode.StackBehaviourPush == StackBehaviour.Push0 && opcode != OpCodes.Stelem_Ref) return false;
            pops = CountPops(opcode.StackBehaviourPop);
            pushes = opcode.StackBehaviourPush == StackBehaviour.Push1_push1 ? 2 : 1;
            return pops >= 0;
        }

        private static bool IsPure(MethodInfo method)
        {
            return PureMethods.Contains(method.Name)
                || method.Name.StartsWith("get_", StringComparison.Ordinal)
                || method.Name.StartsWith("op_", StringComparison.Ordinal);
        }

        private static int CountPops(StackBehaviour behaviour)
        {
            switch (behaviour)
            {
                case StackBehaviour.Pop0:
                    return 0;
                case StackBehaviour.Pop1:
                case StackBehaviour.Popi:
                case StackBehaviour.Popref:
                    return 1;
                case StackBehaviour.Pop1_pop1:
                case StackBehaviour.Popi_pop1:
                case StackBehaviour.Popi_popi:
                case StackBehaviour.Popi_popi8:
                case StackBehaviour.Popi_popr4:
                case StackBehaviour.Popi_popr8:
                case StackBehaviour.Popref_pop1:
                case StackBehaviour.Popref_popi:
                    return 2;
                case StackBehaviour.Popref_popi_popref:
                case StackBehaviour.Popref_popi_pop1:
                    return 3;
                default:
                    return -1;
            }
        }
    }
}
