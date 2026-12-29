using HarmonyLib;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// A lamp that is dimmed to exactly 0 adds no light, but HDRP still draws its shadows and computes it for every pixel.
    /// Such lamps are left out like the lights that HDRP rejects itself. The sun is kept because the sky depends on it.
    /// </summary>
    public static class BlackLights
    {
        public static bool Enabled = true;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDProcessedVisibleLightsBuilder), "BuildVisibleLightEntities"), postfix: new HarmonyMethod(typeof(BlackLights), nameof(AfterEntities)));
        }

        private static void AfterEntities(HDProcessedVisibleLightsBuilder __instance, CullingResults cullResults)
        {
            if (!Enabled) return;
            NativeArray<VisibleLight> lights = cullResults.visibleLights;
            NativeArray<int> indices = __instance.m_VisibleLightEntityDataIndices;
            int count = Mathf.Min(__instance.m_Size, lights.Length);
            for (int i = 0; i < count; i++)
            {
                VisibleLight light = lights[i];
                if (light.lightType == LightType.Directional) continue;
                Color color = light.finalColor;
                if (color.r == 0f && color.g == 0f && color.b == 0f) indices[i] = HDLightRenderDatabase.InvalidDataIndex;
            }
        }
    }
}
