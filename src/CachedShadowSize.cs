using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// A few dungeon lights keep their shadows instead of drawing them every frame. The game reserves an 8192x8192 texture (128 MB) for them and uses a small part.
    /// It starts small here and doubles when a shadow does not fit. Shadows keep their full resolution.
    /// </summary>
    public static class CachedShadowSize
    {
        private const int StartSize = 1024;

        private sealed class Limit
        {
            public int Max;
            public int Current;
        }

        private static readonly ConditionalWeakTable<HDCachedShadowAtlas, Limit> limits = new ConditionalWeakTable<HDCachedShadowAtlas, Limit>();
        private static readonly List<int> drawn = new List<int>();

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDCachedShadowAtlas), "AssignOffsetsInAtlas"), prefix: new HarmonyMethod(typeof(CachedShadowSize), nameof(BeforePlacement)), postfix: new HarmonyMethod(typeof(CachedShadowSize), nameof(AfterPlacement)));
        }

        // HDRP places new shadows before it prepares any light and before it tells the shaders the size of the texture.
        private static void BeforePlacement(HDCachedShadowAtlas __instance, HDShadowInitParameters initParameters)
        {
            Limit limit = limits.GetOrCreateValue(__instance);
            // A different size than the one set here means that the game or a mod has just created the texture anew.
            if (limit.Current == __instance.width) return;
            limit.Max = __instance.width;
            limit.Current = __instance.width;
            if (limit.Max > StartSize && __instance.width == __instance.height) Resize(__instance, limit, StartSize, initParameters);
        }

        private static void AfterPlacement(HDCachedShadowAtlas __instance, HDShadowInitParameters initParameters)
        {
            Limit limit = limits.GetOrCreateValue(__instance);
            while (limit.Current < limit.Max && __instance.m_RegisteredLightDataPendingPlacement.Count + __instance.m_RecordsPendingPlacement.Count > 0)
            {
                Resize(__instance, limit, Mathf.Min(limit.Current * 2, limit.Max), initParameters);
                Plugin.Log.LogInfo($"The texture for kept shadows is now {limit.Current}x{limit.Current}");
            }
        }

        private static void Resize(HDCachedShadowAtlas atlas, Limit limit, int size, HDShadowInitParameters initParameters)
        {
            drawn.Clear();
            drawn.AddRange(atlas.m_ShadowsWithValidData.Keys);
            // HDRP creates the texture again by itself when it notices the new size.
            atlas.UpdateSize(new Vector2Int(size, size));
            limit.Current = size;
            int slots = HDUtils.DivRoundUp(size, HDCachedShadowManager.k_MinSlotSize);
            atlas.m_AtlasResolutionInSlots = slots;
            atlas.m_AtlasSlots.Clear();
            for (int i = 0; i < slots * slots; i++)
            {
                atlas.m_AtlasSlots.Add(HDCachedShadowAtlas.SlotValue.Free);
            }
            atlas.DefragmentAtlasAndReRender(initParameters);
            // Lights that are only drawn on request would not be drawn again otherwise.
            foreach (int shadow in drawn)
            {
                if (atlas.m_PlacedShadows.ContainsKey(shadow)) atlas.ScheduleShadowUpdate(shadow);
            }
        }
    }
}
