using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Rendering.RendererUtils;

namespace SuperLiteLethal
{
    /// <summary>
    /// HDRP sends the HUD camera through its whole 3D pipeline at the monitor's resolution: light lists, high precision buffers, a color step and a final copy.
    /// While the HUD only consists of text and images, this draws it straight onto the screen instead, after all other cameras.
    /// As soon as it shows a 3D object, a lit material or a color effect, HDRP takes over again in the same frame.
    /// </summary>
    public static class DirectHud
    {
        private static readonly ShaderTagId[] hdrpPasses =
        {
            new ShaderTagId("GBuffer"), new ShaderTagId("Forward"), new ShaderTagId("ForwardOnly"), new ShaderTagId("TransparentBackface"),
            new ShaderTagId("DepthOnly"), new ShaderTagId("DepthForwardOnly"), new ShaderTagId("MotionVectors"), new ShaderTagId("DistortionVectors")
        };

        private static readonly ShaderTagId[] simplePasses = { new ShaderTagId("SRPDefaultUnlit") };

        /// <summary>HDRP draws these queues before or after the HUD's own, in passes that do not exist here.</summary>
        private static readonly RenderQueueRange opaqueRange = new RenderQueueRange(0, 2510);
        private static readonly RenderQueueRange lateRange = new RenderQueueRange(3501, 3800);

        private static readonly List<RendererList> queries = new List<RendererList>(4);

        /// <summary>Cameras that HDRP has set up completely, with the settings that it used.</summary>
        private static readonly Dictionary<Camera, FrameSettings> known = new Dictionary<Camera, FrameSettings>();

        public static bool Enabled = true;

        private static readonly Action<ScriptableRenderContext, Camera> beginCamera = AccessTools.MethodDelegate<Action<ScriptableRenderContext, Camera>>(AccessTools.DeclaredMethod(typeof(RenderPipeline), "BeginCameraRendering"));
        private static readonly Action<ScriptableRenderContext, Camera> endCamera = AccessTools.MethodDelegate<Action<ScriptableRenderContext, Camera>>(AccessTools.DeclaredMethod(typeof(RenderPipeline), "EndCameraRendering"));

        private static Camera[] cameras = new Camera[8];
        private static Camera pending;
        private static HDAdditionalCameraData pendingData;
        private static CullingResults pendingCulling;
        private static ScriptableRenderContext pendingContext;
        private static bool failed;
        private static bool reported;

