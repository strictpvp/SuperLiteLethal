using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace SuperLiteLethal
{
    /// <summary>Keep one rendered string per common label, without boxing the number on cache hits.</summary>
    public static class DisplayNumbers
    {
        private static readonly (int Value, string Text)[] labels = new (int, string)[5];

        public static void Patch(Harmony harmony)
        {
            var patch = new HarmonyMethod(typeof(DisplayNumbers), nameof(Replace)) { priority = Priority.Last };
            foreach (Type type in new[] { typeof(DisplayCompanyBuyingRate), typeof(ShipTeleporter), typeof(DoorLock),
                typeof(Terminal), typeof(HUDManager), typeof(FramerateCounter) })
                harmony.Patch(AccessTools.DeclaredMethod(type, "Update"), transpiler: patch);
        }

        public static string Format(string format, int value)
        {
            // Only plain, non-negative integers have no culture-dependent sign or separators.
            if (value < 0) return string.Format(format, value);
            int slot;
            switch (format)
            {
                case "{0}%": slot = 0; break;
                case "[Cooldown: {0} sec.]": slot = 1; break;
                case "Picking lock: {0} sec.": slot = 2; break;
                case "${0}": slot = 3; break;
                case "FPS: {0}": slot = 4; break;
                default: return string.Format(format, value);
            }
            ref var label = ref labels[slot];
            if (label.Text == null || label.Value != value) label = (value, string.Format(format, value));
            return label.Text;
        }

        public static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            MethodInfo format = AccessTools.Method(typeof(string), nameof(string.Format), new[] { typeof(string), typeof(object) });
            MethodInfo cached = AccessTools.DeclaredMethod(typeof(DisplayNumbers), nameof(Format));
            for (int i = 1; i < code.Count; i++)
            {
                CodeInstruction box = code[i - 1];
                if (box.opcode != OpCodes.Box || !Equals(box.operand, typeof(int)) || !code[i].Calls(format)
                    || code[i].labels.Count != 0 || code[i].blocks.Count != 0) continue;
                box.opcode = OpCodes.Nop;
                box.operand = null;
                code[i].operand = cached;
            }
            return code;
        }
    }
}
