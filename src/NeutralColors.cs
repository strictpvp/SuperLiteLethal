using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering.RenderGraphModule;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// HDRP runs its color step over every pixel of a camera even when no color effect is set, which is common for the HUD camera.
    /// The step is skipped while every effect in it is off or neutral, and comes back as soon as one is used.
    /// The color table of the step rounds every color up a little, so without it the picture is about 1 of 255 steps darker.
    /// </summary>
    public static class NeutralColors
    {
        public static bool Enabled = true;

        private static bool hasNeutralCurves;
        private static long neutralCurves;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "UberPass"), prefix: new HarmonyMethod(typeof(NeutralColors), nameof(BeforeColors)));
        }

        private static bool BeforeColors(HDRenderPipeline __instance, HDCamera hdCamera, TextureHandle source, ref TextureHandle __result)
        {
            if (!Enabled || !IsNeutral(__instance, hdCamera)) return true;
            __result = source;
            return false;
        }

        private static bool IsNeutral(HDRenderPipeline pipeline, HDCamera camera)
        {
            // These need the step for something other than an effect.
            if (camera.DynResRequest.enabled || HDRenderPipeline.HDROutputActiveForCameraType(camera)) return false;
            if (pipeline.m_CurrentDebugDisplaySettings.data.fullScreenDebugMode != FullScreenDebugMode.None) return false;
            if (pipeline.GetUberFeatureFlags(camera, false) != UberPostFeatureFlags.None) return false;

            return !pipeline.m_Bloom.IsActive() && !HasGrading(camera.volumeStack);
        }

        /// <summary>Whether any of the effects that change colors is in use.</summary>
        internal static bool HasGrading(VolumeStack stack)
        {
            if (stack.GetComponent<Tonemapping>().IsActive() || stack.GetComponent<ColorAdjustments>().IsActive()) return true;
            if (stack.GetComponent<WhiteBalance>().IsActive() || stack.GetComponent<ChannelMixer>().IsActive() || stack.GetComponent<SplitToning>().IsActive()) return true;
            if (stack.GetComponent<LiftGammaGain>().IsActive() || stack.GetComponent<ShadowsMidtonesHighlights>().IsActive()) return true;
            return GradingTables.HashCurves(stack.GetComponent<ColorCurves>()) != NeutralCurves();
        }

        private static long NeutralCurves()
        {
            if (hasNeutralCurves) return neutralCurves;
            ColorCurves curves = ScriptableObject.CreateInstance<ColorCurves>();
            neutralCurves = GradingTables.HashCurves(curves);
            Object.Destroy(curves);
            hasNeutralCurves = true;
            return neutralCurves;
        }
    }
}
