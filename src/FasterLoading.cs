using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>화면이 로딩으로 가려진 동안 프레임마다 더 많은 로딩 작업을 하게 한다. 플레이 중에는 원래 값으로 돌린다.</summary>
    public sealed class FasterLoading : MonoBehaviour
    {
        /// <summary>
        /// 게임은 던전 생성을 한 번에 1ms로 제한해 거의 매 단계마다 다음 프레임을 기다린다.
        /// 이 시간에는 프레임을 그리는 시간도 들어갈 수 있어, 한 프레임보다 넉넉하게 잡는다.
        /// </summary>
        private const float DungeonFrameMilliseconds = 100f;

        /// <summary>텍스처와 메시를 GPU로 올리는 데 프레임마다 쓰는 시간(ms).</summary>
        private const int UploadMilliseconds = 16;

        /// <summary>착륙이 취소되거나 오류가 나도 로딩 설정이 계속 남지 않게 한다.</summary>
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
                // 게임이 시작 화면에서 값을 되돌리므로 달라졌을 때마다 다시 넣는다.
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
