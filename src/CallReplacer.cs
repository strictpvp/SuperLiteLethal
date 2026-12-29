using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace SuperLiteLethal
{
    public static class CallReplacer
    {
        /// <summary>Replaces the calls it finds with a method of the same stack shape. Returns the original if there are none.</summary>
        public static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> instructions, Func<MethodInfo, MethodInfo> find)
        {
            var code = new List<CodeInstruction>(instructions);
            int count = 0;
            foreach (CodeInstruction instruction in code)
            {
                if (!(instruction.operand is MethodInfo method)) continue;
                MethodInfo replacement = find(method);
                if (replacement == null) continue;
                instruction.opcode = OpCodes.Call;
                instruction.operand = replacement;
                count++;
            }
            // An exception here would also break other mods that patch the same method, so use the original code.
            if (count == 0) Plugin.Log?.LogWarning("Call to replace was not found (another mod may have changed it), keeping the original code");
            return code;
        }
    }
}
