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
    /// HDRP는 보이는 데칼이나 섀도마스크가 하나도 없어도 화면 크기의 버퍼를 만들어 지우고, 채우고, 다시 읽는다.
    /// 그릴 것이 없는 프레임에만 그 단계를 뺀다. 결과 화면은 같다.
    /// </summary>
    public static class EmptyPasses
    {
        public static bool Enabled = true;

        private static readonly List<RendererList> queries = new List<RendererList>(2);
        private static ScriptableRenderContext renderContext;
        private static bool failed;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "ExecuteRenderRequest"), prefix: new HarmonyMethod(typeof(EmptyPasses), nameof(RememberContext)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "PrepareLightsForGPU"), prefix: new HarmonyMethod(typeof(EmptyPasses), nameof(BeforeLights)), postfix: new HarmonyMethod(typeof(EmptyPasses), nameof(AfterLights)));
        }

        private static void RememberContext(ScriptableRenderContext renderContext)
        {
            EmptyPasses.renderContext = renderContext;
        }

        private static void BeforeLights(HDRenderPipeline __instance, HDCamera hdCamera, CullingResults cullResults)
        {
            if (!Enabled || failed || hdCamera.camera.cameraType != CameraType.Game) return;
            try
            {
                SkipDecalsAndLowRes(__instance, hdCamera, cullResults);
            }
            catch (Exception e)
            {
                // 렌더링 도중이므로 한 번이라도 실패하면 그만두고 HDRP에 맡긴다.
                failed = true;
                Plugin.Log.LogError($"SkipEmptyPasses is disabled: {e}");
            }
        }

        /// <summary>섀도마스크를 쓰는 조명이 있는지는 조명을 모두 훑은 뒤에야 알 수 있다.</summary>
        private static void AfterLights(HDCamera hdCamera, bool __result)
        {
            if (!Enabled || failed || __result || hdCamera.camera.cameraType != CameraType.Game) return;
            FrameSettings settings = hdCamera.frameSettings;
            settings.SetEnabled(FrameSettingsField.Shadowmask, false);
            hdCamera.frameSettings = settings;
        }

        private static void SkipDecalsAndLowRes(HDRenderPipeline pipeline, HDCamera camera, CullingResults culling)
        {
            FrameSettings settings = camera.frameSettings;
            // 깊이를 전부 미리 그리지 않는 설정에서 데칼을 끄면 미리 그리는 범위가 줄어 겹친 면의 순서가 바뀐다.
            bool fullPrepass = settings.litShaderMode == LitShaderMode.Forward || settings.IsEnabled(FrameSettingsField.DepthPrepassWithDeferredRendering);
            // 데칼 투영기가 보이면 목록을 만들어 볼 필요도 없다.
            bool checkDecals = fullPrepass && settings.IsEnabled(FrameSettingsField.Decals) && DecalSystem.instance.m_DecalSetsRenderList.Count == 0;
            bool checkLowRes = settings.IsEnabled(FrameSettingsField.LowResTransparent) && settings.IsEnabled(FrameSettingsField.TransparentObjects);
            if (!checkDecals && !checkLowRes) return;

            RendererList decals = default;
            RendererList lowRes = default;
            queries.Clear();
            if (checkDecals)
            {
                ShaderTagId[] passes = { HDShaderPassNames.s_DBufferMeshName, HDShaderPassNames.s_DBufferVFXDecalName, HDShaderPassNames.s_DecalMeshForwardEmissiveName };
                decals = renderContext.CreateRendererList(new RendererListDesc(passes, culling, camera.camera) { renderQueueRange = RenderQueueRange.all });
                queries.Add(decals);
            }
            if (checkLowRes)
            {
                lowRes = renderContext.CreateRendererList(new RendererListDesc(pipeline.m_AllTransparentPassNames, culling, camera.camera) { renderQueueRange = HDRenderQueue.k_RenderQueue_LowTransparent });
                queries.Add(lowRes);
            }
            renderContext.PrepareRendererListsAsync(queries);

            if (checkDecals && renderContext.QueryRendererListStatus(decals) == RendererListStatus.kRendererListEmpty)
            {
                settings.SetEnabled(FrameSettingsField.Decals, false);
                settings.SetEnabled(FrameSettingsField.DecalLayers, false);
            }
            if (checkLowRes && renderContext.QueryRendererListStatus(lowRes) == RendererListStatus.kRendererListEmpty) settings.SetEnabled(FrameSettingsField.LowResTransparent, false);
            camera.frameSettings = settings;
        }
    }
}
