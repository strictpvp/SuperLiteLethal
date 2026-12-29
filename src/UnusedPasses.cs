using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace SuperLiteLethal
{
    /// <summary>
    /// HDRP가 매 프레임 화면 전체에 그리지만 결과를 쓰는 곳이 없는 단계를 끈다.
    /// 모션 벡터는 모션 블러나 TAA 등이, 분리된 확산광 버퍼는 피부 산란 재질이 있을 때만 필요하다. 필요해지면 다시 켠다.
    /// </summary>
    public sealed class UnusedPasses : MonoBehaviour
    {
        private const float RecheckSeconds = 1f;

        /// <summary>장면이 켜진 뒤 재질이 모두 올라올 때까지 기다리는 시간.</summary>
        private const float ScanDelaySeconds = 3f;

        /// <summary>HDRP StencilUsage.SubsurfaceScattering. 이 비트가 있는 재질만 피부 산란 단계의 영향을 받는다.</summary>
        private const int ScatteringStencil = 4;

        private const string ScatteringKeyword = "_MATERIAL_FEATURE_SUBSURFACE_SCATTERING";

        private static readonly int StencilRef = Shader.PropertyToID("_StencilRef");
        private static readonly int StencilRefGBuffer = Shader.PropertyToID("_StencilRefGBuffer");

        private struct Original
        {
            public bool Overridden;
            public bool Enabled;
        }

        private readonly Dictionary<HDAdditionalCameraData, Original> motionVectors = new Dictionary<HDAdditionalCameraData, Original>();
        private readonly Dictionary<HDAdditionalCameraData, Original> scattering = new Dictionary<HDAdditionalCameraData, Original>();

        private bool scatteringNeeded = true;
        private float scanTimer = ScanDelaySeconds;
        private float recheckTimer;

        private void OnEnable()
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            // 새 재질을 확인할 때까지는 원래대로 둔다.
            scatteringNeeded = true;
            scanTimer = ScanDelaySeconds;
            recheckTimer = 0f;
        }

        private void LateUpdate()
        {
            float delta = Time.unscaledDeltaTime;
            if (scanTimer > 0f)
            {
                scanTimer -= delta;
                if (scanTimer <= 0f)
                {
                    scatteringNeeded = FindScatteringMaterial();
                    recheckTimer = 0f;
                }
            }
            recheckTimer -= delta;
            if (recheckTimer > 0f) return;
            recheckTimer = RecheckSeconds;

            StartOfRound round = StartOfRound.Instance;
            if (round == null)
            {
                motionVectors.Clear();
                scattering.Clear();
                return;
            }
            Apply(round.activeCamera);
            if (round.mapScreen != null) Apply(round.mapScreen.headMountedCam);
        }

        private void Apply(Camera camera)
        {
            if (camera == null || !camera.TryGetComponent(out HDAdditionalCameraData data)) return;
            Set(camera, data, FrameSettingsField.MotionVectors, NeedsMotionVectors(camera, data), motionVectors);
            Set(camera, data, FrameSettingsField.SubsurfaceScattering, scatteringNeeded, scattering);
        }

        private static void Set(Camera camera, HDAdditionalCameraData data, FrameSettingsField field, bool needed, Dictionary<HDAdditionalCameraData, Original> originals)
        {
            uint bit = (uint)field;
            ref FrameSettings settings = ref data.renderingPathCustomFrameSettings;
            ref FrameSettingsOverrideMask mask = ref data.renderingPathCustomFrameSettingsOverrideMask;
            if (needed)
            {
                if (!originals.TryGetValue(data, out Original original)) return;
                originals.Remove(data);
                mask.mask[bit] = original.Overridden;
                settings.SetEnabled(field, original.Enabled);
                Plugin.Log.LogInfo($"{field} is needed again on {camera.name}");
                return;
            }
            if (!data.customRenderingSettings)
            {
                // 꺼져 있던 개별 설정이 함께 살아나지 않게 비우고 켠다.
                mask = default;
                data.customRenderingSettings = true;
            }
            if (mask.mask[bit] && !settings.IsEnabled(field)) return;
            if (!originals.ContainsKey(data))
            {
                originals.Add(data, new Original { Overridden = mask.mask[bit], Enabled = settings.IsEnabled(field) });
                Plugin.Log.LogInfo($"{field} is unused on {camera.name}, turned off");
            }
            mask.mask[bit] = true;
            settings.SetEnabled(field, false);
        }

        private static bool NeedsMotionVectors(Camera camera, HDAdditionalCameraData data)
        {
            if (data.antialiasing == HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing) return true;
            HDCamera hdCamera = HDCamera.GetOrCreate(camera);
            VolumeStack volumes = hdCamera.volumeStack;
            if (volumes == null) return true;
            FrameSettings settings = hdCamera.frameSettings;

            if (settings.IsEnabled(FrameSettingsField.Postprocess) && settings.IsEnabled(FrameSettingsField.MotionBlur) && volumes.GetComponent<MotionBlur>().IsActive()) return true;
            var occlusion = volumes.GetComponent<ScreenSpaceAmbientOcclusion>();
            if (settings.IsEnabled(FrameSettingsField.SSAO) && occlusion.intensity.value > 0f && occlusion.temporalAccumulation.value) return true;
            var reflection = volumes.GetComponent<ScreenSpaceReflection>();
            if (settings.IsEnabled(FrameSettingsField.SSR) && reflection.enabled.value) return true;
            if (settings.IsEnabled(FrameSettingsField.TransparentSSR) && reflection.enabledTransparent.value) return true;
            if (settings.IsEnabled(FrameSettingsField.SSGI) && volumes.GetComponent<GlobalIllumination>().enable.value) return true;
            return settings.IsEnabled(FrameSettingsField.VolumetricClouds) && volumes.GetComponent<VolumetricClouds>().enable.value;
        }

        private static bool FindScatteringMaterial()
        {
            foreach (Material material in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (!UsesScattering(material)) continue;
                Plugin.Log.LogInfo($"SubsurfaceScattering is used by {material.name}");
                return true;
            }
            return false;
        }

        private static bool UsesScattering(Material material)
        {
            // HDRP가 화면 처리에 쓰는 재질은 같은 이름의 스텐실 값을 다른 뜻으로 쓴다.
            if (material.shader == null || material.shader.name.StartsWith("Hidden/", StringComparison.Ordinal)) return false;
            return HasScatteringStencil(material, StencilRef) || HasScatteringStencil(material, StencilRefGBuffer) || material.IsKeywordEnabled(ScatteringKeyword);
        }

        private static bool HasScatteringStencil(Material material, int property)
        {
            return material.HasFloat(property) && ((int)material.GetFloat(property) & ScatteringStencil) != 0;
        }
    }
}
