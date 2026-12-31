using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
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
            // Check right away whether a wall blocks the sound in the first frame it plays again.
            ___checkInterval = ForceOcclusionCheck;
            return false;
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
