using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SuperLiteLethal
{
    /// <summary>게임을 켤 때 실행 모드 창 대신 메인 화면이 나올 때까지 진행률을 띄운다.</summary>
    public sealed class StartupScreen : MonoBehaviour
    {
        private const float FinishedSeconds = 0.25f;
        private const float FillPerSecond = 1.5f;

        /// <summary>예상하지 못한 이유로 멈춰도 게임 화면을 계속 가리지 않게 한다.</summary>
        private const float MaximumSeconds = 90f;

        private static StartupScreen instance;

        private StartupStage stage;
        private AsyncOperation operation;
        private GameObject canvasObject;
        private Image ring;
        private TextMeshProUGUI percent;
        private TextMeshProUGUI label;
        private bool korean;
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
            // 게임 글꼴을 쓴다. 한글 모드가 글꼴을 바꿨다면 그것을 따라간다.
            PreInitSceneScript setup = FindObjectOfType<PreInitSceneScript>();
            if (setup == null || setup.headerText == null || setup.headerText.font == null) return;
            percent.font = setup.headerText.font;
            label.font = setup.headerText.font;
            korean = LoadingUi.HasKorean(label.font);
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
            label.text = StartupProgress.Describe(stage, korean);
        }

        private void Create()
        {
            // FPS 표시(1000)보다 아래, 게임 화면보다 위에 둔다.
            canvasObject = LoadingUi.CreateCanvas("SuperLiteLethal Startup", transform, 998);
            // 뒤에 가려진 실행 모드 버튼이 눌리지 않게 클릭을 막는다.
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
