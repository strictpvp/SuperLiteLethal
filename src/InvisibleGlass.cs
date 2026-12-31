using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>
    /// Two transparent surfaces always cover the whole view: the condensation on the helmet glass, which is only visible in
    /// rain or steam, and a quad in front of the camera that is never visible. With an alpha of 0 they change nothing,
    /// yet every pixel of the screen is lit for them. The condensation is not drawn while its alpha is exactly 0.
    /// The quad has to stay in the frame, because HDRP skips a pass that the game's screen filter relies on without it,
    /// so it is shrunk until it covers no pixels.
    /// </summary>
    public static class InvisibleGlass
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int BlendMode = Shader.PropertyToID("_BlendMode");
        private static readonly int PreserveSpecular = Shader.PropertyToID("_EnableBlendModePreserveSpecularLighting");
        private static readonly int AlphaRemapMin = Shader.PropertyToID("_AlphaRemapMin");

        public static bool Enabled = true;

        private const string QuadName = "Quad_FixFogRendering";
        private const float QuadShrink = 0.0001f;

        private static readonly Dictionary<Renderer, Vector3> quadScales = new Dictionary<Renderer, Vector3>();

        private static HUDManager owner;
        private static Renderer[] condensation = new Renderer[0];
        private static Renderer[] quads = new Renderer[0];

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HUDManager), "HelmetCondensationDrops"), postfix: new HarmonyMethod(typeof(InvisibleGlass), nameof(AfterDrops)));
        }

        private static void AfterDrops(HUDManager __instance)
        {
            if (owner != __instance)
            {
                owner = __instance;
                FindSurfaces(__instance.helmetCondensationMaterial);
                quadScales.Clear();
            }
            foreach (Renderer surface in condensation)
            {
                if (surface == null) continue;
                bool hide = Enabled && LeavesNoTrace(surface.sharedMaterial);
                if (surface.forceRenderingOff != hide) surface.forceRenderingOff = hide;
            }
            foreach (Renderer quad in quads)
            {
                if (quad != null) Shrink(quad, Enabled && LeavesNoTrace(quad.sharedMaterial));
            }
        }

        private static void Shrink(Renderer quad, bool shrink)
        {
            if (shrink == quadScales.TryGetValue(quad, out Vector3 scale)) return;
            Transform transform = quad.transform;
            if (shrink)
            {
                scale = transform.localScale;
                quadScales.Add(quad, scale);
                transform.localScale = scale * QuadShrink;
                return;
            }
            transform.localScale = scale;
            quadScales.Remove(quad);
        }

        private static void FindSurfaces(Material material)
        {
            var surfaces = new List<Renderer>();
            var fogQuads = new List<Renderer>();
            var materials = new List<Material>();
            foreach (Renderer renderer in Resources.FindObjectsOfTypeAll<Renderer>())
            {
                if (!renderer.gameObject.scene.IsValid()) continue;
                renderer.GetSharedMaterials(materials);
                if (materials.Count != 1) continue;
                if (material != null && materials[0] == material) surfaces.Add(renderer);
                if (renderer.name.StartsWith(QuadName)) fogQuads.Add(renderer);
            }
            condensation = surfaces.ToArray();
            quads = fogQuads.ToArray();
        }

        // An alpha of 0 only equals drawing nothing with plain alpha blending and specular light that follows the alpha.
        private static bool LeavesNoTrace(Material material)
        {
            if (material == null || !material.HasProperty(BaseColor) || !material.HasProperty(BlendMode) || !material.HasProperty(PreserveSpecular) || !material.HasProperty(AlphaRemapMin)) return false;
            return material.GetColor(BaseColor).a == 0f && material.GetFloat(BlendMode) == 0f && material.GetFloat(PreserveSpecular) == 0f && material.GetFloat(AlphaRemapMin) == 0f;
        }
    }
}
