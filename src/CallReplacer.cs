using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace SuperLiteLethal
{
    public static class CallReplacer
    {
        /// <summary>찾은 호출을 스택이 같은 메서드로 바꾼다. 하나도 없으면 원본을 그대로 돌려준다.</summary>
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
            // 여기서 예외를 던지면 같은 메서드를 패치하는 다른 모드까지 실패하므로 원본을 그대로 쓴다.
            if (count == 0) Plugin.Log?.LogWarning("Call to replace was not found (another mod may have changed it), keeping the original code");
            return code;
        }
    }
}
