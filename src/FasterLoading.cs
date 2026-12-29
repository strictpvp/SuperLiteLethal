using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>Does more loading work per frame while the screen is covered by loading. The original values return for play.</summary>
    public sealed class FasterLoading : MonoBehaviour
    {
        /// <summary>
        /// The game limits dungeon generation to 1 ms at a time, so nearly every step waits for the next frame.
        /// This time can include drawing the frame, so it is comfortably longer than one frame.
        /// </summary>
        private const float DungeonFrameMilliseconds = 100f;

        /// <summary>Time spent per frame (ms) on uploading textures and meshes to the GPU.</summary>
        private const int UploadMilliseconds = 16;

        /// <summary>Keeps the loading settings from staying forever if the landing is cancelled or fails.</summary>
        private const float MaximumLandingSeconds = 180f;

        private static bool landing;
        private static float landingStart;
        private static float dungeonStart;
        private static float lobbyStart = -1f;

        private bool boosted;
        private int originalUploadMilliseconds;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(MenuManager), "StartHosting"), prefix: new HarmonyMethod(typeof(FasterLoading), nameof(BeginLobby)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(StartOfRound), "Start"), postfix: new HarmonyMethod(typeof(FasterLoading), nameof(EndLobby)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(StartOfRound), "SceneManager_OnLoad"), prefix: new HarmonyMethod(typeof(FasterLoading), nameof(BeginLanding)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(RoundManager), "GenerateNewFloor"), prefix: new HarmonyMethod(typeof(FasterLoading), nameof(BeforeDungeon)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(RoundManager), "FinishGeneratingLevel"), prefix: new HarmonyMethod(typeof(FasterLoading), nameof(AfterDungeon)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(RoundManager), "FinishGeneratingNewLevelClientRpc"), postfix: new HarmonyMethod(typeof(FasterLoading), nameof(EndLanding)));
        }

        private void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (landing && now - landingStart > MaximumLandingSeconds) landing = false;
            bool loading = landing || StartOfRound.Instance == null;
            if (loading)
            {
                if (!boosted) originalUploadMilliseconds = QualitySettings.asyncUploadTimeSlice;
                boosted = true;
                // The game resets the value on the start screen, so set it again whenever it changed.
                if (Application.backgroundLoadingPriority != ThreadPriority.High) Application.backgroundLoadingPriority = ThreadPriority.High;
                if (QualitySettings.asyncUploadTimeSlice < UploadMilliseconds) QualitySettings.asyncUploadTimeSlice = UploadMilliseconds;
            }
            else if (boosted)
            {
                boosted = false;
                Application.backgroundLoadingPriority = ThreadPriority.Normal;
                QualitySettings.asyncUploadTimeSlice = originalUploadMilliseconds;
            }
        }

        private static void BeginLobby()
        {
            lobbyStart = Time.realtimeSinceStartup;
        }

        private static void EndLobby()
        {
            landing = false;
            if (lobbyStart < 0f) return;
            Report("Ship", lobbyStart);
            lobbyStart = -1f;
        }

        private static void BeginLanding(string sceneName)
        {
            if (sceneName == "SampleSceneRelay" || sceneName == "MainMenu") return;
            landing = true;
            landingStart = Time.realtimeSinceStartup;
        }

        private static void BeforeDungeon(RoundManager __instance)
        {
            dungeonStart = Time.realtimeSinceStartup;
            if (landing) Report("Moon scene", landingStart);
            DunGen.DungeonGenerator generator = __instance.dungeonGenerator.Generator;
            generator.MaxAsyncFrameMilliseconds = Mathf.Max(generator.MaxAsyncFrameMilliseconds, DungeonFrameMilliseconds);
        }

        private static void AfterDungeon()
        {
            Report("Dungeon", dungeonStart);
        }

        private static void EndLanding()
        {
            if (!landing) return;
            landing = false;
            Report("Whole landing", landingStart);
        }

        private static void Report(string name, float start)
        {
            Plugin.Log.LogInfo($"{name} loaded in {Time.realtimeSinceStartup - start:0.0} s");
        }
    }
}
