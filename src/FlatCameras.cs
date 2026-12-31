using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Rendering.RendererUtils;

namespace SuperLiteLethal
{
    /// <summary>
    /// The HUD camera only has text and images, yet it goes through every 3D pass at the monitor's resolution.
    /// In frames where a camera sees no opaque object, send it through HDRP's own "no opaque objects" path.
    /// </summary>
    public static class FlatCameras
    {
        /// <summary>Shader passes of transparent materials that can receive light or read the screen behind them. Canvases and text have none of these.</summary>
        private static readonly ShaderTagId[] litTransparentPasses = { new ShaderTagId("Forward"), new ShaderTagId("ForwardOnly"), new ShaderTagId("TransparentBackface") };

        private static readonly ShaderTagId[] opaquePasses =
        {
            new ShaderTagId("GBuffer"), new ShaderTagId("Forward"), new ShaderTagId("ForwardOnly"), new ShaderTagId("SRPDefaultUnlit"),
            new ShaderTagId("DepthOnly"), new ShaderTagId("DepthForwardOnly"), new ShaderTagId("MotionVectors")
        };

        /// <summary>Up to k_RenderQueue_AfterPostProcessOpaque. Everything after that is transparent.</summary>
        private static readonly RenderQueueRange opaqueRange = new RenderQueueRange(0, 2510);
        private static readonly RenderQueueRange transparentRange = new RenderQueueRange(2511, 5000);

        private static readonly FrameSettingsField[] opaqueOnlyFields = { FrameSettingsField.OpaqueObjects, FrameSettingsField.SSAO, FrameSettingsField.ContactShadows, FrameSettingsField.SubsurfaceScattering, FrameSettingsField.Decals };

        private static readonly List<RendererList> queries = new List<RendererList>(2);
        private static readonly HashSet<string> reported = new HashSet<string>();
        // A failed test only postpones an optimization. Never reuse a positive result.
        private sealed class Probe
        {
            public int RetryFrame;
        }

        private static readonly ConditionalWeakTable<Camera, Probe> probes = new ConditionalWeakTable<Camera, Probe>();
        private static bool failed;
        public static bool Enabled = true;

        public struct Changes
        {
            public bool LightsSkipped;
            public int LightCount;
            public bool ListsAreClear;
        }

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "RecordRenderGraph"), prefix: new HarmonyMethod(typeof(FlatCameras), nameof(Before)), finalizer: new HarmonyMethod(typeof(FlatCameras), nameof(After)));
        }

        private static void Before(HDRenderPipeline __instance, HDRenderPipeline.RenderRequest renderRequest, ScriptableRenderContext renderContext, out Changes __state)
        {
            __state = default;
            if (failed || !Enabled) return;
            try
            {
                Simplify(__instance, renderRequest, renderContext, ref __state);
            }
            catch (Exception e)
            {
                // This runs in the middle of rendering, so after a single failure stop and leave it to HDRP.
                failed = true;
                Plugin.Log.LogError($"SimplifyFlatCameras is disabled: {e}");
            }
        }

        private static void After(HDRenderPipeline __instance, Changes __state)
        {
            if (__state.LightsSkipped) RestoreLights(__instance, __state);
        }

        private static void Simplify(HDRenderPipeline pipeline, HDRenderPipeline.RenderRequest request, ScriptableRenderContext context, ref Changes changes)
        {
            HDCamera camera = request.hdCamera;
            FrameSettings settings = camera.frameSettings;
            if (camera.camera.cameraType != CameraType.Game || !settings.IsEnabled(FrameSettingsField.OpaqueObjects) || settings.IsEnabled(FrameSettingsField.RayTracing)) return;
            Probe probe = probes.GetOrCreateValue(camera.camera);
            int frame = Time.frameCount;
            if (frame < probe.RetryFrame || StackedCameras.Contains(camera)) return;
            // Any other background, like the dark green of the ship's monitor, gets lost on this path.
            Color background = camera.backgroundColorHDR;
            if (camera.clearColorMode != HDAdditionalCameraData.ClearColorMode.Color || background.r != 0f || background.g != 0f || background.b != 0f) return;
            // Passes added by other mods may read the depth or the normals.
            if (settings.IsEnabled(FrameSettingsField.CustomPass) && CustomPassVolume.m_OverlappingPassVolumes.Count > 0) return;

            CullingResults culling = request.cullingResults.cullingResults;
            RendererList opaque = context.CreateRendererList(new RendererListDesc(opaquePasses, culling, camera.camera) { renderQueueRange = opaqueRange });
            RendererList lit = context.CreateRendererList(new RendererListDesc(litTransparentPasses, culling, camera.camera) { renderQueueRange = transparentRange });
            queries.Clear();
            queries.Add(opaque);
            queries.Add(lit);
            context.PrepareRendererListsAsync(queries);
            if (context.QueryRendererListStatus(opaque) != RendererListStatus.kRendererListEmpty)
            {
                probe.RetryFrame = frame + 30;
                return;
            }

            foreach (FrameSettingsField field in opaqueOnlyFields) settings.SetEnabled(field, false);
            bool unlit = context.QueryRendererListStatus(lit) == RendererListStatus.kRendererListEmpty;
            if (unlit)
            {
                settings.SetEnabled(FrameSettingsField.Refraction, false);
                changes = new Changes { LightsSkipped = true, LightCount = pipeline.m_TotalLightCount, ListsAreClear = pipeline.m_TileAndClusterData.listsAreClear };
                // No material reads it, so neither create nor clear it.
                pipeline.m_TotalLightCount = 0;
                pipeline.m_TileAndClusterData.listsAreClear = true;
            }
            camera.frameSettings = settings;
            if (reported.Add(camera.camera.name)) Plugin.Log.LogInfo($"{camera.camera.name} draws no 3D objects at {camera.actualWidth}x{camera.actualHeight}, 3D passes skipped{(unlit ? " with lights" : "")}");
        }

        private static void RestoreLights(HDRenderPipeline pipeline, Changes changes)
        {
            pipeline.m_TotalLightCount = changes.LightCount;
            pipeline.m_TileAndClusterData.listsAreClear = changes.ListsAreClear;
        }
    }
}
