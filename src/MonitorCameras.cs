using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>
    /// The ship's monitors are drawn by extra cameras, a few times per second. One of them is drawn even though its picture is hidden,
    /// and sometimes all of them are drawn in the same frame, which then takes several times as long as its neighbors.
    /// </summary>
    public static class MonitorCameras
    {
        public static bool SkipHidden = true;
        public static bool Spread = true;

        /// <summary>A monitor waits no longer than this many frames for its turn.</summary>
        private const int MaxFrames = 2;

        private class Turn
        {
            public int Frames;
            public float Seconds;
        }

        private static readonly Dictionary<ManualCameraRenderer, Turn> waiting = new Dictionary<ManualCameraRenderer, Turn>();
        private static readonly HashSet<ManualCameraRenderer> paused = new HashSet<ManualCameraRenderer>();
        private static Terminal terminal;
        private static Camera drawn;
        private static int drawnFrame = -1;

        public static void PatchHidden(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ManualCameraRenderer), "LateUpdate"), postfix: new HarmonyMethod(typeof(MonitorCameras), nameof(AfterLateUpdate)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ManualCameraRenderer), "Update"), postfix: new HarmonyMethod(typeof(MonitorCameras), nameof(AfterOverriddenUpdate)));
        }

        public static void PatchSpread(Harmony harmony)
        {
            // Other mods change the frame rate of these cameras after Update, so this has to come last.
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ManualCameraRenderer), "Update"), postfix: new HarmonyMethod(typeof(MonitorCameras), nameof(AfterUpdate)) { priority = Priority.Last });
        }

        /// <summary>
        /// While the radar follows the local player, the game hides the picture of the helmet camera but leaves the camera on.
        /// </summary>
        private static void AfterLateUpdate(ManualCameraRenderer __instance)
        {
            if (!SkipHidden) return;
            Camera camera = __instance.headMountedCam;
            if (camera == null || !camera.enabled || __instance.headMountedCamUI == null || __instance.headMountedCamUI.enabled) return;
            camera.enabled = false;
        }

        /// <summary>
        /// In orbit the radar shows the planet. The game then leaves its camera on even if nobody looks at the screen, unlike on a planet.
        /// </summary>
        private static void AfterOverriddenUpdate(ManualCameraRenderer __instance)
        {
            if (!SkipHidden || !__instance.overrideCameraForOtherUse)
            {
                paused.Remove(__instance);
                return;
            }
            Camera camera = __instance.cam;
            if (camera == null || __instance.mesh == null || __instance != StartOfRound.Instance.mapScreen) return;
            if (IsWatched(__instance))
            {
                if (paused.Remove(__instance)) camera.enabled = true;
            }
            else if (camera.enabled)
            {
                camera.enabled = false;
                paused.Add(__instance);
            }
        }

        /// <summary>The same conditions as on a planet, and the terminal can show the picture as well.</summary>
        private static bool IsWatched(ManualCameraRenderer monitor)
        {
            if (monitor.mesh.isVisible || monitor.mesh2 != null && monitor.mesh2.isVisible) return true;
            PlayerControllerB player = GameNetworkManager.Instance.localPlayerController;
            if (player == null || player.inTerminalMenu) return true;
            if (terminal == null) terminal = Object.FindObjectOfType<Terminal>();
            return terminal != null && terminal.displayingPersistentImage == monitor.cam.targetTexture && terminal.terminalUIScreen.isActiveAndEnabled;
        }

        private static void AfterUpdate(ManualCameraRenderer __instance, ref float ___elapsed, bool ___mapCameraMaxFramerate)
        {
            if (!Spread || !__instance.renderAtLowerFramerate || ___mapCameraMaxFramerate || __instance.fps <= 0f) return;
            Camera camera = __instance.cam;
            if (camera == null || !camera.enabled) return;
            waiting.TryGetValue(__instance, out Turn turn);
            float interval = 1f / __instance.fps;
            bool taken = drawnFrame == Time.frameCount && drawn != camera;
            // With few frames between two pictures there is nothing to spread.
            if (taken && Time.deltaTime * (MaxFrames + 2) < interval && (turn == null || turn.Frames < MaxFrames))
            {
                if (turn == null) waiting[__instance] = turn = new Turn();
                turn.Frames++;
                turn.Seconds += Time.deltaTime;
                camera.enabled = false;
                if (__instance.headMountedCam != null) __instance.headMountedCam.enabled = false;
                // Draws at the next frame.
                ___elapsed = interval;
                return;
            }
            if (!taken)
            {
                drawn = camera;
                drawnFrame = Time.frameCount;
            }
            if (turn == null || turn.Frames == 0) return;
            // The wait counts toward the next picture, so the monitor keeps its frame rate.
            ___elapsed = turn.Seconds;
            turn.Frames = 0;
            turn.Seconds = 0f;
        }
    }
}
