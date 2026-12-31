using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>Keep the original interpolation, but avoid sending identical values to Unity's audio filters.</summary>
    public static class AudioFilters
    {
        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(OccludeAudio), "Update"),
                transpiler: new HarmonyMethod(typeof(AudioFilters), nameof(Replace)) { priority = Priority.Last });
        }

        public static void SetCutoff(AudioLowPassFilter filter, float current, float target, float step)
        {
            float next = Mathf.Lerp(current, target, step);
            if (current != next) filter.cutoffFrequency = next;
        }

        public static void SetDryLevel(AudioReverbFilter filter, float current, float target, float step)
        {
            float next = Mathf.Lerp(current, target, step);
            if (current != next) filter.dryLevel = next;
        }

        public static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            ReplaceFilter(code, typeof(AudioLowPassFilter), nameof(AudioLowPassFilter.cutoffFrequency), nameof(SetCutoff));
            ReplaceFilter(code, typeof(AudioReverbFilter), nameof(AudioReverbFilter.dryLevel), nameof(SetDryLevel));
            return code;
        }

        private static void ReplaceFilter(List<CodeInstruction> code, System.Type type, string property, string helper)
        {
            MethodInfo get = AccessTools.PropertyGetter(type, property);
            MethodInfo set = AccessTools.PropertySetter(type, property);
            MethodInfo lerp = AccessTools.Method(typeof(Mathf), nameof(Mathf.Lerp));
            MethodInfo replacement = AccessTools.DeclaredMethod(typeof(AudioFilters), helper);
            for (int i = 4; i < code.Count; i++)
            {
                // filter.property = Lerp(filter.property, target, step)
                if (!code[i].Calls(get) || !code[i - 4].IsLdarg(0) || !code[i - 2].IsLdarg(0) ||
                    code[i - 3].opcode != OpCodes.Ldfld || code[i - 1].opcode != OpCodes.Ldfld ||
                    !Equals(code[i - 3].operand, code[i - 1].operand)) continue;
                for (int j = i + 1; j < code.Count; j++)
                {
                    CodeInstruction op = code[j];
                    if (op.labels.Count != 0 || op.blocks.Count != 0 ||
                        (op.opcode.FlowControl != FlowControl.Next && op.opcode.FlowControl != FlowControl.Call)) break;
                    if (!op.Calls(set)) continue;
                    if (code[j - 1].Calls(lerp))
                    {
                        code[j - 1].opcode = OpCodes.Nop;
                        code[j - 1].operand = null;
                        op.opcode = OpCodes.Call;
                        op.operand = replacement;
                    }
                    break;
                }
            }
        }
    }
}
