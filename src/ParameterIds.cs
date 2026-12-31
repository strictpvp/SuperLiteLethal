using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>Resolve literal animator and material names once while patching frequently called methods.</summary>
    public static class ParameterIds
    {
        public static void Patch(Harmony harmony)
        {
            var patch = new HarmonyMethod(typeof(ParameterIds), nameof(Replace)) { priority = Priority.Last };
            foreach (Type type in new[] { typeof(PlayerControllerB), typeof(GiantKiwiAI), typeof(PumaAI), typeof(ButlerEnemyAI),
                typeof(CadaverBloomAI), typeof(MaskedPlayerEnemy), typeof(BaboonBirdAI), typeof(MouthDogAI),
                typeof(NutcrackerEnemyAI), typeof(ExtensionLadderItem), typeof(BlobAI), typeof(HUDManager) })
            {
                harmony.Patch(AccessTools.DeclaredMethod(type, "Update"), transpiler: patch);
            }
            foreach (Type type in new[] { typeof(GiantKiwiAI), typeof(BaboonBirdAI), typeof(MaskedPlayerEnemy) })
                harmony.Patch(AccessTools.DeclaredMethod(type, "DoAIInterval"), transpiler: patch);
        }

        public static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            for (int i = 2; i < code.Count; i++)
            {
                CodeInstruction call = code[i];
                if (call.opcode != OpCodes.Callvirt || !(call.operand is MethodInfo method)) continue;
                Type type = method.DeclaringType;
                if (type != typeof(Animator) && type != typeof(Material)) continue;
                if (method.Name != "SetBool" && method.Name != "SetFloat" && method.Name != "SetInteger") continue;
                var args = method.GetParameters();
                if (args.Length != 2 || args[0].ParameterType != typeof(string)) continue;
                int index = FindName(code, i);
                if (index < 0) continue;
                MethodInfo replacement = type.GetMethod(method.Name, new[] { typeof(int), args[1].ParameterType });
                if (replacement == null) continue;
                CodeInstruction literal = code[index];
                string name = (string)literal.operand;
                literal.operand = type == typeof(Animator) ? Animator.StringToHash(name) : Shader.PropertyToID(name);
                literal.opcode = OpCodes.Ldc_I4;
                call.operand = replacement;
            }
            return code;
        }

        // Accept only a straight-line load of one value. No branches may enter with a string on the stack.
        private static int FindName(List<CodeInstruction> code, int end)
        {
            if (code[end].labels.Count != 0 || code[end].blocks.Count != 0) return -1;
            for (int i = end - 1; i > 0; i--)
            {
                CodeInstruction op = code[i];
                if (op.labels.Count != 0 || op.blocks.Count != 0) return -1;
                if (op.opcode == OpCodes.Ldfld) continue;
                if (op.opcode.StackBehaviourPop != StackBehaviour.Pop0 || op.opcode.StackBehaviourPush == StackBehaviour.Push0) return -1;
                return code[i - 1].opcode == OpCodes.Ldstr ? i - 1 : -1;
            }
            return -1;
        }
    }
}
