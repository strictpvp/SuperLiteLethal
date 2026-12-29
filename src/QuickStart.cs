using System;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SuperLiteLethal
{
    /// <summary>Picks online mode, skips the boot screen and goes to the main menu. StartupScreen is shown meanwhile.</summary>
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
            // A finalizer also runs when the menu's Start fails, so the loading screen never stays in front of the menu.
            harmony.Patch(AccessTools.DeclaredMethod(typeof(MenuManager), "Start"), finalizer: new HarmonyMethod(typeof(QuickStart), nameof(FinishAtMenu)));
        }

        private static void Postfix(Harmony harmony, Type type, string method, string postfix)
        {
            harmony.Patch(AccessTools.DeclaredMethod(type, method), postfix: new HarmonyMethod(typeof(QuickStart), postfix));
        }

        // The first launch asks for the brightness, so the game's own screen has to be visible.
        private static void ShowFirstSetup()
        {
            if (!IngamePlayerSettings.Instance.settings.playerHasFinishedSetup) StartupScreen.Close();
        }

        private static void ShowGameScreen()
        {
            StartupScreen.Close();
        }

        // The game calls this only after the save files were read correctly and the first-time setup is done.
        private static void ChooseOnline(PreInitSceneScript __instance)
        {
            __instance.ChooseLaunchOption(true);
        }

        // The original coroutine freezes the screen while loading. Load asynchronously so that progress can be shown.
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

        /// <summary>LCKR blocks the launch mode buttons while it downloads its translation. Wait for the same signal.</summary>
        private static FieldInfo FindTranslationDownload()
        {
            Type translation = AccessTools.TypeByName("LCKR.Patches.TranslationManager");
            FieldInfo field = translation == null ? null : AccessTools.DeclaredField(translation, "isDownloadingFiles");
            return field != null && field.IsStatic && field.FieldType == typeof(bool) ? field : null;
        }

        private static void SkipBootScreen(InitializeGame __instance, ref IEnumerator __result, ref bool ___hasSkipped)
        {
            // Do not skip cutscenes that play only once.
            if (__instance.playColdOpenCinematic || __instance.playColdOpenCinematic2)
            {
                StartupScreen.Close();
                return;
            }
            // Keep Esc from loading the main menu a second time while it is loading.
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
