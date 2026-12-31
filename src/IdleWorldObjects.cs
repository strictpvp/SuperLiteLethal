using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>Reduces repeated work of silent audio sources, doors that are already open and the scan UI.</summary>
    public static class IdleWorldObjects
    {
        private const float ForceOcclusionCheck = 1f;
        private const int DoorRefreshFrames = 30;

        // The values of OccludeAudio in the game.
        private const float FadeSpeed = 8f;
        private const float MaxOcclusionDistance = 12100f;
        private const int RoomLayer = 256;

        private static int fadeFrame = -1;
        private static float frameFade;

        private static readonly Dictionary<GameObject, TextMeshProUGUI[]> ScanTexts = new Dictionary<GameObject, TextMeshProUGUI[]>();

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(OccludeAudio), "Update"), prefix: new HarmonyMethod(typeof(IdleWorldObjects), nameof(BeforeOccludeAudio)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(DoorLock), "Update"), prefix: new HarmonyMethod(typeof(IdleWorldObjects), nameof(BeforeDoor)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HUDManager), "UpdateScanNodes"), transpiler: new HarmonyMethod(typeof(IdleWorldObjects), nameof(CacheScanTexts)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HUDManager), "Awake"), prefix: new HarmonyMethod(typeof(IdleWorldObjects), nameof(ClearScanTexts)));
        }

        private static bool BeforeOccludeAudio(OccludeAudio __instance, AudioSource ___thisAudio, AudioLowPassFilter ___lowPassFilter, AudioReverbFilter ___reverbFilter, ref bool ___occluded, ref float ___checkInterval)
        {
            // The game leaves virtual sources alone, so their filters do not fade either.
            if (___thisAudio == null || ___thisAudio.isVirtual) return true;
            if (___thisAudio.isPlaying)
            {
                if (___checkInterval >= ForceOcclusionCheck) CatchUp(__instance, ___thisAudio, ___lowPassFilter, ___reverbFilter, ref ___occluded, ___checkInterval - ForceOcclusionCheck);
                return true;
            }
            // The game keeps fading the filters of a silent source. Only add up how far, and finish the fade once it plays again.
            ___checkInterval = Mathf.Max(___checkInterval, ForceOcclusionCheck) + FrameFade();
            return false;
        }

        /// <summary>Several fades in a row leave the product of their remainders, so the logarithms of the remainders can be added.</summary>
        private static float FrameFade()
        {
            if (fadeFrame == Time.frameCount) return frameFade;
            fadeFrame = Time.frameCount;
            frameFade = -Mathf.Log(Mathf.Max(1f - FadeSpeed * Time.deltaTime, 1e-6f));
            return frameFade;
        }

        /// <summary>Moves the filters to where the game would have faded them during the silence, before the first sound is heard.</summary>
        private static void CatchUp(OccludeAudio sound, AudioSource source, AudioLowPassFilter lowPass, AudioReverbFilter reverb, ref bool occluded, float fade)
        {
            AudioListener listener = StartOfRound.Instance != null ? StartOfRound.Instance.audioListener : null;
            if (listener == null) return;
            Vector3 position = sound.transform.position;
            Vector3 ear = listener.transform.position;
            float distance = Vector3.Distance(ear, position);
            float reach = Mathf.Min(source.maxDistance * source.maxDistance, MaxOcclusionDistance);
            if ((position - ear).sqrMagnitude < reach) occluded = Physics.Linecast(position, ear, RoomLayer, QueryTriggerInteraction.Ignore);
            float step = 1f - Mathf.Exp(-fade);
            if (!sound.overridingLowPass)
            {
                float cutoff = occluded ? Mathf.Clamp(2500f / (distance / (source.maxDistance / 2f)), 900f, 4000f) : 10000f;
                lowPass.cutoffFrequency = Mathf.Lerp(lowPass.cutoffFrequency, cutoff, step);
            }
            if (!sound.useReverb || !HearsEcho()) return;
            float level = SoundManager.Instance.echoEnabled
                ? Mathf.Clamp(-4.5f * (distance / (source.maxDistance / 12f)), -1270f, -1f)
                : Mathf.Clamp(-3.4f * (distance / (source.maxDistance / 5f)), -300f, -1f);
            reverb.dryLevel = Mathf.Lerp(reverb.dryLevel, level, step);
        }

        private static bool HearsEcho()
        {
            PlayerControllerB player = GameNetworkManager.Instance != null ? GameNetworkManager.Instance.localPlayerController : null;
            if (player == null) return false;
            return player.isInsideFactory || (player.isPlayerDead && player.spectatedPlayerScript != null && player.spectatedPlayerScript.isInsideFactory);
        }

        private static bool BeforeDoor(DoorLock __instance, bool ___hauntedDoor)
        {
            return __instance.isLocked || ___hauntedDoor || (Time.frameCount + __instance.GetInstanceID()) % DoorRefreshFrames == 0;
        }

        private static void ClearScanTexts()
        {
            ScanTexts.Clear();
        }

        public static TextMeshProUGUI[] GetScanTexts(GameObject element)
        {
            if (ScanTexts.TryGetValue(element, out TextMeshProUGUI[] texts)) return texts;
            texts = element.GetComponentsInChildren<TextMeshProUGUI>();
            ScanTexts.Add(element, texts);
            return texts;
        }

        // All visible nodes interpolate against the same screen rectangle in this invocation.
        public static void ReadCorners(RectTransform screen, Vector3[] corners, ref RectTransform previous, ref Vector3[] buffer)
        {
            if (ReferenceEquals(previous, screen) && ReferenceEquals(buffer, corners) && corners != null) return;
            screen.GetWorldCorners(corners);
            previous = screen;
            buffer = corners;
        }

        public static IEnumerable<CodeInstruction> CacheScanTexts(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            MethodInfo replacement = AccessTools.DeclaredMethod(typeof(IdleWorldObjects), nameof(GetScanTexts));
            var code = CallReplacer.Replace(instructions, method =>
                method.DeclaringType == typeof(GameObject)
                && method.Name == nameof(GameObject.GetComponentsInChildren)
                && method.ReturnType == typeof(TextMeshProUGUI[])
                && method.GetParameters().Length == 0
                    ? replacement
                    : null);
            MethodInfo read = AccessTools.DeclaredMethod(typeof(RectTransform), nameof(RectTransform.GetWorldCorners));
            MethodInfo cached = AccessTools.DeclaredMethod(typeof(IdleWorldObjects), nameof(ReadCorners));
            LocalBuilder previous = generator.DeclareLocal(typeof(RectTransform));
            LocalBuilder buffer = generator.DeclareLocal(typeof(Vector3[]));
            foreach (CodeInstruction op in code)
            {
                if (op.Calls(read) && op.labels.Count == 0 && op.blocks.Count == 0)
                {
                    yield return new CodeInstruction(OpCodes.Ldloca, previous);
                    yield return new CodeInstruction(OpCodes.Ldloca, buffer);
                    yield return new CodeInstruction(OpCodes.Call, cached);
                }
                else yield return op;
            }
        }
    }
}
