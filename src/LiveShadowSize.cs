using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// The shadows that are drawn every frame share one 4096x4096 texture (32 MB), although there are often only a few of them.
    /// It starts small here, doubles when a shadow does not fit and shrinks again when half the size has been enough for a while. Shadows keep their full resolution.
    /// </summary>
    public static class LiveShadowSize
    {
        private const int StartSize = 1024;
        private const int FirstWait = 600;

        private sealed class Limit
        {
            public int Max;
            public int FullFrame;
            public int Wait = FirstWait;
        }

        private static readonly ConditionalWeakTable<HDDynamicShadowAtlas, Limit> limits = new ConditionalWeakTable<HDDynamicShadowAtlas, Limit>();

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDDynamicShadowAtlas), "Layout"), prefix: new HarmonyMethod(typeof(LiveShadowSize), nameof(BeforeLayout)));
        }

        // HDRP creates the texture and tells the shaders its size after this step, for each camera.
        private static void BeforeLayout(HDDynamicShadowAtlas __instance, bool allowResize)
        {
            // The sun has its own texture with a fixed layout. It is the only one that is not allowed to scale its shadows down.
            if (!allowResize) return;
            if (!limits.TryGetValue(__instance, out Limit limit))
            {
                limit = new Limit { Max = __instance.width == __instance.height ? __instance.width : 0 };
                limits.Add(__instance, limit);
                if (limit.Max > StartSize) __instance.UpdateSize(new Vector2Int(StartSize, StartSize));
            }
            if (__instance.width > StartSize && __instance.width <= limit.Max) ShrinkIfEmpty(__instance, limit);
            while (__instance.width < limit.Max && !__instance.Layout(false))
            {
                int size = Mathf.Min(__instance.width * 2, limit.Max);
                __instance.UpdateSize(new Vector2Int(size, size));
                limit.FullFrame = Time.frameCount;
                Plugin.Log.LogInfo($"The texture for live shadows is now {size}x{size}");
            }
        }

        private static void ShrinkIfEmpty(HDDynamicShadowAtlas atlas, Limit limit)
        {
            int frame = Time.frameCount;
            float used = 0f;
            foreach (HDShadowResolutionRequest request in atlas.m_ShadowResolutionRequests)
            {
                used += request.resolution.x * request.resolution.y;
            }
            int half = atlas.width / 2;
            if (used > (float)half * half * 0.75f)
            {
                limit.FullFrame = frame;
                return;
            }
            if (frame - limit.FullFrame < limit.Wait) return;
            limit.FullFrame = frame;
            limit.Wait = Mathf.Min(limit.Wait * 2, 100000);
            atlas.UpdateSize(new Vector2Int(half, half));
        }
    }
}
