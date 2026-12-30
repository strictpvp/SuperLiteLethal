using System;
using System.Diagnostics;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>
    /// The engine unpacks all 21000 variants of the main HDRP shader and keeps them for the whole session, although only a few hundred are ever used.
    /// It can also keep the shader packed and unpack only the blocks that are needed, which the game does not turn on.
    /// The limit only counts for shaders that are loaded after it was set, so the shader is loaded again.
    /// </summary>
    public static class ShaderMemory
    {
        /// <summary>Multiplied by the number of shader stage groups, which is 2 for the main shader. A block has 8 MB.</summary>
        private const int Blocks = 3;
        private const string MainShader = "HDRP/Lit";

        private static readonly AccessTools.FieldRef<UnityEngine.Object, IntPtr> pointerOf = AccessTools.FieldRefAccess<UnityEngine.Object, IntPtr>("m_CachedPtr");
        private static readonly Func<int, UnityEngine.Object> forceLoad = AccessTools.MethodDelegate<Func<int, UnityEngine.Object>>(AccessTools.DeclaredMethod(typeof(UnityEngine.Object), "ForceLoadFromInstanceID"));

        /// <summary>Has to run while the game starts, before anything uses the shader.</summary>
        public static void Apply()
        {
            Shader.maximumChunksOverride = Blocks;
            foreach (Shader shader in Resources.FindObjectsOfTypeAll<Shader>())
            {
                if (shader.name != MainShader) continue;
                var time = Stopwatch.StartNew();
                int id = shader.GetInstanceID();
                Resources.UnloadAsset(shader);
                UnityEngine.Object loaded = forceLoad(id);
                // The render pipeline still holds the old wrapper, which has to point to the new shader.
                pointerOf(shader) = pointerOf(loaded);
                Plugin.Log.LogInfo($"The main shader was loaded again without unpacking it in {time.ElapsedMilliseconds} ms");
                return;
            }
        }
    }
}
