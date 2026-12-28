using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SuperLiteLethal
{
    /// <summary>시작 화면과 행성 로딩 표시가 함께 쓰는 원형 진행률과 글자.</summary>
    internal static class LoadingUi
    {
        private const int RingPixels = 256;
        private const float RingThickness = 0.16f;

        internal static Color HudOrange(float alpha)
        {
            return new Color(1f, 0.42f, 0.05f, alpha);
        }

        internal static GameObject CreateCanvas(string name, Transform parent, int sortingOrder)
        {
            var canvasObject = new GameObject(name);
            canvasObject.transform.SetParent(parent, false);
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            return canvasObject;
        }

        /// <summary>흐린 바탕 원과 그 위에 채워지는 원을 만든다.</summary>
        internal static void AddRing(Transform parent, out Image track, out Image ring)
        {
            Sprite sprite = CreateRing();
            track = AddImage(parent, "Track", HudOrange(0.18f));
            track.sprite = sprite;
            ring = AddImage(parent, "Ring", HudOrange(0.95f));
            ring.sprite = sprite;
            ring.type = Image.Type.Filled;
            ring.fillMethod = Image.FillMethod.Radial360;
            ring.fillOrigin = (int)Image.Origin360.Top;
            ring.fillClockwise = true;
        }

        internal static Image AddImage(Transform parent, string name, Color color)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            Image image = child.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        internal static TextMeshProUGUI AddText(Transform parent, string name, TextAlignmentOptions alignment)
        {
            var child = new GameObject(name);
            child.transform.SetParent(parent, false);
            TextMeshProUGUI label = child.AddComponent<TextMeshProUGUI>();
            label.color = HudOrange(0.95f);
            label.raycastTarget = false;
            label.enableWordWrapping = false;
            label.alignment = alignment;
            return label;
        }

        /// <summary>한글 글꼴 모드가 없으면 한글이 네모로 나온다.</summary>
        internal static bool HasKorean(TMP_FontAsset font)
        {
            return font != null && font.HasCharacter('로', true, true) && font.HasCharacter('딩', true, true);
        }

        private static Sprite CreateRing()
        {
            var pixels = new Color32[RingPixels * RingPixels];
            float center = (RingPixels - 1) / 2f;
            float outer = RingPixels / 2f - 1f;
            float inner = outer * (1f - RingThickness);
            for (int y = 0; y < RingPixels; y++)
            {
                for (int x = 0; x < RingPixels; x++)
                {
                    float distance = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                    float alpha = Mathf.Clamp01(outer - distance) * Mathf.Clamp01(distance - inner);
                    pixels[y * RingPixels + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            // LethalSponge의 메모리 정리에 지워지지 않게 한다.
            var texture = new Texture2D(RingPixels, RingPixels, TextureFormat.RGBA32, false) { name = "SuperLiteLethal Ring", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, RingPixels, RingPixels), new Vector2(0.5f, 0.5f));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}
