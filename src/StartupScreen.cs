using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SuperLiteLethal
{
    /// <summary>Shows the progress from launch until the main menu appears, instead of the launch mode window.</summary>
    public sealed class StartupScreen : MonoBehaviour
    {
        private const float FinishedSeconds = 0.25f;
        private const float FillPerSecond = 1.5f;

        /// <summary>Keeps the screen from covering the game forever if something stops unexpectedly.</summary>
        private const float MaximumSeconds = 90f;

        private static StartupScreen instance;

        private StartupStage stage;
        private AsyncOperation operation;
        private GameObject canvasObject;
        private Image ring;
        private TextMeshProUGUI percent;
        private TextMeshProUGUI label;
        private float start;
        private float finishedAt;
        private float shown;
        private int shownPercent = -1;

        internal static void Show(StartupStage next, AsyncOperation loading = null)
        {
            if (instance != null) instance.SetStage(next, loading);
        }

        internal static void Close()
        {
            if (instance == null) return;
            Destroy(instance.canvasObject);
            Destroy(instance);
            instance = null;
        }

        private void Awake()
        {
            instance = this;
            start = Time.realtimeSinceStartup;
            Create();
            UpdateLabel();
        }

        private void Start()
        {
            // Use the game's font, including a replacement from a translation mod.
            PreInitSceneScript setup = FindObjectOfType<PreInitSceneScript>();
            if (setup == null || setup.headerText == null || setup.headerText.font == null) return;
            percent.font = setup.headerText.font;
            label.font = setup.headerText.font;
            UpdateLabel();
        }

        private void Update()
        {
            float now = Time.realtimeSinceStartup;
            if (now - start > MaximumSeconds || (stage == StartupStage.Finished && now - finishedAt > FinishedSeconds))
            {
                if (stage == StartupStage.Finished) Plugin.Log.LogInfo($"Main menu ready {finishedAt - start:0.0} s after the startup screen");
                Close();
                return;
            }
            float target = StartupProgress.Estimate(stage, operation == null ? 0f : operation.progress);
            shown = stage == StartupStage.Finished ? 1f : Mathf.MoveTowards(shown, Mathf.Max(shown, target), FillPerSecond * Mathf.Min(Time.unscaledDeltaTime, 0.1f));
            ring.fillAmount = shown;
            int value = Mathf.FloorToInt(shown * 100f);
            if (value == shownPercent) return;
            shownPercent = value;
            percent.SetText("{0}%", value);
        }

        private void SetStage(StartupStage next, AsyncOperation loading)
        {
            operation = loading;
            if (stage == next) return;
            stage = next;
            if (next == StartupStage.Finished) finishedAt = Time.realtimeSinceStartup;
            UpdateLabel();
        }

        private void UpdateLabel()
        {
            label.text = StartupProgress.Describe(stage);
        }

        private void Create()
        {
            // Below the FPS display (1000) and above the game's screens.
            canvasObject = LoadingUi.CreateCanvas("SuperLiteLethal Startup", transform, 998);
            // Block clicks so that the launch mode buttons behind the screen are not pressed.
            canvasObject.AddComponent<GraphicRaycaster>();
            Image background = LoadingUi.AddImage(canvasObject.transform, "Background", Color.black);
            background.raycastTarget = true;
            Stretch(background.rectTransform);

            LoadingUi.AddRing(canvasObject.transform, out Image track, out ring);
            percent = LoadingUi.AddText(canvasObject.transform, "Percent", TextAlignmentOptions.Center);
            label = LoadingUi.AddText(canvasObject.transform, "Label", TextAlignmentOptions.Center);
            float size = Mathf.Max(120f, Screen.height / 5f);
            var ringSize = new Vector2(size, size);
            Center(track.rectTransform, ringSize, 0f);
            Center(ring.rectTransform, ringSize, 0f);
            Center(percent.rectTransform, ringSize, 0f);
            percent.fontSize = size * 0.22f;
            Center(label.rectTransform, new Vector2(Screen.width * 0.9f, size * 0.4f), -size * 0.8f);
            label.fontSize = size * 0.17f;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.sizeDelta = new Vector2(0f, 0f);
        }

        private static void Center(RectTransform rect, Vector2 size, float y)
        {
            rect.sizeDelta = size;
            rect.anchoredPosition = new Vector2(0f, y);
        }
    }
}
