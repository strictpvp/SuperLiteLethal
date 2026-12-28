using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SuperLiteLethal
{
    /// <summary>실행 모드를 온라인으로 고르고 부팅 화면을 건너뛰어 메인 화면으로 간다. 그동안 StartupScreen을 띄운다.</summary>
    public static class QuickStart
    {
        private const float MaximumDownloadSeconds = 20f;

        public static void Patch(Harmony harmony)
        {
            Postfix(harmony, typeof(PreInitSceneScript), "SetLaunchPanelsEnabled", nameof(ShowFirstSetup));
            Postfix(harmony, typeof(PreInitSceneScript), "EnableFileCorruptedScreen", nameof(ShowGameScreen));
            Postfix(harmony, typeof(PreInitSceneScript), "SkipToFinalSetting", nameof(ChooseOnline));
            Postfix(harmony, typeof(PreInitSceneScript), "loadSceneDelayed", nameof(LoadAsync));
            Postfix(harmony, typeof(InitializeGame), "SendToNextScene", nameof(SkipBootScreen));
            Postfix(harmony, typeof(MenuManager), "Start", nameof(FinishAtMenu));
        }

        private static void Postfix(Harmony harmony, Type type, string method, string postfix)
        {
            harmony.Patch(AccessTools.DeclaredMethod(type, method), postfix: new HarmonyMethod(typeof(QuickStart), postfix));
        }

        // 첫 실행에는 밝기 설정을 해야 하므로 게임 화면을 보여 준다.
        private static void ShowFirstSetup()
        {
            if (!IngamePlayerSettings.Instance.settings.playerHasFinishedSetup) StartupScreen.Close();
        }

        private static void ShowGameScreen()
        {
            StartupScreen.Close();
        }

        // 게임은 저장 파일을 정상적으로 읽었고 첫 설정도 끝났을 때만 이 메서드를 부른다.
        private static void ChooseOnline(PreInitSceneScript __instance)
        {
            __instance.ChooseLaunchOption(true);
        }

        // 원래 코루틴은 화면을 멈춘 채 불러온다. 진행률을 알 수 있게 비동기로 바꾼다.
        private static void LoadAsync(bool online, ref IEnumerator __result)
        {
            __result = LoadInitScene(online ? "InitScene" : "InitSceneLANMode");
        }

        private static IEnumerator LoadInitScene(string sceneName)
        {
            FieldInfo downloading = FindTranslationDownload();
            if (downloading != null)
            {
                float start = Time.realtimeSinceStartup;
                while ((bool)downloading.GetValue(null) && Time.realtimeSinceStartup - start < MaximumDownloadSeconds)
                {
                    StartupScreen.Show(StartupStage.Translation);
                    yield return null;
                }
            }
            yield return Load(sceneName, StartupStage.Systems);
        }

        /// <summary>LCKR은 번역 파일을 받는 동안 실행 모드 버튼을 막는다. 그 신호를 똑같이 기다린다.</summary>
        private static FieldInfo FindTranslationDownload()
        {
            Type translation = AccessTools.TypeByName("LCKR.Patches.TranslationManager");
            FieldInfo field = translation == null ? null : AccessTools.DeclaredField(translation, "isDownloadingFiles");
            return field != null && field.IsStatic && field.FieldType == typeof(bool) ? field : null;
        }

        private static void SkipBootScreen(InitializeGame __instance, ref IEnumerator __result, ref bool ___hasSkipped)
        {
            // 한 번만 나오는 컷신은 건너뛰지 않는다.
            if (__instance.playColdOpenCinematic || __instance.playColdOpenCinematic2)
            {
                StartupScreen.Close();
                return;
            }
            // 불러오는 중에 Esc를 눌러 메인 화면을 두 번 불러오지 않게 한다.
            ___hasSkipped = true;
            __result = Load("MainMenu", StartupStage.Menu);
        }

        private static IEnumerator Load(string sceneName, StartupStage stage)
        {
            AsyncOperation operation = SceneManager.LoadSceneAsync(sceneName);
            StartupScreen.Show(stage, operation);
            yield return operation;
        }

        private static void FinishAtMenu(MenuManager __instance)
        {
            if (!__instance.isInitScene) StartupScreen.Show(StartupStage.Finished);
        }
    }
}
