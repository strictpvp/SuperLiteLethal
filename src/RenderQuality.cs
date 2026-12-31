using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    public enum RenderQuality
    {
        Original,
        Performance,
        Minimum
    }

    /// <summary>Change only the current render, leaving camera assets, fog and the HUD alone.</summary>
    internal static class RenderQualityPatch
    {
        internal static RenderQuality Mode;

        internal static void Patch(Harmony harmony)
        {
            var aggregate = AccessTools.DeclaredMethod(typeof(FrameSettings), "AggregateFrameSettings", new[]
            {
                typeof(FrameSettings).MakeByRefType(), typeof(Camera), typeof(HDAdditionalCameraData),
                typeof(FrameSettings).MakeByRefType(), typeof(RenderPipelineSettings)
            });
            harmony.Patch(aggregate, postfix: new HarmonyMethod(typeof(RenderQualityPatch), nameof(Apply)));
        }

        private static void Apply(ref FrameSettings aggregatedFrameSettings, Camera camera)
        {
            StartOfRound round = StartOfRound.Instance;
            if (round == null || camera == null || camera != round.activeCamera || camera.cameraType != CameraType.Game) return;
            ref FrameSettings settings = ref aggregatedFrameSettings;
            settings.SetEnabled(FrameSettingsField.SSR, false);
            settings.SetEnabled(FrameSettingsField.TransparentSSR, false);
            settings.SetEnabled(FrameSettingsField.SSGI, false);
            settings.SetEnabled(FrameSettingsField.SSAO, false);
            settings.SetEnabled(FrameSettingsField.ContactShadows, false);
            settings.SetEnabled(FrameSettingsField.MotionBlur, false);
            settings.SetEnabled(FrameSettingsField.DepthOfField, false);
            if (Mode != RenderQuality.Minimum) return;
            settings.SetEnabled(FrameSettingsField.ShadowMaps, false);
            settings.SetEnabled(FrameSettingsField.ScreenSpaceShadows, false);
            settings.SetEnabled(FrameSettingsField.Bloom, false);
            settings.SetEnabled(FrameSettingsField.SubsurfaceScattering, false);
        }
    }
}
