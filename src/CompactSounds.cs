using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SuperLiteLethal
{
    /// <summary>
    /// The game keeps every loaded sound in memory as raw samples, which takes about fifteen times the size of the sound file.
    /// Long sounds are kept compressed instead and decoded while they play. The samples that reach the speakers are the same.
    /// </summary>
    public static class CompactSounds
    {
        /// <summary>Short sounds stay decoded. They need little memory and many of them play at once.</summary>
        internal const float MinimumLength = 2f;

        // Unity has no setter for the load type. This is where its getter reads it from in the engine version of the game.
        private const string EngineVersion = "2022.3.62f2";
        private const int LoadTypeOffset = 0x4C;

        private static readonly AccessTools.FieldRef<UnityEngine.Object, IntPtr> pointerOf = AccessTools.FieldRefAccess<UnityEngine.Object, IntPtr>("m_CachedPtr");
        private static readonly HashSet<AudioClip> playing = new HashSet<AudioClip>();

        public static bool Enabled = true;

        public static void Patch(Harmony harmony)
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer || IntPtr.Size != 8 || Application.unityVersion != EngineVersion)
            {
                Plugin.Log.LogWarning($"CompactSounds does not support this engine version ({Application.unityVersion})");
                return;
            }
            harmony.Patch(AccessTools.DeclaredMethod(typeof(AudioClip), nameof(AudioClip.GetData), new[] { typeof(float[]), typeof(int) }), prefix: new HarmonyMethod(typeof(CompactSounds), nameof(BeforeGetData)));
            if (!SoundLoader.Install()) Plugin.Log.LogInfo("Long sounds are decoded once and then compressed again, because the engine differs from the expected one");
            SceneManager.sceneLoaded += (scene, mode) => CompactAll();
        }

        public static void CompactAll()
        {
            if (!Enabled) return;
            var time = Stopwatch.StartNew();
            foreach (AudioSource source in Resources.FindObjectsOfTypeAll<AudioSource>())
            {
                if (!source.isPlaying) continue;
                AudioClip clip = source.clip;
                if (clip != null) playing.Add(clip);
            }
            int count = 0;
            double freed = 0;
            foreach (AudioClip clip in Resources.FindObjectsOfTypeAll<AudioClip>())
            {
                // Sounds that were created while the game runs have negative ids and cannot be loaded again.
                if (clip.length < MinimumLength || clip.GetInstanceID() <= 0 || clip.loadType != AudioClipLoadType.DecompressOnLoad || playing.Contains(clip)) continue;
                AudioDataLoadState state = clip.loadState;
                if (state != AudioDataLoadState.Loaded && state != AudioDataLoadState.Unloaded) continue;
                if (!SetLoadType(clip, AudioClipLoadType.CompressedInMemory))
                {
                    Enabled = false;
                    Plugin.Log.LogWarning("CompactSounds is disabled: the engine keeps the load type somewhere else");
                    break;
                }
                count++;
                // Sounds that are not loaded yet follow the new type once they are played.
                if (state != AudioDataLoadState.Loaded) continue;
                clip.UnloadAudioData();
                clip.LoadAudioData();
                freed += (double)clip.samples * clip.channels * sizeof(short);
            }
            playing.Clear();
            if (freed > 0) Plugin.Log.LogInfo($"{count} long sounds are kept compressed instead of {freed / 1048576:F0} MB of samples ({time.ElapsedMilliseconds} ms)");
        }

        private static bool SetLoadType(AudioClip clip, AudioClipLoadType type)
        {
            IntPtr field = pointerOf(clip) + LoadTypeOffset;
            AudioClipLoadType before = clip.loadType;
            if (Marshal.ReadInt32(field) != (int)before) return false;
            Marshal.WriteInt32(field, (int)type);
            if (clip.loadType == type) return true;
            Marshal.WriteInt32(field, (int)before);
            return false;
        }

        /// <summary>Samples can only be read from decoded sounds. The game never does it, but other mods might.</summary>
        private static void BeforeGetData(AudioClip __instance)
        {
            if (__instance.loadType != AudioClipLoadType.CompressedInMemory || __instance.length < MinimumLength || __instance.GetInstanceID() <= 0) return;
            if (!SetLoadType(__instance, AudioClipLoadType.DecompressOnLoad)) return;
            SoundLoader.Active = false;
            __instance.UnloadAudioData();
            __instance.LoadAudioData();
            SoundLoader.Active = true;
        }
    }
}
