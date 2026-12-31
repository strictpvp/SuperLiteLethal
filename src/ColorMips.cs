using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.Rendering.RendererUtils;
using UnityEngine.SceneManagement;

namespace SuperLiteLethal
{
    /// <summary>
    /// HDRP shrinks and blurs a copy of the picture about eight times per camera for glass that bends light and for reflections.
    /// The game's screen filter only reads the full size copy. Makes only that one while nothing visible may read the others.
    /// </summary>
    public static class ColorMips
    {
        public static bool Enabled = true;

        /// <summary>The game's screen filter. It reads only the full size copy.</summary>
        private const string ScreenFilter = "FullScreen/SpongePosterizeNew";

        /// <summary>A shader pass that only HDRP's debug views draw. Turned off on materials that never read the picture, so it marks all others.</summary>
        private const string Marker = "FullScreenDebug";

        private static readonly ShaderTagId markerPass = new ShaderTagId(Marker);
        private static readonly RenderQueueRange transparentRange = new RenderQueueRange(2511, 5000);
        private static readonly string[] refractionKeywords = { "_REFRACTION_PLANE", "_REFRACTION_SPHERE", "_REFRACTION_THIN" };

        /// <summary>HDRP's own shaders read the picture only for refraction. Shaders made by others may do so at any time.</summary>
        private static readonly HashSet<string> plainShaders = new HashSet<string> { "HDRP/Lit", "HDRP/LitTessellation", "HDRP/LayeredLit", "HDRP/LayeredLitTessellation", "HDRP/Unlit" };

