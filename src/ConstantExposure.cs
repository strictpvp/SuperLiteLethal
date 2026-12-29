using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// HDRP measures the brightness of the picture with over a million samples per frame and clamps the result between two limits.
    /// The game's lower limit is above the upper one, so the clamp always returns the upper limit. Writes that value directly.
    /// </summary>
    public static class ConstantExposure
    {
        public static bool Enabled = true;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "DoDynamicExposure"), prefix: new HarmonyMethod(typeof(ConstantExposure), nameof(BeforeExposure)));
        }

        private static bool BeforeExposure(HDRenderPipeline.DynamicExposureData data, CommandBuffer cmd)
        {
            // x is the compensation, y the lower limit and z the upper limit.
            Vector4 limits = data.exposureParams;
            if (!Enabled || data.exposureMode != ExposureMode.Automatic || !(limits.y >= limits.z)) return true;
            ComputeShader shader = data.exposureCS;
            int kernel = shader.FindKernel("KFixedExposure");
            cmd.SetComputeVectorParam(shader, HDShaderIDs._ExposureParams, new Vector4(0f, limits.z, 0f, 0f));
            cmd.SetComputeVectorParam(shader, HDShaderIDs._ExposureParams2, data.exposureParams2);
            cmd.SetComputeTextureParam(shader, kernel, HDShaderIDs._OutputTexture, data.nextExposure);
            cmd.DispatchCompute(shader, kernel, 1, 1, 1);
            return false;
        }
    }
}
