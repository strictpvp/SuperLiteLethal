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
    /// HUD를 그리는 카메라는 글자와 그림만 있는데도 모니터 해상도로 3D용 단계를 모두 거친다.
    /// 불투명한 물체가 하나도 보이지 않는 프레임에는 HDRP가 원래 가진 "불투명 없음" 경로로 보낸다.
    /// </summary>
    public static class FlatCameras
    {
        /// <summary>조명을 받거나 뒤쪽 화면을 읽을 수 있는 투명 재질의 셰이더 단계. 캔버스와 글자는 여기에 들지 않는다.</summary>
        private static readonly ShaderTagId[] litTransparentPasses = { new ShaderTagId("Forward"), new ShaderTagId("ForwardOnly"), new ShaderTagId("TransparentBackface") };

        private static readonly ShaderTagId[] opaquePasses =
        {
            new ShaderTagId("GBuffer"), new ShaderTagId("Forward"), new ShaderTagId("ForwardOnly"), new ShaderTagId("SRPDefaultUnlit"),
            new ShaderTagId("DepthOnly"), new ShaderTagId("DepthForwardOnly"), new ShaderTagId("MotionVectors")
        };

        /// <summary>k_RenderQueue_AfterPostProcessOpaque까지. 그 뒤는 모두 투명이다.</summary>
        private static readonly RenderQueueRange opaqueRange = new RenderQueueRange(0, 2510);
        private static readonly RenderQueueRange transparentRange = new RenderQueueRange(2511, 5000);

        private static readonly FrameSettingsField[] opaqueOnlyFields = { FrameSettingsField.OpaqueObjects, FrameSettingsField.SSAO, FrameSettingsField.ContactShadows, FrameSettingsField.SubsurfaceScattering, FrameSettingsField.Decals };

        private static readonly List<RendererList> queries = new List<RendererList>(2);
        private static readonly HashSet<string> reported = new HashSet<string>();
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
                // 렌더링 도중이므로 한 번이라도 실패하면 그만두고 HDRP에 맡긴다.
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
            // 다른 모드의 그리기 단계가 깊이나 법선을 읽을 수 있다.
            if (settings.IsEnabled(FrameSettingsField.CustomPass) && CustomPassVolume.m_OverlappingPassVolumes.Count > 0) return;

            CullingResults culling = request.cullingResults.cullingResults;
            RendererList opaque = context.CreateRendererList(new RendererListDesc(opaquePasses, culling, camera.camera) { renderQueueRange = opaqueRange });
            RendererList lit = context.CreateRendererList(new RendererListDesc(litTransparentPasses, culling, camera.camera) { renderQueueRange = transparentRange });
            queries.Clear();
            queries.Add(opaque);
            queries.Add(lit);
            context.PrepareRendererListsAsync(queries);
            if (context.QueryRendererListStatus(opaque) != RendererListStatus.kRendererListEmpty) return;

            foreach (FrameSettingsField field in opaqueOnlyFields) settings.SetEnabled(field, false);
            bool unlit = context.QueryRendererListStatus(lit) == RendererListStatus.kRendererListEmpty;
            if (unlit)
            {
                settings.SetEnabled(FrameSettingsField.Refraction, false);
                changes = new Changes { LightsSkipped = true, LightCount = pipeline.m_TotalLightCount, ListsAreClear = pipeline.m_TileAndClusterData.listsAreClear };
                // 읽는 재질이 없으므로 만들지도, 지우지도 않는다.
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
