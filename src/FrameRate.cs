using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>V-Sync를 끄고, 멈칫한 뒤 밀린 물리 계산을 제한하고, 대기 프레임을 줄이고, 1분마다 평균 FPS를 로그에 남긴다. 화질은 바꾸지 않는다.</summary>
    public sealed class FrameRate : MonoBehaviour
    {
        private const float SettingsInterval = 5f;
        private const float ReportSeconds = 60f;
        private const float MaxCatchUpSeconds = 0.1f;
        private const int QueuedFrames = 1;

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
                // 게임 설정이나 Sponge가 다시 켤 수 있어 주기적으로 끈다.
                if (Plugin.DisableVSync.Value) QualitySettings.vSyncCount = 0;
                if (Plugin.ReduceInputLag.Value) LimitQueuedFrames();
                if (Plugin.LimitPhysicsCatchUp.Value) Time.maximumDeltaTime = Mathf.Min(Time.maximumDeltaTime, MaxCatchUpSeconds);
            }
            if (GameNetworkManager.Instance != null && GameNetworkManager.Instance.localPlayerController != null) ReportFps(delta);
        }

        // 화질 단계가 바뀌면 값이 돌아가므로 주기적으로 확인한다.
        private static void LimitQueuedFrames()
        {
            int queued = QualitySettings.maxQueuedFrames;
            if (queued == QueuedFrames) return;
            QualitySettings.maxQueuedFrames = QueuedFrames;
            Plugin.Log.LogInfo($"Queued frames {queued} -> {QueuedFrames}");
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
