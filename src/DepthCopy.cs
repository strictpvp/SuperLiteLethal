using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Experimental.Rendering.RenderGraphModule;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// A camera that draws into a texture also copies its depth buffer into that texture at the end of the frame.
    /// The game only shows the color of those textures, so the depth is not copied.
    /// </summary>
    public static class DepthCopy
    {
        private class PassData
        {
            public TextureHandle Target;
            public CubemapFace Face;
            public Rect Viewport;
        }

        public static bool Enabled = true;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "SetFinalTarget"), prefix: new HarmonyMethod(typeof(DepthCopy), nameof(BeforeFinalTarget)));
        }

        private static bool BeforeFinalTarget(RenderGraph renderGraph, HDCamera hdCamera, TextureHandle finalTarget, CubemapFace finalTargetFace)
        {
            Camera camera = hdCamera.camera;
            RenderTexture texture = camera.targetTexture;
            if (!Enabled || camera.cameraType != CameraType.Game || texture == null || texture.depth == 0) return true;
            // Without a color format the depth is the whole point of the texture.
            if (texture.graphicsFormat == GraphicsFormat.None) return true;
            using (RenderGraphBuilder builder = renderGraph.AddRenderPass<PassData>("Set Final Target", out PassData data))
            {
                data.Target = builder.WriteTexture(finalTarget);
                data.Face = finalTargetFace;
                data.Viewport = hdCamera.finalViewport;
                builder.SetRenderFunc((PassData pass, RenderGraphContext context) =>
                {
                    context.cmd.SetRenderTarget(pass.Target, 0, pass.Face);
                    context.cmd.SetViewport(pass.Viewport);
                });
            }
            return false;
        }
    }
}
