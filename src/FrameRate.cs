using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>V-Sync 대신 프레임 제한을 쓰고, 멈칫한 뒤 밀린 물리 계산을 제한하고, 대기 프레임을 줄이고, 1분마다 평균 FPS를 로그에 남긴다. 화질은 바꾸지 않는다.</summary>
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
                ApplyFrameCap();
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

        private static void ApplyFrameCap()
        {
            if (!Plugin.DisableVSync.Value) return;
            // 메뉴에서 더 낮은 제한을 골랐으면 그 값을 존중한다.
            int cap = Application.targetFrameRate;
            if (QualitySettings.vSyncCount == 0 && cap > 0 && cap <= Plugin.FrameCap.Value) return;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Plugin.FrameCap.Value;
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
