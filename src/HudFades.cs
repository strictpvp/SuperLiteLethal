using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    public static class HudFades
    {
        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HUDManager), "Update"),
                transpiler: new HarmonyMethod(typeof(HudFades), nameof(Replace)) { priority = Priority.Last });
        }

        public static void Fade(CanvasGroup group, float current, float target, float step)
        {
            float next = Mathf.Lerp(current, target, step);
            if (next != current) group.alpha = next;
        }

        public static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            MethodInfo get = AccessTools.PropertyGetter(typeof(CanvasGroup), nameof(CanvasGroup.alpha));
            MethodInfo set = AccessTools.PropertySetter(typeof(CanvasGroup), nameof(CanvasGroup.alpha));
            MethodInfo lerp = AccessTools.Method(typeof(Mathf), nameof(Mathf.Lerp));
            MethodInfo delta = AccessTools.PropertyGetter(typeof(Time), nameof(Time.deltaTime));
            MethodInfo fade = AccessTools.DeclaredMethod(typeof(HudFades), nameof(Fade));
            for (int i = 4; i < code.Count; i++)
            {
                if (!code[i].Calls(get)) continue;
                // The receiver and the source of the current alpha must be the same field or array element.
                bool indexed = code[i - 2].opcode == OpCodes.Ldelem_Ref;
                int length = indexed ? 5 : 2;
                int start = i - 2 * length;
                int end = i + (indexed ? 5 : 1) + 5; // target, speed, deltaTime, multiply, Lerp, setter
                if (start < 0 || end >= code.Count || !code[start].IsLdarg(0) || code[start + 1].opcode != OpCodes.Ldfld) continue;
                if (indexed && (code[start + 2].opcode != OpCodes.Ldloc_3 || code[start + 3].opcode != OpCodes.Ldelem_Ref
                    || code[start + 4].opcode != OpCodes.Ldfld)) continue;
                if (!code[end].Calls(set) || !code[end - 1].Calls(lerp) || code[end - 2].opcode != OpCodes.Mul
                    || !code[end - 3].Calls(delta) || code[end - 4].opcode != OpCodes.Ldc_R4) continue;
                bool match = true;
                for (int j = start; j < start + length; j++)
                    if (code[j].opcode != code[j + length].opcode || !Equals(code[j].operand, code[j + length].operand)) match = false;
                for (int j = start + 1; j <= end; j++)
                    if (code[j].labels.Count != 0 || code[j].blocks.Count != 0) match = false;
                if (!match) continue;
                // Keep the first receiver on the stack and use a duplicate for get_alpha.
                for (int j = start + length; j < i; j++)
                {
                    code[j].opcode = j == start + length ? OpCodes.Dup : OpCodes.Nop;
                    code[j].operand = null;
                }
                code[end - 1].opcode = OpCodes.Nop;
                code[end - 1].operand = null;
                code[end].opcode = OpCodes.Call;
                code[end].operand = fade;
            }
            return code;
        }
    }
}
