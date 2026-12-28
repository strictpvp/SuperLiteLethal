using UnityEngine;

namespace SuperLiteLethal
{
    public enum StartupStage
    {
        Settings,
        Translation,
        Systems,
        Menu,
        Finished
    }

    /// <summary>단계마다 정해 둔 구간으로 시작 진행률을 어림한다.</summary>
    public static class StartupProgress
    {
        /// <summary>Unity는 파일을 다 읽으면 0.9에서 멈추고 나머지는 장면을 켤 때 한꺼번에 처리한다.</summary>
        private const float SceneRead = 0.9f;

        public static float Estimate(StartupStage stage, float scene)
        {
            float read = Mathf.Clamp01(scene / SceneRead);
            switch (stage)
            {
                case StartupStage.Translation: return 0.1f;
                case StartupStage.Systems: return 0.15f + 0.2f * read;
                case StartupStage.Menu: return 0.4f + 0.55f * read;
                case StartupStage.Finished: return 1f;
                default: return 0.05f;
            }
        }

        public static string Describe(StartupStage stage, bool korean)
        {
            switch (stage)
            {
                case StartupStage.Translation: return korean ? "번역 파일 받는 중" : "Downloading translation";
                case StartupStage.Systems: return korean ? "게임 시스템 불러오는 중" : "Loading game systems";
                case StartupStage.Menu: return korean ? "메인 화면 불러오는 중" : "Loading main menu";
                case StartupStage.Finished: return korean ? "완료" : "Done";
                default: return korean ? "설정 불러오는 중" : "Loading settings";
            }
        }
    }
}
