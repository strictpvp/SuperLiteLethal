using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering.RenderGraphModule;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Rendering.RendererUtils;

namespace SuperLiteLethal
{
    /// <summary>
    /// HDRP의 프레임 구성(RecordRenderGraph)을 이 게임에 필요한 단계만으로 다시 짠 것.
    /// 다루지 않는 기능을 쓰는 카메라는 원래 HDRP가 그대로 그린다.
    /// </summary>
    public static class LeanFrame
    {
        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "RecordRenderGraph"), prefix: new HarmonyMethod(typeof(LeanFrame), nameof(Record)));
        }

        private static bool Record(HDRenderPipeline __instance, HDRenderPipeline.RenderRequest renderRequest, AOVRequestData aovRequest, List<RTHandle> aovBuffers, List<RTHandle> aovCustomPassBuffers, CommandBuffer commandBuffer)
        {
            if (!CanDraw(__instance, renderRequest, aovRequest)) return true;
            Draw(__instance, renderRequest, aovRequest, aovBuffers, aovCustomPassBuffers, commandBuffer);
            return false;
        }

        private static bool CanDraw(HDRenderPipeline pipeline, HDRenderPipeline.RenderRequest request, AOVRequestData aovRequest)
        {
            HDCamera camera = request.hdCamera;
            FrameSettings settings = camera.frameSettings;
            DebugDisplaySettings debug = pipeline.m_CurrentDebugDisplaySettings;
            if (camera.camera.cameraType != CameraType.Game || aovRequest.isValid || camera.msaaEnabled || camera.viewCount != 1 || request.target.targetDepth != null) return false;
            if (debug.IsDebugDisplayEnabled() || debug.IsDebugMaterialDisplayEnabled() || debug.IsMaterialValidationEnabled() || CoreUtils.IsSceneLightingDisabled(camera.camera)) return false;
            if (settings.IsEnabled(FrameSettingsField.RayTracing) || settings.IsEnabled(FrameSettingsField.Water)) return false;
            if (camera.IsSSREnabled() || camera.IsSSREnabled(true) || camera.IsSSGIEnabled()) return false;
            if (pipeline.m_SubFrameManager.isRecording) return false;
            return HDUtils.PostProcessIsFinalPass(camera, aovRequest);
        }

        private static void Draw(HDRenderPipeline pipeline, HDRenderPipeline.RenderRequest request, AOVRequestData aovRequest, List<RTHandle> aovBuffers, List<RTHandle> aovCustomPassBuffers, CommandBuffer commandBuffer)
        {
            RenderGraph graph = pipeline.m_RenderGraph;
            HDCamera camera = request.hdCamera;
            CullingResults culling = request.cullingResults.cullingResults;
            CullingResults customCulling = request.cullingResults.customPassCullingResults ?? culling;
            TextureHandle black = graph.defaultResources.blackTextureXR;

            pipeline.SetCurrentResolutionGroup(graph, camera, HDRenderPipeline.ResolutionGroup.BeforeDynamicResUpscale);
            pipeline.m_SkyManager.UpdateEnvironment(graph, camera, pipeline.GetMainLight(), pipeline.m_CurrentDebugDisplaySettings);
            camera.depthBufferMipChainInfo.ComputePackedMipChainInfo(RTHandles.rtHandleProperties.currentRenderTargetSize);
            commandBuffer.SetGlobalBuffer(HDShaderIDs._DepthPyramidMipLevelOffsets, camera.depthBufferMipChainInfo.GetOffsetBufferData(pipeline.m_DepthPyramidMipLevelOffsetsBuffer));
            pipeline.m_ShouldOverrideColorBufferFormat = false;
            pipeline.UpdateParentExposure(graph, camera);

            TextureHandle backBuffer = graph.ImportBackbuffer(request.target.id);
            TextureHandle color = pipeline.CreateColorBuffer(graph, camera, false, true);
            pipeline.m_NonMSAAColorBuffer = pipeline.CreateColorBuffer(graph, camera, false);
            TextureHandle colorPyramid = graph.ImportTexture(camera.GetCurrentFrameRT((int)HDCameraFrameHistoryType.ColorBufferMipChain));
            TextureHandle rayCount = RayCountManager.CreateRayCountTexture(graph);
            TextureHandle feedback = TextureHandle.nullHandle;

            var lighting = new HDRenderPipeline.LightingBuffers();
            lighting.diffuseLightingBuffer = pipeline.CreateDiffuseLightingBuffer(graph, camera.msaaSamples);
            lighting.sssBuffer = pipeline.CreateSSSBuffer(graph, camera, camera.msaaSamples);

            HDRenderPipeline.PrepassOutput prepass = pipeline.RenderPrepass(graph, color, lighting.sssBuffer, feedback, culling, customCulling, camera, aovRequest, aovBuffers);
            HDRenderPipeline.BuildGPULightListOutput lights = pipeline.BuildGPULightList(graph, camera, pipeline.m_TileAndClusterData, pipeline.m_TotalLightCount, ref pipeline.m_ShaderVariablesLightListCB, prepass.depthBuffer, prepass.stencilBuffer, prepass.gbuffer);

            TextureHandle history = pipeline.EvaluateHistoryValidationBuffer(graph, camera, prepass.depthBuffer, prepass.resolvedNormalBuffer, prepass.resolvedMotionVectorsBuffer);
            lighting.ambientOcclusionBuffer = pipeline.RenderAmbientOcclusion(graph, camera, prepass.depthBuffer, prepass.depthPyramidTexture, prepass.resolvedNormalBuffer, prepass.resolvedMotionVectorsBuffer, history, camera.depthBufferMipChainInfo, pipeline.m_ShaderVariablesRayTracingCB, rayCount);
            lighting.contactShadowsBuffer = pipeline.RenderContactShadows(graph, camera, prepass.depthPyramidTexture, lights, camera.depthBufferMipChainInfo.mipLevelOffsets[1].y);
            TextureHandle density = pipeline.ClearAndHeightFogVoxelizationPass(graph, camera);

            var shadows = new ShadowResult();
            pipeline.RenderShadows(graph, camera, culling, ref shadows);
            lighting.ssrLightingBuffer = black;
            lighting.ssgiLightingBuffer = black;
            lighting.screenspaceShadowBuffer = pipeline.RenderScreenSpaceShadows(graph, camera, prepass, prepass.depthBuffer, prepass.normalBuffer, prepass.motionVectorsBuffer, history, rayCount);

            TextureHandle maxZ = pipeline.GenerateMaxZPass(graph, camera, prepass.depthPyramidTexture, camera.depthBufferMipChainInfo);
            density = pipeline.FogVolumeVoxelizationPass(graph, camera, density, pipeline.m_VisibleVolumeBoundsBuffer);
            TextureHandle fog = pipeline.VolumetricLightingPass(graph, camera, prepass.depthPyramidTexture, density, maxZ, lights.bigTileLightList, shadows);

            pipeline.RenderDeferredLighting(graph, camera, color, prepass.depthBuffer, prepass.depthPyramidTexture, lighting, prepass.gbuffer, shadows, lights);
            pipeline.ApplyCameraMipBias(camera);
            pipeline.RenderForwardOpaque(graph, camera, color, lighting, lights, prepass, feedback, shadows, culling);
            pipeline.ResetCameraMipBias(camera);
            pipeline.RenderSubsurfaceScattering(graph, camera, color, history, ref lighting, ref prepass);

            pipeline.RenderSky(graph, camera, color, fog, prepass.depthBuffer, prepass.depthPyramidTexture);
            pipeline.RenderCustomPass(graph, camera, color, prepass, customCulling, culling, CustomPassInjectionPoint.AfterOpaqueAndSky, aovRequest, aovCustomPassBuffers);
            pipeline.DoUserAfterOpaqueAndSky(graph, camera, color, prepass.resolvedDepthBuffer, prepass.resolvedNormalBuffer, prepass.resolvedMotionVectorsBuffer);
            pipeline.m_SkyManager.RenderOpaqueAtmosphericScattering(graph, camera, color, prepass.depthPyramidTexture, fog, prepass.depthBuffer);
            TextureHandle sunOcclusion = pipeline.RenderVolumetricClouds(graph, camera, color, prepass.depthPyramidTexture, prepass.motionVectorsBuffer, fog, maxZ);
            pipeline.SendGeometryGraphicsBuffers(graph, prepass.normalBuffer, prepass.depthPyramidTexture, camera);
            pipeline.ClearStencilBuffer(graph, camera, prepass.depthBuffer);

            color = pipeline.RenderTransparency(graph, camera, color, prepass.resolvedNormalBuffer, feedback, colorPyramid, fog, rayCount, pipeline.m_SkyManager.GetSkyReflection(camera), lights, ref prepass, shadows, culling, customCulling, aovRequest, aovCustomPassBuffers);
            TextureHandle ui = pipeline.RenderTransparentUI(graph, camera);
            if (HDRenderPipeline.NeedMotionVectorForTransparent(camera.frameSettings)) prepass.resolvedMotionVectorsBuffer = pipeline.ResolveMotionVector(graph, camera, prepass.motionVectorsBuffer);
            DrawDistortion(pipeline, graph, camera, culling, color, colorPyramid, prepass);

            pipeline.RenderCustomPass(graph, camera, color, prepass, customCulling, culling, CustomPassInjectionPoint.BeforePostProcess, aovRequest, aovCustomPassBuffers);
            TextureHandle afterPost = pipeline.RenderAfterPostProcessObjects(graph, camera, camera.volumeStack.GetComponent<PathTracing>(), culling, prepass);
            TextureHandle output = pipeline.RenderPostProcess(graph, prepass, color, backBuffer, ui, afterPost, sunOcclusion, culling, camera, request.target.face, true);
            pipeline.ResetCameraSizeForAfterPostProcess(graph, camera, commandBuffer);
            pipeline.RenderCustomPass(graph, camera, output, prepass, customCulling, culling, CustomPassInjectionPoint.AfterPostProcess, aovRequest, aovCustomPassBuffers);

            pipeline.SendColorGraphicsBuffer(graph, camera);
            pipeline.SetFinalTarget(graph, camera, prepass.resolvedDepthBuffer, backBuffer, request.target.face);
            pipeline.RenderScreenSpaceOverlayUI(graph, camera, backBuffer);
        }

        private static void DrawDistortion(HDRenderPipeline pipeline, RenderGraph graph, HDCamera camera, CullingResults culling, TextureHandle color, TextureHandle colorPyramid, HDRenderPipeline.PrepassOutput prepass)
        {
            FrameSettings settings = camera.frameSettings;
            if (!settings.IsEnabled(FrameSettingsField.Distortion)) return;
            RendererListHandle renderers = graph.CreateRendererList(HDRenderPipeline.CreateTransparentRendererListDesc(culling, camera.camera, HDShaderPassNames.s_DistortionVectorsName));
            if (settings.IsEnabled(FrameSettingsField.RoughDistortion))
            {
                colorPyramid = graph.CreateTexture(new TextureDesc(Vector2.one, true, true) { colorFormat = pipeline.GetColorBufferFormat(), enableRandomWrite = true, useMipMap = true, autoGenerateMips = false, name = "DistortionColorBufferMipChain" });
                pipeline.GenerateColorPyramid(graph, camera, color, colorPyramid, FullScreenDebugMode.PreRefractionColorPyramid, renderers);
                Vector4 scale = RTHandles.rtHandleProperties.rtHandleScale;
                pipeline.m_ShaderVariablesGlobalCB._ColorPyramidUvScaleAndLimitCurrentFrame = new Vector4(scale.x, scale.y, 0f, 0f);
                pipeline.PushGlobalCameraParams(graph, camera);
            }
            TextureHandle distortion = pipeline.AccumulateDistortion(graph, camera, prepass.resolvedDepthBuffer, renderers);
            pipeline.RenderDistortion(graph, camera, color, prepass.resolvedDepthBuffer, colorPyramid, distortion, renderers);
        }
    }
}