        /// <summary>Why the last frame was left to HDRP, or null when it was drawn directly.</summary>
        public static string Reason { get; private set; }

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "PrepareAndCullCamera"), prefix: new HarmonyMethod(typeof(DirectHud), nameof(BeforePrepare)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "PropagateScreenSpaceShadowData"), prefix: new HarmonyMethod(typeof(DirectHud), nameof(AfterCameras)));
        }

        private static bool BeforePrepare(HDRenderPipeline __instance, Camera camera, ScriptableRenderContext renderContext, ref bool __result)
        {
            if (!Enabled || failed || camera.cameraType != CameraType.Game || camera.targetTexture != null) return true;
            try
            {
                Reason = Check(__instance, camera, renderContext);
                if (Reason != null) return true;
            }
            catch (Exception e)
            {
                Fail(e);
                return true;
            }
            pending = camera;
            pendingContext = renderContext;
            __result = false;
            return false;
        }

        // The game view that the HUD shows is drawn by another camera in the same frame, so the HUD has to wait for it.
        private static void AfterCameras()
        {
            if (pending == null) return;
            Camera camera = pending;
            pending = null;
            try
            {
                Draw(camera, pendingContext);
            }
            catch (Exception e)
            {
                Fail(e);
            }
        }

        private static void Fail(Exception e)
        {
            failed = true;
            Plugin.Log.LogError($"DrawHudDirectly is disabled: {e}");
        }

        private static string Check(HDRenderPipeline pipeline, Camera camera, ScriptableRenderContext context)
        {
            if (!camera.TryGetComponent(out HDAdditionalCameraData data)) return "no camera data";
            HDCamera hdCamera = HDCamera.GetOrCreate(camera);
            FrameSettings wanted = data.renderingPathCustomFrameSettings;
            if (!known.TryGetValue(camera, out FrameSettings used) || used != wanted)
            {
                // Cameras of earlier scenes are gone by now.
                if (known.Count > 8) known.Clear();
                known[camera] = wanted;
                return "first frame";
            }
            if (data.hasCustomRender || data.fullscreenPassthrough || data.clearColorMode != HDAdditionalCameraData.ClearColorMode.Color || !data.clearDepth) return "background";
            if (data.antialiasing != HDAdditionalCameraData.AntialiasingMode.None || data.allowDynamicResolution || data.dithering || data.stopNaNs) return "camera options";
            if (camera.rect != new Rect(0f, 0f, 1f, 1f) || camera.stereoEnabled || HDRenderPipeline.HDROutputActiveForCameraType(hdCamera)) return "output";
            if (pipeline.m_CurrentDebugDisplaySettings.IsDebugDisplayEnabled()) return "debug view";
            if (!IsOnlyScreenCamera(camera)) return "several cameras";
            if (hdCamera.volumeAnchor == null) return "volume anchor";

            // Volumes only matter for the color effects here.
            if (hdCamera.frameSettings.IsEnabled(FrameSettingsField.Postprocess)) VolumeManager.instance.Update(hdCamera.volumeStack, hdCamera.volumeAnchor, hdCamera.volumeLayerMask);
            if (HasEffects(hdCamera.volumeStack, hdCamera.frameSettings)) return "effects";
            if (hdCamera.frameSettings.IsEnabled(FrameSettingsField.CustomPass))
            {
                CustomPassVolume.Update(hdCamera);
                if (CustomPassVolume.m_OverlappingPassVolumes.Count > 0) return "custom pass";
            }

            if (!camera.TryGetCullingParameters(out ScriptableCullingParameters culling)) return "culling";
            // None of the HUD's materials receive light or reflections.
            culling.cullingOptions = CullingOptions.None;
            pendingCulling = context.Cull(ref culling);
            RendererList hdrp = context.CreateRendererList(new RendererListDesc(hdrpPasses, pendingCulling, camera) { renderQueueRange = RenderQueueRange.all });
            RendererList opaque = context.CreateRendererList(new RendererListDesc(simplePasses, pendingCulling, camera) { renderQueueRange = opaqueRange });
            RendererList late = context.CreateRendererList(new RendererListDesc(simplePasses, pendingCulling, camera) { renderQueueRange = lateRange });
            queries.Clear();
            queries.Add(hdrp);
            queries.Add(opaque);
            queries.Add(late);
            context.PrepareRendererListsAsync(queries);
            foreach (RendererList list in queries)
            {
                if (context.QueryRendererListStatus(list) != RendererListStatus.kRendererListEmpty) return "3D objects";
            }
            pendingData = data;
            return null;
        }

        /// <summary>A second camera on the screen may be drawn above or below the HUD.</summary>
        private static bool IsOnlyScreenCamera(Camera camera)
        {
            if (Camera.allCamerasCount > cameras.Length) cameras = new Camera[Camera.allCamerasCount * 2];
            int count = Camera.GetAllCameras(cameras);
            for (int i = 0; i < count; i++)
            {
                if (cameras[i] != camera && cameras[i].targetTexture == null) return false;
            }
            return true;
        }

        private static bool HasEffects(VolumeStack stack, FrameSettings settings)
        {
            if (!settings.IsEnabled(FrameSettingsField.Postprocess)) return false;
            if (settings.IsEnabled(FrameSettingsField.CustomPostProcess) && HasCustomEffects()) return true;
            if ((settings.IsEnabled(FrameSettingsField.ColorGrading) || settings.IsEnabled(FrameSettingsField.Tonemapping)) && NeutralColors.HasGrading(stack)) return true;
            return Active<Bloom>(stack, settings, FrameSettingsField.Bloom) || Active<Vignette>(stack, settings, FrameSettingsField.Vignette)
                || Active<ChromaticAberration>(stack, settings, FrameSettingsField.ChromaticAberration) || Active<LensDistortion>(stack, settings, FrameSettingsField.LensDistortion)
                || Active<FilmGrain>(stack, settings, FrameSettingsField.FilmGrain) || Active<PaniniProjection>(stack, settings, FrameSettingsField.PaniniProjection)
                || Active<DepthOfField>(stack, settings, FrameSettingsField.DepthOfField);
        }

        internal static bool HasCustomEffects()
        {
            HDRenderPipelineGlobalSettings global = HDRenderPipelineGlobalSettings.instance;
            return global.beforeTAACustomPostProcesses.Count + global.beforePostProcessCustomPostProcesses.Count + global.afterPostProcessBlursCustomPostProcesses.Count + global.afterPostProcessCustomPostProcesses.Count > 0;
        }

        private static bool Active<T>(VolumeStack stack, FrameSettings settings, FrameSettingsField field) where T : VolumeComponent, IPostProcessComponent
        {
            return settings.IsEnabled(field) && stack.GetComponent<T>().IsActive();
        }

        private static void Draw(Camera camera, ScriptableRenderContext context)
        {
            beginCamera(context, camera);
            context.SetupCameraProperties(camera);
            CommandBuffer commands = CommandBufferPool.Get("Direct HUD");
            commands.SetRenderTarget(BuiltinRenderTextureType.CameraTarget, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.Store, RenderBufferLoadAction.DontCare, RenderBufferStoreAction.DontCare);
            commands.ClearRenderTarget(true, true, pendingData.backgroundColorHDR);
            var list = new RendererListDesc(simplePasses, pendingCulling, camera)
            {
                renderQueueRange = HDRenderQueue.k_RenderQueue_AllTransparentWithLowRes,
                sortingCriteria = SortingCriteria.CommonTransparent | SortingCriteria.RendererPriority
            };
            commands.DrawRendererList(context.CreateRendererList(list));
            context.ExecuteCommandBuffer(commands);
            CommandBufferPool.Release(commands);
            // Unity leaves canvases that lie over the whole screen, such as the FPS display, to HDRP, which draws them after the HUD.
            if (SupportedRenderingFeatures.active.rendersUIOverlay) context.DrawUIOverlay(camera);
            context.Submit();
            endCamera(context, camera);
            if (reported) return;
            reported = true;
            Plugin.Log.LogInfo($"{camera.name} is drawn straight onto the screen");
        }
    }
}
