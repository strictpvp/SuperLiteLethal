using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>멈칫한 뒤 밀린 물리 계산을 제한하고, 1분마다 평균 FPS를 로그에 남긴다. 화질은 바꾸지 않는다.</summary>
    public sealed class FrameRate : MonoBehaviour
    {
        private const float SettingsInterval = 5f;
        private const float ReportSeconds = 60f;
        private const float MaxCatchUpSeconds = 0.1f;

        private float settingsTimer;
        private float reportTime;
        private int reportFrames;

        private void Update()
        {
            float delta = Time.unscaledDeltaTime;
            settingsTimer -= delta;
            if (settingsTimer <= 0f)
            {
                settingsTimer = SettingsInterval;
                if (Plugin.LimitPhysicsCatchUp.Value) Time.maximumDeltaTime = Mathf.Min(Time.maximumDeltaTime, MaxCatchUpSeconds);
            }
            if (GameNetworkManager.Instance != null && GameNetworkManager.Instance.localPlayerController != null) ReportFps(delta);
        }

        private void ReportFps(float delta)
        {
            reportTime += delta;
            reportFrames++;
            if (reportTime < ReportSeconds) return;
            Plugin.Log.LogInfo($"Average {reportFrames / reportTime:0.0} FPS, empty slots skipped {EmptyPlayerSlots.SleepingCount}");
            reportTime = 0f;
            reportFrames = 0;
        }
    }
}
