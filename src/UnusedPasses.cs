using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace SuperLiteLethal
{
    /// <summary>
    /// Turns off passes that HDRP draws over the whole screen every frame although nothing reads the result.
    /// Motion vectors are only needed by effects such as motion blur or TAA, and the split diffuse buffer only by skin materials. They come back as soon as they are needed.
    /// </summary>
    public sealed class UnusedPasses : MonoBehaviour
    {
        private const float RecheckSeconds = 1f;

        /// <summary>How long to wait after a scene is activated for all of its materials to appear.</summary>
        private const float ScanDelaySeconds = 3f;

        /// <summary>HDRP StencilUsage.SubsurfaceScattering. Only materials with this bit are affected by the skin pass.</summary>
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
            // Keep the original behaviour until the new materials have been checked.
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
            // HDRP throws away what it knows about a camera that is off, and asking for it would create all of it again.
            if (camera == null || !camera.isActiveAndEnabled || !camera.TryGetComponent(out HDAdditionalCameraData data)) return;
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
                // Clear the individual overrides first so that they do not come back together with this one.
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
            // Volumetric clouds are given the motion vectors too, but their shader works out the motion itself and never reads them.
            return settings.IsEnabled(FrameSettingsField.SSGI) && volumes.GetComponent<GlobalIllumination>().enable.value;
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
            // Materials that HDRP uses for its own screen passes give the same stencil property another meaning.
            if (!HasScatteringStencil(material, StencilRef) && !HasScatteringStencil(material, StencilRefGBuffer) && !material.IsKeywordEnabled(ScatteringKeyword)) return false;
            Shader shader = material.shader;
            return shader != null && !shader.name.StartsWith("Hidden/", StringComparison.Ordinal);
        }

        private static bool HasScatteringStencil(Material material, int property)
        {
            return material.HasFloat(property) && ((int)material.GetFloat(property) & ScatteringStencil) != 0;
        }
    }
}
