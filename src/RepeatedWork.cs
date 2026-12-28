using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>실패하면 매 프레임 다시 시도하는 코드와, 비교할 때마다 재질을 복사하는 코드를 고친다.</summary>
    public static class RepeatedWork
    {
        private const float RetrySeconds = 0.4f;

        private static readonly MethodInfo SharedMaterialGetter = AccessTools.PropertyGetter(typeof(Renderer), nameof(Renderer.sharedMaterial));
        private static readonly MethodInfo SharedMaterialSetter = AccessTools.PropertySetter(typeof(Renderer), nameof(Renderer.sharedMaterial));

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ManualCameraRenderer), "SetLineToExitFromRadarTarget"),
                prefix: new HarmonyMethod(typeof(RepeatedWork), nameof(BeforeExitLine)),
                postfix: new HarmonyMethod(typeof(RepeatedWork), nameof(AfterExitLine)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(EntranceTeleport), "Update"),
                prefix: new HarmonyMethod(typeof(RepeatedWork), nameof(BeforeEntrance)),
                postfix: new HarmonyMethod(typeof(RepeatedWork), nameof(AfterEntrance)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(FoliageDetailDistance), "Update"),
                transpiler: new HarmonyMethod(typeof(RepeatedWork), nameof(UseSharedMaterials)));
        }

        private static void BeforeExitLine(float ___updateLineInterval, out bool __state)
        {
            __state = ___updateLineInterval <= 0f;
        }

        // 길을 찾으면 게임이 다음 계산까지의 시간을 정한다. 실패했을 때는 정하지 않아 매 프레임 다시 계산한다.
        private static void AfterExitLine(ManualCameraRenderer __instance, ref float ___updateLineInterval, bool __state)
        {
            if (!__state || ___updateLineInterval > 0f) return;
            if (__instance.lineFromRadarTargetToExit.enabled) ___updateLineInterval = RetrySeconds;
        }

        private static void BeforeEntrance(float ___checkForEnemiesInterval, bool ___gotExitPoint, out bool __state)
        {
            __state = ___checkForEnemiesInterval <= 0f && !___gotExitPoint;
        }

        private static void AfterEntrance(ref float ___checkForEnemiesInterval, bool ___gotExitPoint, bool __state)
        {
            if (__state && !___gotExitPoint) ___checkForEnemiesInterval = RetrySeconds;
        }

        /// <summary>material은 읽을 때마다 복사본을 만들어 비교가 늘 어긋난다. 보이는 재질은 같으므로 공유 재질을 쓴다.</summary>
        public static IEnumerable<CodeInstruction> UseSharedMaterials(IEnumerable<CodeInstruction> instructions)
        {
            return CallReplacer.Replace(instructions, method =>
            {
                if (method.DeclaringType != typeof(Renderer)) return null;
                if (method.Name == "get_material") return SharedMaterialGetter;
                return method.Name == "set_material" ? SharedMaterialSetter : null;
            });
        }
    }
}
