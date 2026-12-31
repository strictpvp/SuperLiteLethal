using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// Does not draw shadows that cannot reach the screen. HDRP draws every object in range of a light, and all 6 directions of a point light.
    /// Only objects on a line between the light and a visible point can cast a visible shadow, so leaving out the rest gives the same picture.
    /// </summary>
    public static class ShadowCulling
    {
        public static bool Enabled = true;

        /// <summary>Smallest margin, for camera jitter and rounding errors. In meters.</summary>
        private const float BaseMargin = 0.5f;

        /// <summary>Largest distance of the neighbouring texels blended into a shadow sample (3x3 filter and interpolation). In shadow texels.</summary>
        private const float FilterTexels = 3f;

        private const int MaxPlanes = 10;
        private const int FrustumPlanes = 6;

        /// <summary>The four sides and the near plane. The far plane is not used because extracting it from the matrix is inaccurate.</summary>
        private const int ReliablePlanes = 5;

        private static readonly Plane[] view = new Plane[FrustumPlanes];
        private static readonly Plane[] shadow = new Plane[FrustumPlanes];
        private static readonly Vector3[] viewCorners = new Vector3[5];
        private static readonly Vector3[] shadowCorners = new Vector3[5];
        private static readonly HashSet<HDShadowRequest> hidden = new HashSet<HDShadowRequest>();
        private static readonly System.Predicate<HDShadowRequest> shouldRemove = hidden.Contains;

        private static Camera camera;
        private static bool usable;
        private static bool prepared;
        private static bool failed;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDRenderPipeline), "PrepareLightsForGPU"), prefix: new HarmonyMethod(typeof(ShadowCulling), nameof(BeforeLights)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDAdditionalLightData), "UpdateShadowRequestData"), postfix: new HarmonyMethod(typeof(ShadowCulling), nameof(AfterRequest)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDShadowAtlas), "RenderShadowMaps"), prefix: new HarmonyMethod(typeof(ShadowCulling), nameof(BeforeDrawing)));
        }

        private static void BeforeLights(HDCamera hdCamera)
        {
            hidden.Clear();
            camera = hdCamera.camera;
            usable = Enabled && !failed && camera.cameraType == CameraType.Game;
            prepared = false;
        }

        // Most cameras without dynamic local shadows never need these planes.
        private static void PrepareView()
        {
            prepared = true;
            Matrix4x4 projection = camera.projectionMatrix;
            usable = projection.m32 == -1f;
            if (!usable) return;
            Matrix4x4 worldToCamera = camera.worldToCameraMatrix;
            GeometryUtility.CalculateFrustumPlanes(projection * worldToCamera, view);
            FillCorners(projection, worldToCamera, camera.farClipPlane, viewCorners);
        }

        private static void AfterRequest(HDAdditionalLightData __instance, HDCamera hdCamera, HDLightType lightType, HDShadowRequest shadowRequest)
        {
            // Shadows that are kept and reused are later seen from other directions, so they have to be drawn completely.
            if (!usable || !__instance.ShadowIsUpdatedEveryFrame()) return;
            if (lightType != HDLightType.Point && (lightType != HDLightType.Spot || __instance.spotLightShape == SpotLightShape.Box)) return;
            try
            {
                if (!prepared) PrepareView();
                if (!usable) return;
                float range = __instance.legacyLight.range;
                // HDRP stores the shadow view relative to the camera, but its culling planes in world space.
                Matrix4x4 worldToShadow = shadowRequest.view * Matrix4x4.Translate(-hdCamera.mainViewConstants.worldSpaceCameraPos);
                FillCorners(shadowRequest.projection, worldToShadow, range + __instance.shadowNearPlane, shadowCorners);
                // Shadow texels grow with the distance from the light, so take the margin from their size at the end of the light's range.
                float farTexel = shadowRequest.worldTexelSize * range;
                float margin = BaseMargin + farTexel * (FilterTexels + Mathf.Abs(shadowRequest.normalBias));
                if (Separated(view, shadowCorners, margin))
                {
                    hidden.Add(shadowRequest);
                    return;
                }
                GeometryUtility.CalculateFrustumPlanes(shadowRequest.projection * worldToShadow, shadow);
                if (Separated(shadow, viewCorners, margin))
                {
                    hidden.Add(shadowRequest);
                    return;
                }
                AddViewPlanes(ref shadowRequest.splitData, __instance.transform.position, margin);
            }
            catch (System.Exception e)
            {
                failed = true;
                usable = false;
                hidden.Clear();
                Plugin.Log.LogWarning($"Shadow culling disabled: {e}");
            }
        }

        /// <summary>Uses only planes that have the light on their inner side. Nothing outside such a plane can block a point on screen.</summary>
        private static void AddViewPlanes(ref ShadowSplitData split, Vector3 light, float margin)
        {
            int count = split.cullingPlaneCount;
            for (int i = 0; i < ReliablePlanes && count < MaxPlanes; i++)
            {
                Plane plane = view[i];
                plane.distance += margin;
                if (plane.GetDistanceToPoint(light) < 0f) continue;
                split.cullingPlaneCount = count + 1;
                split.SetCullingPlane(count, plane);
                count++;
            }
        }

        private static bool Separated(Plane[] planes, Vector3[] corners, float margin)
        {
            for (int i = 0; i < ReliablePlanes; i++)
            {
                Plane plane = planes[i];
                bool outside = true;
                foreach (Vector3 corner in corners)
                {
                    if (plane.GetDistanceToPoint(corner) >= -margin)
                    {
                        outside = false;
                        break;
                    }
                }
                if (outside) return true;
            }
            return false;
        }

        /// <summary>The apex and the four far corners, from angles and distance, because an inverse matrix is inaccurate at the far plane.</summary>
        private static void FillCorners(Matrix4x4 projection, Matrix4x4 worldToView, float far, Vector3[] corners)
        {
            Vector3 right = worldToView.GetRow(0);
            Vector3 up = worldToView.GetRow(1);
            Vector3 back = worldToView.GetRow(2);
            Vector4 offset = worldToView.GetColumn(3);
            Vector3 apex = -(right * offset.x + up * offset.y + back * offset.z);
            corners[4] = apex;
            for (int i = 0; i < 4; i++)
            {
                float x = ((i & 1) * 2 - 1 + projection.m02) / projection.m00;
                float y = ((i >> 1) * 2 - 1 + projection.m12) / projection.m11;
                corners[i] = apex + (right * x + up * y - back) * far;
            }
        }

        private static void BeforeDrawing(HDShadowAtlas __instance)
        {
            if (hidden.Count == 0 || __instance.m_IsACacheForShadows) return;
            // Compact once, preserving the draw order of every remaining request.
            __instance.m_ShadowRequests.RemoveAll(shouldRemove);
        }
    }
}
