using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// All cameras share one set of buffers, which grows to the largest camera and never shrinks again.
    /// The menu and the first frames of the HUD fill the whole window, so the buffers stay that large although the game view is smaller.
    /// Shrinks them to the largest camera that is still drawn. HDRP enlarges them by itself when a larger one appears.
    /// </summary>
    public static class BufferSize
    {
        private const int FirstWait = 120;

        private static int width;
        private static int height;
        private static int startFrame;
        private static int waitFrames = FirstWait;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDCamera), "BeginRender"), prefix: new HarmonyMethod(typeof(BufferSize), nameof(BeforeCamera)));
        }

        // HDRP sets the size for this camera right afterwards.
        private static void BeforeCamera(HDCamera __instance)
        {
            int frame = Time.frameCount;
            int maxWidth = RTHandles.maxWidth;
            int maxHeight = RTHandles.maxHeight;
            int cameraWidth = Math.Max(__instance.actualWidth, (int)__instance.finalViewport.width);
            int cameraHeight = Math.Max(__instance.actualHeight, (int)__instance.finalViewport.height);
            width = Math.Max(width, cameraWidth);
            height = Math.Max(height, cameraHeight);
            // Less than a tenth is not worth creating all buffers again.
            if ((long)width * height * 10 > (long)maxWidth * maxHeight * 9)
            {
                width = 0;
                height = 0;
                startFrame = frame;
                return;
            }
            if (frame - startFrame < waitFrames) return;

            RTHandles.ResetReferenceSize(width, height);
            Plugin.Log.LogInfo($"Render buffers shrunk from {maxWidth}x{maxHeight} to {width}x{height}");
            width = 0;
            height = 0;
            startFrame = frame;
            // Wait longer each time in case something keeps enlarging them.
            waitFrames = Math.Min(waitFrames * 4, 100000);
        }
    }
}
