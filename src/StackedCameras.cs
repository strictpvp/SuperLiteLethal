using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// A camera that does not clear its background draws on top of whatever the previous camera left in HDRP's shared buffers.
    /// Leaving out passes changes which buffer it gets, so cameras that share a target with one like that must stay untouched.
    /// </summary>
    public static class StackedCameras
    {
        private static Camera[] cameras = new Camera[8];

        public static bool Contains(HDCamera hdCamera)
        {
            RenderTexture target = hdCamera.camera.targetTexture;
            if (Camera.allCamerasCount > cameras.Length) cameras = new Camera[Camera.allCamerasCount * 2];
            int count = Camera.GetAllCameras(cameras);
            for (int i = 0; i < count; i++)
            {
                if (cameras[i].targetTexture == target && KeepsBackground(cameras[i])) return true;
            }
            return false;
        }

        private static bool KeepsBackground(Camera camera)
        {
            if (camera.TryGetComponent(out HDAdditionalCameraData data)) return data.clearColorMode == HDAdditionalCameraData.ClearColorMode.None || !data.clearDepth;
            return camera.clearFlags == CameraClearFlags.Depth || camera.clearFlags == CameraClearFlags.Nothing;
        }
    }
}
