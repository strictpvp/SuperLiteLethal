using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>Fixes code that retries every frame after a failure and code that copies a material for every comparison.</summary>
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

        // The game sets the time until the next calculation when a path is found, but not on failure, so it recalculates every frame.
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

        /// <summary>Every read of material makes a copy, so the comparison never matches. The shared material looks the same, so use it.</summary>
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
