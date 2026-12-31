using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// The game reserves a 16384x8192 texture (about 700 MB) for the pictures of reflection probes, although it only ever uses a small corner of it.
    /// It starts small here and doubles when a probe does not fit. Probes keep their full resolution.
    /// </summary>
    public static class ReflectionAtlas
    {
        private const int StartSize = 2048;
        private const int SlotCapacity = 2048;

        /// <summary>Probes that were not drawn for this many renders may lose their place before the texture grows.</summary>
        private const uint UnusedRenders = 600;

        /// <summary>Drawing commands of the last frames may still use the old texture.</summary>
        private const int FramesUntilRelease = 4;

        private sealed class Limit
        {
            public int Width;
            public int Height;
        }

        private static readonly ConditionalWeakTable<ReflectionProbeTextureCache, Limit> limits = new ConditionalWeakTable<ReflectionProbeTextureCache, Limit>();
        private static readonly List<(RTHandle texture, int frame)> replaced = new List<(RTHandle, int)>();
        private static readonly List<int> unused = new List<int>();
        private static readonly HashSet<int> unusedIds = new HashSet<int>();
        private static readonly List<(int id, int width, int height)> kept = new List<(int, int, int)>();
        private static Limit wanted;

        public static void Patch(Harmony harmony)
        {
            var constructor = AccessTools.GetDeclaredConstructors(typeof(ReflectionProbeTextureCache), false)[0];
            harmony.Patch(constructor, prefix: new HarmonyMethod(typeof(ReflectionAtlas), nameof(BeforeCreate)), postfix: new HarmonyMethod(typeof(ReflectionAtlas), nameof(AfterCreate)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ReflectionProbeTextureCache), "NewFrame"), prefix: new HarmonyMethod(typeof(ReflectionAtlas), nameof(BeforeNewFrame)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ReflectionProbeTextureCache), "ReserveReflectionProbeSlot"), prefix: new HarmonyMethod(typeof(ReflectionAtlas), nameof(BeforeReserve)));
        }

        private static void BeforeCreate(ref int width, ref int height)
        {
            wanted = new Limit { Width = width, Height = height };
            width = Mathf.Min(width, StartSize);
            height = Mathf.Min(height, StartSize);
        }

        private static void AfterCreate(ReflectionProbeTextureCache __instance)
        {
            limits.Add(__instance, wanted);
        }

        private static void BeforeNewFrame(ReflectionProbeTextureCache __instance)
        {
            for (int i = replaced.Count - 1; i >= 0; i--)
            {
                if (Time.frameCount - replaced[i].frame < FramesUntilRelease) continue;
                RTHandles.Release(replaced[i].texture);
                replaced.RemoveAt(i);
            }
            if (limits.TryGetValue(__instance, out _)) return;
            // This one was created before the mod started.
            limits.Add(__instance, new Limit { Width = __instance.m_AtlasWidth, Height = __instance.m_AtlasHeight });
            if (__instance.m_AtlasWidth > StartSize || __instance.m_AtlasHeight > StartSize) Resize(__instance, Mathf.Min(__instance.m_AtlasWidth, StartSize), Mathf.Min(__instance.m_AtlasHeight, StartSize));
        }

        /// <summary>
        /// HDRP reserves the places of all visible probes before it fills them and before it tells the shaders the size of the texture.
        /// That makes this the only safe moment to change the size.
        /// </summary>
        private static void BeforeReserve(ReflectionProbeTextureCache __instance, HDProbe probe)
        {
            int id = ReflectionProbeTextureCache.GetTextureIDAndSize(probe, out int size);
            Texture2DAtlasDynamic atlas = __instance.m_Atlas;
            if (atlas.EnsureTextureSlot(out _, out _, id, size, size) || !limits.TryGetValue(__instance, out Limit limit)) return;
            ReleaseUnused(__instance);
            if (atlas.EnsureTextureSlot(out _, out _, id, size, size)) return;
            int width = __instance.m_AtlasWidth;
            int height = __instance.m_AtlasHeight;
            // Once the size of the game is reached, HDRP makes room in its own way.
            while (width < limit.Width || height < limit.Height)
            {
                if (height < width && height < limit.Height || width >= limit.Width) height *= 2;
                else width *= 2;
                if (Resize(__instance, width, height) && __instance.m_Atlas.EnsureTextureSlot(out _, out _, id, size, size)) return;
            }
        }

        private static void ReleaseUnused(ReflectionProbeTextureCache cache)
        {
            foreach (KeyValuePair<int, (uint, uint)> entry in cache.m_TextureLRUAndHash)
            {
                if (cache.m_CurrentRender - entry.Value.Item1 > UnusedRenders) unused.Add(entry.Key);
            }
            // Preserve atlas release order. Use the set only for membership in the LRU pass.
            foreach (int id in unused)
            {
                unusedIds.Add(id);
                cache.m_Atlas.ReleaseTextureSlot(id);
                cache.m_TextureLRUAndHash.Remove(id);
            }
            if (unused.Count > 0) cache.m_TextureLRUSorted.RemoveAll(entry => unusedIds.Contains(entry.Item1));
            unusedIds.Clear();
            unused.Clear();
        }

        /// <summary>Returns whether all probes of the old texture found a place in the new one. They are drawn again before their next use.</summary>
        private static bool Resize(ReflectionProbeTextureCache cache, int width, int height)
        {
            foreach (KeyValuePair<int, Vector4> slot in cache.m_Atlas.m_AllocationCache)
            {
                kept.Add((slot.Key, Mathf.RoundToInt(slot.Value.x * cache.m_AtlasWidth), Mathf.RoundToInt(slot.Value.y * cache.m_AtlasHeight)));
            }
            kept.Sort((a, b) => b.width.CompareTo(a.width));
            RTHandle old = cache.m_AtlasTexture;
            RTHandle texture = RTHandles.Alloc(width, height, cache.m_AtlasSlicesCount, DepthBits.None, cache.m_AtlasFormat, FilterMode.Trilinear, TextureWrapMode.Clamp, TextureDimension.Tex2DArray, useMipMap: true, autoGenerateMips: false, name: "ReflectionProbeCacheTextureAtlas");
            cache.m_Atlas.Release();
            cache.m_Atlas = new Texture2DAtlasDynamic(width, height, SlotCapacity, texture);
            cache.m_AtlasTexture = texture;
            cache.m_AtlasWidth = width;
            cache.m_AtlasHeight = height;
            cache.m_AtlasMipCount = Mathf.FloorToInt(Mathf.Log(Mathf.Max(width, height), 2f)) + 1;
            replaced.Add((old, Time.frameCount));
            bool complete = true;
            foreach ((int id, int slotWidth, int slotHeight) in kept)
            {
                bool placed = cache.m_Atlas.EnsureTextureSlot(out _, out _, id, slotWidth, slotHeight);
                complete &= placed;
                if (!cache.m_TextureLRUAndHash.TryGetValue(id, out (uint, uint) use)) continue;
                if (placed) cache.m_TextureLRUAndHash[id] = (use.Item1, 0u);
                else cache.m_TextureLRUAndHash.Remove(id);
            }
            kept.Clear();
            Plugin.Log.LogInfo($"The reflection texture is now {width}x{height}");
            return complete;
        }
    }
}