        private static readonly Dictionary<Shader, bool> filters = new Dictionary<Shader, bool>();
        private static readonly HashSet<string> reported = new HashSet<string>();
        private static readonly List<RendererList> queries = new List<RendererList>(1);
        private static MaterialPropertyBlock properties;
        private static RenderTexture fullSizeOnly;
        private static bool readerVisible = true;
        private static bool failed;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "RecordRenderGraph"), prefix: new HarmonyMethod(typeof(ColorMips), nameof(BeforeCamera)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "GenerateColorPyramid"), prefix: new HarmonyMethod(typeof(ColorMips), nameof(BeforeRecording)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(MipGenerator), "RenderColorGaussianPyramid"), prefix: new HarmonyMethod(typeof(ColorMips), nameof(BeforeDrawing)));
            SceneManager.sceneLoaded += (scene, mode) => MarkMaterials();
            MarkMaterials();
        }

        /// <summary>Prefabs that are not in the scene yet are found too, and copies of a material keep its mark.</summary>
        private static void MarkMaterials()
        {
            var plain = new Dictionary<Shader, bool>();
            foreach (Material material in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (material.renderQueue < transparentRange.lowerBound) continue;
                Shader shader = material.shader;
                if (!plain.TryGetValue(shader, out bool supported))
                {
                    supported = plainShaders.Contains(shader.name);
                    plain.Add(shader, supported);
                }
                if (!supported) continue;
                bool refracts = false;
                foreach (string keyword in refractionKeywords)
                {
                    if (!material.IsKeywordEnabled(keyword)) continue;
                    refracts = true;
                    break;
                }
                if (material.GetShaderPassEnabled(Marker) != refracts) material.SetShaderPassEnabled(Marker, refracts);
            }
        }

        private static void BeforeCamera(HDRenderPipeline.RenderRequest renderRequest, ScriptableRenderContext renderContext)
        {
            readerVisible = true;
            if (!Enabled || failed || !renderRequest.hdCamera.frameSettings.IsEnabled(FrameSettingsField.Refraction)) return;
            try
            {
                RendererList readers = renderContext.CreateRendererList(new RendererListDesc(markerPass, renderRequest.cullingResults.cullingResults, renderRequest.hdCamera.camera) { renderQueueRange = transparentRange });
                queries.Clear();
                queries.Add(readers);
                renderContext.PrepareRendererListsAsync(queries);
                readerVisible = renderContext.QueryRendererListStatus(readers) != RendererListStatus.kRendererListEmpty;
            }
            catch (Exception e)
            {
                // This runs in the middle of rendering, so after a single failure stop and leave it to HDRP.
                failed = true;
                Plugin.Log.LogError($"SkipUnusedColorMips is disabled: {e}");
            }
        }

        private static void BeforeRecording(HDCamera hdCamera, FullScreenDebugMode fsDebugMode)
        {
            // The distortion effect makes its own copy with another debug mode and needs all sizes.
            if (fsDebugMode != FullScreenDebugMode.FinalColorPyramid) return;
            fullSizeOnly = Enabled && !readerVisible && !IsRead(hdCamera) ? hdCamera.GetCurrentFrameRT((int)HDCameraFrameHistoryType.ColorBufferMipChain)?.rt : null;
        }

        private static bool IsRead(HDCamera camera)
        {
            if (camera.IsSSREnabled() || camera.IsSSREnabled(true) || camera.IsSSGIEnabled()) return true;
            FrameSettings settings = camera.frameSettings;
            if (settings.IsEnabled(FrameSettingsField.Water) || settings.IsEnabled(FrameSettingsField.RayTracing)) return true;
            return HasOtherFilter(camera);
        }

        /// <summary>Whether a screen effect other than the game's own filter runs on this camera.</summary>
        internal static bool HasOtherFilter(HDCamera camera)
        {
            if (!camera.frameSettings.IsEnabled(FrameSettingsField.CustomPass)) return false;
            foreach (CustomPassVolume volume in CustomPassVolume.m_OverlappingPassVolumes)
            {
                if (volume == null || !volume.WillExecuteInjectionPoint(camera)) continue;
                foreach (CustomPass pass in volume.customPasses)
                {
                    if (pass == null || !pass.WillBeExecuted(camera) || IsScreenFilter(pass)) continue;
                    string name = pass.name ?? string.Empty;
                    if (reported.Add(name)) Plugin.Log.LogInfo($"Blurred copies of the picture are kept for screen effect {name}");
                    return true;
                }
            }
            return false;
        }

        private static bool IsScreenFilter(CustomPass pass)
        {
            if (pass.GetType() != typeof(FullScreenCustomPass)) return false;
            Material material = ((FullScreenCustomPass)pass).fullscreenPassMaterial;
            // Without a material the pass draws nothing.
            if (material == null) return true;
            Shader shader = material.shader;
            if (!filters.TryGetValue(shader, out bool known))
            {
                known = shader.name == ScreenFilter;
                filters.Add(shader, known);
            }
            return known;
        }

        /// <summary>The same first step as HDRP's. The size count stays the same because shaders receive it.</summary>
        private static bool BeforeDrawing(CommandBuffer cmd, Vector2Int size, Texture source, RenderTexture destination, ref int __result)
        {
            if (fullSizeOnly == null || destination != fullSizeOnly || DynamicResolutionHandler.instance.HardwareDynamicResIsEnabled()) return true;
            if (properties == null) properties = new MaterialPropertyBlock();
            properties.SetTexture(HDShaderIDs._BlitTexture, source);
            properties.SetVector(HDShaderIDs._BlitScaleBias, new Vector4((float)size.x / source.width, (float)size.y / source.height, 0f, 0f));
            properties.SetFloat(HDShaderIDs._BlitMipLevel, 0f);
            cmd.SetRenderTarget(destination, 0, CubemapFace.Unknown, -1);
            cmd.SetViewport(new Rect(0f, 0f, size.x, size.y));
            cmd.DrawProcedural(Matrix4x4.identity, HDUtils.GetBlitMaterial(source.dimension), 0, MeshTopology.Triangles, 3, 1, properties);
            __result = 1;
            for (Vector2Int next = size; next.x >= 8 || next.y >= 8; next = new Vector2Int(next.x >> 1, next.y >> 1)) __result++;
            return false;
        }
    }
}
