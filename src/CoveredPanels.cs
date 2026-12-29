using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace SuperLiteLethal
{
    /// <summary>
    /// The game view is an opaque image that covers the whole HUD canvas, but two full screen panels behind it are blended
    /// first at the monitor's resolution. They are left out while the image hides them completely.
    /// </summary>
    public static class CoveredPanels
    {
        /// <summary>Less than half a pixel, as a share of the screen.</summary>
        private const float Tolerance = 0.0001f;

        public static bool Enabled = true;

        private static readonly Vector3[] corners = new Vector3[4];
        private static RawImage screen;
        private static Image[] panels = new Image[0];
        private static bool hidden;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HUDManager), "Awake"), postfix: new HarmonyMethod(typeof(CoveredPanels), nameof(AfterAwake)));
            // Runs after animations and LateUpdate, so a shaking screen is judged at its final position.
            Canvas.willRenderCanvases += BeforeCanvases;
        }

        private static void AfterAwake(HUDManager __instance)
        {
            screen = __instance.playerScreenTexture;
            hidden = false;
            panels = screen == null ? new Image[0] : System.Array.FindAll(screen.GetComponentsInParent<Image>(true), image => image.GetComponent<Mask>() == null);
        }

        private static void BeforeCanvases()
        {
            if (screen == null || panels.Length == 0) return;
            bool hide = Enabled && CoversView();
            if (!hide && !hidden) return;
            hidden = hide;
            foreach (Image panel in panels)
            {
                if (panel == null) continue;
                CanvasRenderer renderer = panel.canvasRenderer;
                float alpha = hide ? 0f : 1f;
                if (renderer.GetAlpha() != alpha) renderer.SetAlpha(alpha);
            }
        }

        private static bool CoversView()
        {
            if (!screen.isActiveAndEnabled || screen.color.a < 1f || screen.canvasRenderer.GetInheritedAlpha() < 1f || !(screen.texture is RenderTexture)) return false;
            if (screen.material != screen.defaultMaterial || screen.uvRect != new Rect(0f, 0f, 1f, 1f)) return false;
            Camera camera = screen.canvas != null ? screen.canvas.worldCamera : null;
            if (camera == null) return false;
            screen.rectTransform.GetWorldCorners(corners);
            for (int i = 0; i < corners.Length; i++) corners[i] = camera.WorldToViewportPoint(corners[i]);
            // Bottom left, top left, top right, bottom right. A tilted screen can uncover the corners.
            if (Mathf.Abs(corners[0].x - corners[1].x) > Tolerance || Mathf.Abs(corners[0].y - corners[3].y) > Tolerance) return false;
            return corners[0].x <= Tolerance && corners[0].y <= Tolerance && corners[2].x >= 1f - Tolerance && corners[2].y >= 1f - Tolerance;
        }
    }
}
