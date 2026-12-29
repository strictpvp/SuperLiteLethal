using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>
    /// The condensation on the helmet glass is only visible in rain or steam. The rest of the time its alpha is 0 and it changes nothing,
    /// yet every pixel of the screen is lit for it, so it is not drawn while the alpha is exactly 0.
    /// </summary>
    public static class InvisibleGlass
    {
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int BlendMode = Shader.PropertyToID("_BlendMode");
        private static readonly int PreserveSpecular = Shader.PropertyToID("_EnableBlendModePreserveSpecularLighting");
        private static readonly int AlphaRemapMin = Shader.PropertyToID("_AlphaRemapMin");

        public static bool Enabled = true;

        private static HUDManager owner;
        private static Renderer[] glass = new Renderer[0];
        private static bool hidden;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HUDManager), "HelmetCondensationDrops"), postfix: new HarmonyMethod(typeof(InvisibleGlass), nameof(AfterDrops)));
        }

        private static void AfterDrops(HUDManager __instance)
        {
            Material material = __instance.helmetCondensationMaterial;
            if (owner != __instance)
            {
                owner = __instance;
                hidden = false;
                glass = Find(material);
            }
            bool hide = Enabled && material != null && LeavesNoTrace(material);
            if (hide == hidden) return;
            hidden = hide;
            foreach (Renderer renderer in glass)
            {
                if (renderer != null) renderer.forceRenderingOff = hide;
            }
        }

        private static Renderer[] Find(Material material)
        {
            if (material == null) return new Renderer[0];
            return System.Array.FindAll(Resources.FindObjectsOfTypeAll<Renderer>(), renderer => renderer.gameObject.scene.IsValid() && renderer.sharedMaterials.Length == 1 && renderer.sharedMaterial == material);
        }

        // An alpha of 0 only equals drawing nothing with plain alpha blending and specular light that follows the alpha.
        private static bool LeavesNoTrace(Material material)
        {
            return material.GetColor(BaseColor).a == 0f && material.GetFloat(BlendMode) == 0f && material.GetFloat(PreserveSpecular) == 0f && material.GetFloat(AlphaRemapMin) == 0f;
        }
    }
}
