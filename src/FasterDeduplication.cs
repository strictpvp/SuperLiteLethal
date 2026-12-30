using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace SuperLiteLethal
{
    /// <summary>
    /// LethalSponge looks for duplicate textures and meshes whenever a ship or moon has loaded, and the game stands still meanwhile.
    /// It asks the engine for the same names, sizes and shader properties again for every object, material and comparison.
    /// This finds the same duplicates and replaces them with the same originals, but asks for everything only once.
    /// </summary>
    public static class FasterDeduplication
    {
        public const string SpongeId = "LethalSponge";

        /// <summary>Another version could choose other duplicates, so only the one that this was written for is replaced.</summary>
        private const string SpongeVersion = "1.4.3";

        /// <summary>Unused duplicates above this size are removed right away instead of at the end of the day.</summary>
        private const long MaximumWaste = 200L << 20;

        /// <summary>Sponge leaves textures of this format alone when it looks for originals.</summary>
        private const GraphicsFormat SkippedFormat = (GraphicsFormat)54;

        public static bool Enabled = true;

        /// <summary>By instance ID, because a reference to the shader would keep it in memory.</summary>
        private static readonly Dictionary<int, int[]> shaderTextures = new Dictionary<int, int[]>();

        private static ConfigEntry<bool> resizeTextures;
        private static ConfigEntry<bool> textures;
        private static ConfigEntry<bool> meshes;
        private static ConfigEntry<bool> audio;
        private static ConfigEntry<bool> unloadDaily;
        private static ConfigEntry<string> textureBlacklist;
        private static ConfigEntry<string> meshBlacklist;
        private static FieldInfo dailyCleanup;

        public static void Patch(Harmony harmony)
        {
            if (!Chainloader.PluginInfos.TryGetValue(SpongeId, out PluginInfo sponge)) return;
            string version = sponge.Metadata.Version.ToString();
            if (version != SpongeVersion)
            {
                Plugin.Log.LogInfo($"FasterDeduplication supports {SpongeId} {SpongeVersion}, not {version}");
                return;
            }
            Assembly assembly = sponge.Instance.GetType().Assembly;
            Type config = assembly.GetType("Scoops.Config", true);
            resizeTextures = Read<bool>(config, "resizeTextures");
            textures = Read<bool>(config, "deDupeTextures");
            meshes = Read<bool>(config, "deDupeMeshes");
            audio = Read<bool>(config, "deDupeAudio");
            unloadDaily = Read<bool>(config, "unloadUnused");
            textureBlacklist = Read<string>(config, "deDupeTextureBlacklist");
            meshBlacklist = Read<string>(config, "deDupeMeshBlacklist");
            dailyCleanup = AccessTools.Field(assembly.GetType("Scoops.service.SpongeService", true), "enabled");
            harmony.Patch(AccessTools.DeclaredMethod(sponge.Instance.GetType(), "ManageDeDuping"), prefix: new HarmonyMethod(typeof(FasterDeduplication), nameof(BeforeDeduplication)));
        }

        private static ConfigEntry<T> Read<T>(Type config, string name)
        {
            return (ConfigEntry<T>)AccessTools.Field(config, name).GetValue(null);
        }

        private static bool BeforeDeduplication()
        {
            // Resizing is mixed with the search for originals, so with it Sponge does all of this itself. The same goes for sounds.
            if (!Enabled || resizeTextures.Value || audio.Value) return true;
            if (!textures.Value && !meshes.Value) return false;
            Stopwatch watch = Stopwatch.StartNew();
            long waste = 0;
            if (textures.Value) waste += ReplaceTextures(Blacklist(textureBlacklist));
            if (meshes.Value) waste += ReplaceMeshes(Blacklist(meshBlacklist));
            // The cleanup stops the game for up to a second and finds next to nothing here. The one at the end of the day removes the same objects.
            bool later = unloadDaily.Value && (bool)dailyCleanup.GetValue(null) && waste < MaximumWaste;
            if (!later) Resources.UnloadUnusedAssets();
            Plugin.Log.LogInfo($"Duplicates replaced in {watch.Elapsed.TotalMilliseconds:0.0} ms ({waste >> 20} MB), cleanup {(later ? "at the end of the day" : "now")}");
            return false;
        }

        private static HashSet<string> Blacklist(ConfigEntry<string> entry)
        {
            return new HashSet<string>(entry.Value.ToLower().Split(';'));
        }

        /// <summary>Sponge's order. The first object of an order becomes the original: those from files first, then those made while playing.</summary>
        private static uint Order(int id)
        {
            return id < 0 ? (uint)Math.Abs(id) + int.MaxValue : (uint)id;
        }

        private static long ReplaceTextures(HashSet<string> blacklist)
        {
            Texture2D[] all = Resources.FindObjectsOfTypeAll<Texture2D>();
            var order = new uint[all.Length];
            for (int i = 0; i < all.Length; i++) order[i] = Order(all[i].GetInstanceID());
            Array.Sort(order, all);

            var keys = new (string, int, int, TextureFormat, int)[all.Length];
            var originals = new Dictionary<(string, int, int, TextureFormat, int), Texture2D>(all.Length);
            for (int i = 0; i < all.Length; i++)
            {
                Texture2D texture = all[i];
                string name = texture.name;
                keys[i] = (name, texture.width, texture.height, texture.format, texture.mipmapCount);
                if (name == "" || originals.ContainsKey(keys[i]) || texture.graphicsFormat == SkippedFormat || blacklist.Contains(name.ToLower())) continue;
                originals.Add(keys[i], texture);
            }

            var replacements = new Dictionary<Texture, Texture2D>();
            for (int i = 0; i < all.Length; i++)
            {
                if (originals.TryGetValue(keys[i], out Texture2D original) && !ReferenceEquals(original, all[i])) replacements.Add(all[i], original);
            }
            if (replacements.Count == 0) return 0;

            var replaced = new HashSet<Texture>();
            foreach (Material material in Resources.FindObjectsOfTypeAll<Material>())
            {
                Shader shader = material.shader;
                if (shader == null) continue;
                foreach (int property in TextureProperties(shader))
                {
                    Texture texture = material.GetTexture(property);
                    if (ReferenceEquals(texture, null) || !replacements.TryGetValue(texture, out Texture2D original)) continue;
                    material.SetTexture(property, original);
                    replaced.Add(texture);
                }
            }
            long bytes = 0;
            foreach (Texture texture in replaced) bytes += Size((Texture2D)texture);
            return bytes;
        }

        private static long Size(Texture2D texture)
        {
            long bytes = GraphicsFormatUtility.ComputeMipmapSize(texture.width, texture.height, texture.graphicsFormat);
            return texture.mipmapCount > 1 ? bytes * 4 / 3 : bytes;
        }

        private static int[] TextureProperties(Shader shader)
        {
            int id = shader.GetInstanceID();
            if (shaderTextures.TryGetValue(id, out int[] known)) return known;
            var found = new List<int>();
            string name = shader.name;
            if (name != "TextMeshPro/Distance Field" && name != "TextMeshPro/Mobile/Distance Field")
            {
                int count = shader.GetPropertyCount();
                for (int i = 0; i < count; i++)
                {
                    if (shader.GetPropertyType(i) == ShaderPropertyType.Texture) found.Add(shader.GetPropertyNameId(i));
                }
            }
            return shaderTextures[id] = found.ToArray();
        }

        private struct MeshState
        {
            public Mesh Original;
            public long Bytes;
            public bool Readable;
        }

        private static long ReplaceMeshes(HashSet<string> blacklist)
        {
            var originals = new Dictionary<(string, int, Vector3, bool), Mesh>();
            var states = new Dictionary<Mesh, MeshState>();
            var replaced = new HashSet<Mesh>();

            MeshFilter[] filters = Resources.FindObjectsOfTypeAll<MeshFilter>();
            var filterMeshes = new Mesh[filters.Length];
            for (int i = 0; i < filters.Length; i++) filterMeshes[i] = filters[i].sharedMesh;
            FindOriginals(filterMeshes, false, blacklist, originals, states);
            for (int i = 0; i < filters.Length; i++)
            {
                Mesh mesh = filterMeshes[i];
                if (ReferenceEquals(mesh, null) || !states.TryGetValue(mesh, out MeshState state) || state.Original == null || ReferenceEquals(state.Original, mesh)) continue;
                filters[i].sharedMesh = state.Original;
                replaced.Add(mesh);
            }

            MeshCollider[] colliders = Resources.FindObjectsOfTypeAll<MeshCollider>();
            var colliderMeshes = new Mesh[colliders.Length];
            for (int i = 0; i < colliders.Length; i++) colliderMeshes[i] = colliders[i].sharedMesh;
            FindOriginals(colliderMeshes, true, blacklist, originals, states);
            for (int i = 0; i < colliders.Length; i++)
            {
                Mesh mesh = colliderMeshes[i];
                if (ReferenceEquals(mesh, null) || !states.TryGetValue(mesh, out MeshState state) || !state.Readable || state.Original == null || ReferenceEquals(state.Original, mesh)) continue;
                colliders[i].sharedMesh = state.Original;
                replaced.Add(mesh);
            }

            long bytes = 0;
            foreach (Mesh mesh in replaced) bytes += states[mesh].Bytes;
            return bytes;
        }

        /// <summary>Looks at each mesh once, no matter how many objects use it.</summary>
        private static void FindOriginals(Mesh[] used, bool onlyReadable, HashSet<string> blacklist, Dictionary<(string, int, Vector3, bool), Mesh> originals, Dictionary<Mesh, MeshState> states)
        {
            var seen = new HashSet<Mesh>();
            var unique = new List<Mesh>();
            foreach (Mesh mesh in used)
            {
                if (!ReferenceEquals(mesh, null) && !states.ContainsKey(mesh) && seen.Add(mesh) && mesh != null) unique.Add(mesh);
            }
            Mesh[] sorted = unique.ToArray();
            var order = new uint[sorted.Length];
            for (int i = 0; i < sorted.Length; i++) order[i] = Order(sorted[i].GetInstanceID());
            Array.Sort(order, sorted);
            foreach (Mesh mesh in sorted)
            {
                bool readable = mesh.isReadable;
                if (onlyReadable && !readable) continue;
                string name = mesh.name;
                int vertices = mesh.vertexCount;
                (string, int, Vector3, bool) key = (name, vertices, mesh.bounds.size, readable);
                if (!originals.TryGetValue(key, out Mesh original) && name != "" && !blacklist.Contains(name.ToLower()))
                {
                    original = mesh;
                    originals.Add(key, mesh);
                }
                states.Add(mesh, new MeshState { Original = original, Bytes = vertices * 48L, Readable = readable });
            }
        }
    }
}
