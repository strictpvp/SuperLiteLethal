using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// Optional. Draws the two farthest cascades of the sun's shadows in turns, so each is drawn every second frame.
    /// In between, the shadow map of the previous frame is used from where it was drawn, so shadows of still objects stay in place.
    /// </summary>
    public static class FarSunShadows
    {
        public static bool Enabled;

        /// <summary>The first cascade that is drawn in turns. The smaller ones are close to the camera and always up to date.</summary>
        public const int FirstCascade = 2;

        private const int MaxCascades = 4;

        /// <summary>When the camera moves or turns more than this in a frame, too much of the screen would be outside the kept shadow map.</summary>
        private const float MaxMove = 0.5f;
        private const float MaxTurnDegrees = 1f;

        private sealed class Kept
        {
            public int Frame = -1;
            public Rect Viewport;
            public Vector3 CameraPosition;
            public Quaternion CameraRotation;
            public Vector4 Sphere;
            public Matrix4x4 View;
            public Matrix4x4 Projection;
            public Matrix4x4 DeviceProjection;
            public Matrix4x4 DeviceProjectionYFlip;
            public Matrix4x4 ShadowToWorld;
            public float WorldTexelSize;
            public float ShadowSoftness;
        }

        private static readonly Kept[] kept = { new Kept(), new Kept(), new Kept(), new Kept() };
        private static readonly HashSet<HDShadowRequest> reused = new HashSet<HDShadowRequest>();
        private static readonly System.Predicate<HDShadowRequest> shouldRemove = reused.Contains;

        private static Camera owner;
        private static HDAdditionalLightData sun;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "PrepareLightsForGPU"), prefix: new HarmonyMethod(typeof(FarSunShadows), nameof(BeforeLights)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDAdditionalLightData), "UpdateShadowRequestData"), postfix: new HarmonyMethod(typeof(FarSunShadows), nameof(AfterRequest)) { priority = Priority.Last });
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDShadowAtlas), "RenderShadowMaps"), prefix: new HarmonyMethod(typeof(FarSunShadows), nameof(BeforeDrawing)));
            Enabled = true;
        }

        private static void BeforeLights()
        {
            reused.Clear();
        }

        private static void AfterRequest(HDAdditionalLightData __instance, HDCamera hdCamera, HDShadowManager manager, HDShadowSettings shadowSettings, HDLightType lightType, int shadowIndex, HDShadowRequest shadowRequest)
        {
            if (lightType != HDLightType.Directional) return;
            Camera camera = hdCamera.camera;
            if (camera != owner || __instance != sun)
            {
                // All cameras draw into the same shadow map, so what was kept is overwritten now.
                foreach (Kept cascade in kept) cascade.Frame = -1;
                owner = camera;
                sun = __instance;
            }
            if (shadowIndex < FirstCascade || shadowIndex >= MaxCascades) return;
            if (!Enabled || camera.cameraType != CameraType.Game || !__instance.ShadowIsUpdatedEveryFrame()) return;
            Kept last = kept[shadowIndex];
            Vector3 position = hdCamera.mainViewConstants.worldSpaceCameraPos;
            if (CanReuse(last, shadowRequest, position, camera.transform.rotation, shadowIndex))
            {
                Restore(last, shadowRequest, position);
                Vector4 sphere = last.Sphere;
                sphere.x -= position.x;
                sphere.y -= position.y;
                sphere.z -= position.z;
                manager.UpdateCascade(shadowIndex, sphere, shadowSettings.cascadeShadowBorders[shadowIndex]);
                reused.Add(shadowRequest);
                return;
            }
            last.Frame = Time.frameCount;
            last.Viewport = shadowRequest.dynamicAtlasViewport;
            last.CameraPosition = position;
            last.CameraRotation = camera.transform.rotation;
            last.Sphere = shadowRequest.splitData.cullingSphere;
            last.View = shadowRequest.view;
            last.Projection = shadowRequest.projection;
            last.DeviceProjection = shadowRequest.deviceProjection;
            last.DeviceProjectionYFlip = shadowRequest.deviceProjectionYFlip;
            last.ShadowToWorld = shadowRequest.shadowToWorld;
            last.WorldTexelSize = shadowRequest.worldTexelSize;
            last.ShadowSoftness = shadowRequest.shadowSoftness;
        }

        private static bool CanReuse(Kept last, HDShadowRequest request, Vector3 position, Quaternion rotation, int cascade)
        {
            int frame = Time.frameCount;
            if (last.Frame != frame - 1 || ((frame + cascade) & 1) == 0) return false;
            if (last.Viewport != request.dynamicAtlasViewport) return false;
            if ((position - last.CameraPosition).sqrMagnitude > MaxMove * MaxMove) return false;
            return Quaternion.Angle(rotation, last.CameraRotation) <= MaxTurnDegrees;
        }

        /// <summary>HDRP stores shadow matrices relative to the camera, so they are moved by the distance the camera went since.</summary>
        private static void Restore(Kept last, HDShadowRequest request, Vector3 position)
        {
            Vector3 moved = position - last.CameraPosition;
            Matrix4x4 view = last.View * Matrix4x4.Translate(moved);
            request.view = view;
            request.position = view.GetColumn(3);
            request.projection = last.Projection;
            request.deviceProjection = last.DeviceProjection;
            request.deviceProjectionYFlip = last.DeviceProjectionYFlip;
            request.shadowToWorld = (Matrix4x4.Translate(-moved) * last.ShadowToWorld.transpose).transpose;
            request.worldTexelSize = last.WorldTexelSize;
            request.shadowSoftness = last.ShadowSoftness;
        }

        private static void BeforeDrawing(HDShadowAtlas __instance)
        {
            if (reused.Count == 0 || __instance.m_IsACacheForShadows) return;
            // Compact once, preserving the draw order of every remaining request.
            __instance.m_ShadowRequests.RemoveAll(shouldRemove);
        }
    }
}
