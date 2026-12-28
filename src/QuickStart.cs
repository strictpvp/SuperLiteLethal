using HarmonyLib;

namespace SuperLiteLethal
{
    /// <summary>실행 모드를 온라인으로 고르고 부팅 화면을 건너뛰어 바로 메인 화면으로 간다.</summary>
    public static class QuickStart
    {
        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(PreInitSceneScript), "SkipToFinalSetting"), postfix: new HarmonyMethod(typeof(QuickStart), nameof(ChooseOnline)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(InitializeGame), "Start"), prefix: new HarmonyMethod(typeof(QuickStart), nameof(SkipBootScreen)));
        }

        // 게임은 저장 파일을 정상적으로 읽었고 첫 설정도 끝났을 때만 이 메서드를 부른다.
        // 그래서 첫 실행의 밝기 설정과 저장 파일 손상 안내는 그대로 나온다.
        private static void ChooseOnline(PreInitSceneScript __instance)
        {
            __instance.ChooseLaunchOption(true);
        }

        private static void SkipBootScreen(InitializeGame __instance)
        {
            // 한 번만 나오는 컷신은 건너뛰지 않는다.
            if (!__instance.playColdOpenCinematic && !__instance.playColdOpenCinematic2) __instance.runBootUpScreen = false;
        }
    }
}
