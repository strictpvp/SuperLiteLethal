using TMPro;
using UnityEngine;

namespace SuperLiteLethal
{
    public enum ScreenCorner
    {
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight
    }

    /// <summary>Shows the FPS in a corner of the screen. Settings apply immediately, also during a game.</summary>
    public sealed class FpsDisplay : MonoBehaviour
    {
        private const float RefreshSeconds = 0.5f;
        private const float Margin = 12f;

        private static readonly Color HudOrange = new Color(1f, 0.42f, 0.05f, 0.9f);

        private GameObject canvasObject;
        private TextMeshProUGUI label;
        private bool usesHudFont;
        private float elapsed;
        private int frames;
        private int previousFps = -1;
        private int previousHeight;
        private ScreenCorner previousCorner;

        private void Update()
        {
            if (!Plugin.ShowFps.Value)
            {
                if (canvasObject != null && canvasObject.activeSelf) canvasObject.SetActive(false);
                return;
            }
            if (canvasObject == null) Create();
            if (!canvasObject.activeSelf)
            {
                canvasObject.SetActive(true);
                elapsed = 0f;
                frames = 0;
            }

            elapsed += Time.unscaledDeltaTime;
            frames++;
            if (elapsed < RefreshSeconds) return;
            UseHudFont();
            Place();
            // SetText with a number does not allocate a new string.
            int fps = Mathf.RoundToInt(frames / elapsed);
            if (fps != previousFps) label.SetText("{0} FPS", fps);
            previousFps = fps;
            elapsed = 0f;
            frames = 0;
        }

        private void Create()
        {
            previousFps = -1;
            previousHeight = -1;
            usesHudFont = false;
            canvasObject = new GameObject("SuperLiteLethal FPS");
            canvasObject.transform.SetParent(transform, false);
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;

            var textObject = new GameObject("Text");
            textObject.transform.SetParent(canvasObject.transform, false);
            label = textObject.AddComponent<TextMeshProUGUI>();
            label.color = HudOrange;
            label.raycastTarget = false;
            label.enableWordWrapping = false;
            label.rectTransform.sizeDelta = new Vector2(200f, 40f);
            Place();
        }

        private void UseHudFont()
        {
            if (usesHudFont || HUDManager.Instance == null || HUDManager.Instance.weightCounter == null) return;
            label.font = HUDManager.Instance.weightCounter.font;
            usesHudFont = true;
        }

        private void Place()
        {
            ScreenCorner corner = Plugin.FpsCorner.Value;
            int height = Screen.height;
            if (corner == previousCorner && height == previousHeight) return;
            previousHeight = height;
            previousCorner = corner;
            bool right = corner == ScreenCorner.TopRight || corner == ScreenCorner.BottomRight;
            bool top = corner == ScreenCorner.TopLeft || corner == ScreenCorner.TopRight;
            var anchor = new Vector2(right ? 1f : 0f, top ? 1f : 0f);
            RectTransform rect = label.rectTransform;
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = new Vector2(right ? -Margin : Margin, top ? -Margin : Margin);
            label.fontSize = Mathf.Max(14f, height / 45f);
            if (top) label.alignment = right ? TextAlignmentOptions.TopRight : TextAlignmentOptions.TopLeft;
            else label.alignment = right ? TextAlignmentOptions.BottomRight : TextAlignmentOptions.BottomLeft;
        }
    }
}
