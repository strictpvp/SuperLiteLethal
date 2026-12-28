using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>재생하지 않는 소리, 이미 열린 문, 스캔 UI의 반복 계산을 줄인다.</summary>
    public static class IdleWorldObjects
    {
        private const float ForceOcclusionCheck = 1f;
        private const int DoorRefreshFrames = 30;

        private static readonly Dictionary<GameObject, TextMeshProUGUI[]> ScanTexts = new Dictionary<GameObject, TextMeshProUGUI[]>();

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(OccludeAudio), "Update"), prefix: new HarmonyMethod(typeof(IdleWorldObjects), nameof(BeforeOccludeAudio)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(DoorLock), "Update"), prefix: new HarmonyMethod(typeof(IdleWorldObjects), nameof(BeforeDoor)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HUDManager), "UpdateScanNodes"), transpiler: new HarmonyMethod(typeof(IdleWorldObjects), nameof(CacheScanTexts)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HUDManager), "Awake"), prefix: new HarmonyMethod(typeof(IdleWorldObjects), nameof(ClearScanTexts)));
        }

        private static bool BeforeOccludeAudio(AudioSource ___thisAudio, ref float ___checkInterval)
        {
            if (___thisAudio == null || ___thisAudio.isPlaying) return true;
            // 소리가 다시 나는 첫 프레임에 벽에 가려졌는지 바로 검사하게 한다.
            ___checkInterval = ForceOcclusionCheck;
            return false;
        }

        private static bool BeforeDoor(DoorLock __instance, bool ___hauntedDoor)
        {
            return __instance.isLocked || ___hauntedDoor || Time.frameCount % DoorRefreshFrames == 0;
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

        public static IEnumerable<CodeInstruction> CacheScanTexts(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo replacement = AccessTools.DeclaredMethod(typeof(IdleWorldObjects), nameof(GetScanTexts));
            return CallReplacer.Replace(instructions, method =>
                method.DeclaringType == typeof(GameObject)
                && method.Name == nameof(GameObject.GetComponentsInChildren)
                && method.ReturnType == typeof(TextMeshProUGUI[])
                && method.GetParameters().Length == 0
                    ? replacement
                    : null);
        }
    }
}
