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

    /// <summary>Estimates the startup progress from a fixed range for each stage.</summary>
    public static class StartupProgress
    {
        /// <summary>Unity stops at 0.9 once the files are read and does the rest at once when the scene is activated.</summary>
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

        public static string Describe(StartupStage stage)
        {
            switch (stage)
            {
                case StartupStage.Translation: return "Downloading translation";
                case StartupStage.Systems: return "Loading game systems";
                case StartupStage.Menu: return "Loading main menu";
                case StartupStage.Finished: return "Done";
                default: return "Loading settings";
            }
        }
    }
}
