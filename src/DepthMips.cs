using HarmonyLib;
using UnityEngine.Experimental.Rendering.RenderGraphModule;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// HDRP shrinks the depth buffer down to a chain of smaller copies every frame. Only volumetric fog, screen space
    /// reflections and similar effects read the smaller copies. Without them only the full size copy is made.
    /// </summary>
    public static class DepthMips
    {
        public static bool Enabled = true;

        private static readonly FrameSettingsField[] Readers =
        {
            FrameSettingsField.SSR, FrameSettingsField.SSAO, FrameSettingsField.SSGI, FrameSettingsField.ContactShadows, FrameSettingsField.VolumetricClouds, FrameSettingsField.Water, FrameSettingsField.RayTracing
        };

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "GenerateDepthPyramid"), prefix: new HarmonyMethod(typeof(DepthMips), nameof(BeforePyramid)));
        }

        private static bool BeforePyramid(HDRenderPipeline __instance, RenderGraph renderGraph, HDCamera hdCamera, ref HDRenderPipeline.PrepassOutput output)
        {
            if (!Enabled || !hdCamera.frameSettings.IsEnabled(FrameSettingsField.OpaqueObjects) || IsRead(hdCamera)) return true;
            __instance.CopyDepthBufferIfNeeded(renderGraph, hdCamera, ref output);
            return false;
        }

        private static bool IsRead(HDCamera camera)
        {
            if (Fog.IsVolumetricFogEnabled(camera) || camera.msaaEnabled || camera.antialiasing == HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing) return true;
            foreach (FrameSettingsField reader in Readers)
            {
                if (camera.frameSettings.IsEnabled(reader)) return true;
            }
            return HasDepthOfField(camera);
        }

        public static bool HasDepthOfField(HDCamera camera)
        {
            if (!camera.frameSettings.IsEnabled(FrameSettingsField.Postprocess) || !camera.frameSettings.IsEnabled(FrameSettingsField.DepthOfField)) return false;
            DepthOfField depthOfField = camera.volumeStack.GetComponent<DepthOfField>();
            return depthOfField != null && depthOfField.IsActive();
        }
    }
}
