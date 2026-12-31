using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>Use the boolean physics query only when the hit local has no other users.</summary>
    public static class OcclusionQueries
    {
        private static readonly MethodInfo detailed = AccessTools.Method(typeof(Physics), nameof(Physics.Linecast),
            new[] { typeof(Vector3), typeof(Vector3), typeof(RaycastHit).MakeByRefType(), typeof(int), typeof(QueryTriggerInteraction) });
        private static readonly MethodInfo blocked = AccessTools.Method(typeof(Physics), nameof(Physics.Linecast),
            new[] { typeof(Vector3), typeof(Vector3), typeof(int), typeof(QueryTriggerInteraction) });

        public static void Patch(Harmony harmony)
        {
            var patch = new HarmonyMethod(typeof(OcclusionQueries), nameof(Replace)) { priority = Priority.Last };
            harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyAI), "CheckLineOfSightForPosition"), transpiler: patch);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(OccludeAudio), "Update"), transpiler: patch);
        }

        public static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            // Both v81 methods use local 1 exclusively as an out parameter. Validate every use before editing any.
            var calls = new List<(int address, int call)>();
            for (int i = 0; i < code.Count; i++)
            {
                CodeInstruction op = code[i];
                if (op.opcode == OpCodes.Ldloc_1 || op.opcode == OpCodes.Stloc_1) return code;
                if (op.opcode.OperandType != OperandType.InlineVar && op.opcode.OperandType != OperandType.ShortInlineVar) continue;
                if (!(op.operand is LocalBuilder local))
                {
                    if (op.opcode == OpCodes.Ldloc || op.opcode == OpCodes.Ldloc_S || op.opcode == OpCodes.Ldloca ||
                        op.opcode == OpCodes.Ldloca_S || op.opcode == OpCodes.Stloc || op.opcode == OpCodes.Stloc_S) return code;
                    continue;
                }
                if (local.LocalIndex != 1) continue;
                if (local.LocalType != typeof(RaycastHit) || (op.opcode != OpCodes.Ldloca_S && op.opcode != OpCodes.Ldloca)) return code;
                int end = i + 3;
                if (end >= code.Count) return code;
                if (!code[i + 1].LoadsConstant(256))
                {
                    end++;
                    if (end >= code.Count || !code[i + 1].Calls(AccessTools.PropertyGetter(typeof(StartOfRound), "Instance")) ||
                        !code[i + 2].LoadsField(AccessTools.Field(typeof(StartOfRound), "collidersAndRoomMaskAndDefault"))) return code;
                }
                if (!code[end - 1].LoadsConstant((int)QueryTriggerInteraction.Ignore) || !code[end].Calls(detailed)) return code;
                for (int j = i + 1; j <= end; j++)
                    if (code[j].labels.Count != 0 || code[j].blocks.Count != 0) return code;
                calls.Add((i, end));
            }
            foreach (var (index, end) in calls)
            {
                code[index].opcode = OpCodes.Nop;
                code[index].operand = null;
                code[end].operand = blocked;
            }
            return code;
        }
    }
}
