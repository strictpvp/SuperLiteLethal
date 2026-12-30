using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// After the opaque objects HDRP writes a 0 into the stencil of every pixel. Only distortion and two kinds of antialiasing read
    /// the stencil after that, so the pass is left out while the camera has none of them.
    /// </summary>
    public static class StencilClear
    {
        public static bool Enabled = true;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "ClearStencilBuffer"), prefix: new HarmonyMethod(typeof(StencilClear), nameof(BeforeClear)));
        }

        private static bool BeforeClear(HDCamera hdCamera)
        {
            return !Enabled || hdCamera.camera.cameraType != CameraType.Game || IsRead(hdCamera);
        }

        private static bool IsRead(HDCamera camera)
        {
            FrameSettings settings = camera.frameSettings;
            // SkipEmptyPasses turns distortion off in frames without any distorting object.
            if (settings.IsEnabled(FrameSettingsField.Distortion) || settings.IsEnabled(FrameSettingsField.Water) || settings.IsEnabled(FrameSettingsField.RayTracing)) return true;
            if (camera.IsSSREnabled(true) || camera.IsDLSSEnabled() || camera.IsTAAUEnabled()) return true;
            if (camera.antialiasing != HDAdditionalCameraData.AntialiasingMode.None && camera.antialiasing != HDAdditionalCameraData.AntialiasingMode.FastApproximateAntialiasing) return true;
            // Effects of other mods may use it for anything.
            return ColorMips.HasOtherFilter(camera) || (settings.IsEnabled(FrameSettingsField.CustomPostProcess) && DirectHud.HasCustomEffects());
        }
    }
}
