using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Experimental.Rendering.RenderGraphModule;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// In stormy weather the game also computes the clouds while the player is in the dungeon, where no sky is visible.
    /// The clouds keep moving, and their history keeps what the last drawn dungeon frames left, so they look the same outside again.
    /// </summary>
    public static class DungeonClouds
    {
        /// <summary>Dungeons are far below the moon.</summary>
        private const float DungeonHeight = -80f;

        /// <summary>Both history textures must hold a frame from the dungeon before drawing stops.</summary>
        private const int FramesBefore = 4;

        private delegate void Update(HDRenderPipeline pipeline, HDCamera camera, in VolumetricClouds settings);

        public static bool Enabled = true;

        private static Update update;
        private static Action<HDRenderPipeline, HDCamera, bool> propagate;
        private static HDCamera owner;
        private static int drawn;

        public static void Patch(Harmony harmony)
        {
            update = AccessTools.MethodDelegate<Update>(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "UpdateVolumetricClouds"));
            propagate = AccessTools.MethodDelegate<Action<HDRenderPipeline, HDCamera, bool>>(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "PropagateVolumetricCloudsHistoryValidity"));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "RenderVolumetricClouds"), prefix: new HarmonyMethod(typeof(DungeonClouds), nameof(BeforeClouds)));
        }

        private static bool BeforeClouds(HDRenderPipeline __instance, RenderGraph renderGraph, HDCamera hdCamera, ref TextureHandle __result)
        {
            StartOfRound round = StartOfRound.Instance;
            if (round == null || hdCamera.camera != round.activeCamera) return true;
            if (!Enabled || !IsInDungeon(hdCamera.camera))
            {
                drawn = 0;
                return true;
            }
            VolumetricClouds settings = hdCamera.volumeStack.GetComponent<VolumetricClouds>();
            if (!hdCamera.frameSettings.IsEnabled(FrameSettingsField.VolumetricClouds) || !settings.enable.value || settings.localClouds.value) return true;
            if (owner != hdCamera)
            {
                owner = hdCamera;
                drawn = 0;
            }
            if (drawn < FramesBefore)
            {
                drawn++;
                return true;
            }
            update(__instance, hdCamera, in settings);
            propagate(__instance, hdCamera, false);
            __result = renderGraph.defaultResources.whiteTextureXR;
            return false;
        }

        private static bool IsInDungeon(Camera camera)
        {
            TimeOfDay time = TimeOfDay.Instance;
            return camera.transform.position.y < DungeonHeight && time != null && time.sunDirect != null && !time.sunDirect.enabled;
        }
    }
}
