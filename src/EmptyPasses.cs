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
    /// HDRP creates, clears, fills and reads screen-sized buffers even when no decal, shadow mask or distortion is visible.
    /// Skips those passes only in frames that have nothing to draw. The picture is the same.
    /// </summary>
    public static class EmptyPasses
    {
        public static bool Enabled = true;

        private static readonly List<RendererList> queries = new List<RendererList>(3);
        private static readonly ShaderTagId[] decalPasses = { HDShaderPassNames.s_DBufferMeshName, HDShaderPassNames.s_DBufferVFXDecalName, HDShaderPassNames.s_DecalMeshForwardEmissiveName };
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

        private static void BeforeLights(HDRenderPipeline __instance, HDCamera hdCamera, CullingResults cullResults, out bool __state)
        {
            __state = false;
            if (!Enabled || failed || hdCamera.camera.cameraType != CameraType.Game || StackedCameras.Contains(hdCamera)) return;
            try
            {
                __state = true;
                SkipEmptyLists(__instance, hdCamera, cullResults);
            }
            catch (Exception e)
            {
                // This runs in the middle of rendering, so after a single failure stop and leave it to HDRP.
                failed = true;
                Plugin.Log.LogError($"SkipEmptyPasses is disabled: {e}");
            }
        }

        /// <summary>Whether a light uses a shadow mask is only known after all lights have been processed.</summary>
        private static void AfterLights(HDCamera hdCamera, bool __result, bool __state)
        {
            if (!__state || failed || __result || !hdCamera.frameSettings.IsEnabled(FrameSettingsField.Shadowmask)) return;
            FrameSettings settings = hdCamera.frameSettings;
            settings.SetEnabled(FrameSettingsField.Shadowmask, false);
            hdCamera.frameSettings = settings;
        }

        private static void SkipEmptyLists(HDRenderPipeline pipeline, HDCamera camera, CullingResults culling)
        {
            FrameSettings settings = camera.frameSettings;
            // Without a full depth prepass, turning decals off shrinks what is drawn in advance and changes the order of overlapping faces.
            bool fullPrepass = settings.litShaderMode == LitShaderMode.Forward || settings.IsEnabled(FrameSettingsField.DepthPrepassWithDeferredRendering);
            // If a decal projector is visible there is no need to build the lists. Depth of field blurs near objects differently without the decal pass.
            bool checkDecals = fullPrepass && settings.IsEnabled(FrameSettingsField.Decals) && DecalSystem.instance.m_DecalSetsRenderList.Count == 0 && !DepthMips.HasDepthOfField(camera);
            bool checkLowRes = settings.IsEnabled(FrameSettingsField.LowResTransparent) && settings.IsEnabled(FrameSettingsField.TransparentObjects);
            bool checkDistortion = settings.IsEnabled(FrameSettingsField.Distortion);
            if (!checkDecals && !checkLowRes && !checkDistortion) return;

            RendererList decals = default;
            RendererList lowRes = default;
            RendererList distortion = default;
            queries.Clear();
            if (checkDecals)
            {
                decals = renderContext.CreateRendererList(new RendererListDesc(decalPasses, culling, camera.camera) { renderQueueRange = RenderQueueRange.all });
                queries.Add(decals);
            }
            if (checkLowRes)
            {
                lowRes = renderContext.CreateRendererList(new RendererListDesc(pipeline.m_AllTransparentPassNames, culling, camera.camera) { renderQueueRange = HDRenderQueue.k_RenderQueue_LowTransparent });
                queries.Add(lowRes);
            }
            if (checkDistortion)
            {
                distortion = renderContext.CreateRendererList(new RendererListDesc(HDShaderPassNames.s_DistortionVectorsName, culling, camera.camera) { renderQueueRange = RenderQueueRange.all });
                queries.Add(distortion);
            }
            renderContext.PrepareRendererListsAsync(queries);

            if (checkDecals && renderContext.QueryRendererListStatus(decals) == RendererListStatus.kRendererListEmpty)
            {
                settings.SetEnabled(FrameSettingsField.Decals, false);
                settings.SetEnabled(FrameSettingsField.DecalLayers, false);
            }
            if (checkLowRes && renderContext.QueryRendererListStatus(lowRes) == RendererListStatus.kRendererListEmpty) settings.SetEnabled(FrameSettingsField.LowResTransparent, false);
            if (checkDistortion && renderContext.QueryRendererListStatus(distortion) == RendererListStatus.kRendererListEmpty)
            {
                settings.SetEnabled(FrameSettingsField.Distortion, false);
                settings.SetEnabled(FrameSettingsField.RoughDistortion, false);
            }
            camera.frameSettings = settings;
        }
    }
}
