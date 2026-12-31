using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// The sun's shadows are drawn in up to 4 cascades, each with every object in a wide box around the view. Outdoors that is most of the trees.
    /// Only objects between the sun and the part of the view that uses a cascade can cast a visible shadow there, so the rest is left out.
    /// </summary>
    public static class SunShadows
    {
        public static bool Enabled = true;

        /// <summary>Smallest margin, for camera jitter and rounding errors. In meters.</summary>
        private const float BaseMargin = 0.5f;

        /// <summary>Largest distance of the neighbouring texels blended into a shadow sample (5x5 filter and interpolation). In shadow texels.</summary>
        private const float FilterTexels = 4f;

        private const int MaxPlanes = 10;
        private const int MaxCascades = 4;

        /// <summary>Corner indices of each side of the view volume: bit 0 is right, bit 1 is top, bit 2 is far.</summary>
        private static readonly int[][] sides =
        {
            new[] { 0, 2, 6, 4 },
            new[] { 1, 5, 7, 3 },
            new[] { 0, 4, 5, 1 },
            new[] { 2, 3, 7, 6 },
            new[] { 0, 1, 3, 2 },
            new[] { 4, 6, 7, 5 }
        };

        // The frustum changes each render but its face connectivity and edge order never change.
        private static readonly (int A, int B, int Corner)[] edges = BuildEdges();
        private static readonly Vector3[] corners = new Vector3[8];
        private static readonly Vector3[] normals = new Vector3[6];
        private static readonly bool[] lit = new bool[6];
        private static readonly Plane[] planes = new Plane[MaxPlanes];

        /// <summary>The view depth up to which the smaller cascades cover the whole screen, for each cascade.</summary>
        private static readonly float[] covered = new float[MaxCascades + 1];

        private static bool failed;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HDAdditionalLightData), "UpdateShadowRequestData"), postfix: new HarmonyMethod(typeof(SunShadows), nameof(AfterRequest)));
        }

        private static void AfterRequest(HDAdditionalLightData __instance, HDCamera hdCamera, HDShadowSettings shadowSettings, HDLightType lightType, HDShadowFilteringQuality filteringQuality, int shadowIndex, HDShadowRequest shadowRequest)
        {
            if (!Enabled || failed || lightType != HDLightType.Directional || shadowIndex >= MaxCascades) return;
            // A cascade that is used again in the next frame also needs the objects next to the screen.
            if (FarSunShadows.Enabled && shadowIndex >= FarSunShadows.FirstCascade) return;
            // The highest quality blurs over a distance that depends on the scene, so no margin is certain to be enough.
            if (filteringQuality == HDShadowFilteringQuality.High || !__instance.ShadowIsUpdatedEveryFrame()) return;
            Camera camera = hdCamera.camera;
            Matrix4x4 projection = camera.projectionMatrix;
            if (camera.cameraType != CameraType.Game || projection.m32 != -1f) return;
            try
            {
                Matrix4x4 worldToView = camera.worldToCameraMatrix;
                Vector3 right = worldToView.GetRow(0);
                Vector3 up = worldToView.GetRow(1);
                Vector3 back = worldToView.GetRow(2);
                Vector4 offset = worldToView.GetColumn(3);
                Vector3 eye = -(right * offset.x + up * offset.y + back * offset.z);
                Vector4 sphere = shadowRequest.splitData.cullingSphere;
                Vector3 center = (Vector3)sphere - eye;
                float depth = -Vector3.Dot(center, back);
                if (shadowIndex == 0) covered[0] = 0f;
                float near = covered[shadowIndex];
                covered[shadowIndex + 1] = CoveredDepth(near, depth, Vector3.Cross(center, back).magnitude, sphere.w * Mathf.Sqrt(1f - shadowSettings.cascadeShadowBorders[shadowIndex]), projection);
                float margin = BaseMargin + shadowRequest.worldTexelSize * (FilterTexels + Mathf.Abs(shadowRequest.normalBias));
                float far = depth + sphere.w;
                if (far <= near) return;
                for (int i = 0; i < 4; i++)
                {
                    float x = ((i & 1) * 2 - 1 + projection.m02) / projection.m00;
                    float y = ((i >> 1 & 1) * 2 - 1 + projection.m12) / projection.m11;
                    Vector3 ray = right * x + up * y - back;
                    corners[i] = eye + ray * near;
                    corners[i + 4] = eye + ray * far;
                }
                // The slopes of the sides come from the projection, because the near corners can all be at the same point.
                normals[0] = (right - back * ((1f - projection.m02) / projection.m00)).normalized;
                normals[1] = (-right - back * ((1f + projection.m02) / projection.m00)).normalized;
                normals[2] = (up - back * ((1f - projection.m12) / projection.m11)).normalized;
                normals[3] = (-up - back * ((1f + projection.m12) / projection.m11)).normalized;
                normals[4] = -back;
                normals[5] = back;
                int count = FindPlanes(__instance.transform.forward, margin);
                if (count == 0) return;
                shadowRequest.splitData.cullingPlaneCount = count;
                for (int i = 0; i < count; i++) shadowRequest.splitData.SetCullingPlane(i, planes[i]);
            }
            catch (System.Exception e)
            {
                failed = true;
                Plugin.Log.LogWarning($"Sun shadow culling disabled: {e}");
            }
        }

        /// <summary>The depth up to which every point on screen is inside this cascade's sphere or a smaller one, so that larger cascades are not used there.</summary>
        private static float CoveredDepth(float before, float depth, float sideways, float radius, Matrix4x4 projection)
        {
            float x = (1f + Mathf.Abs(projection.m02)) / projection.m00;
            float y = (1f + Mathf.Abs(projection.m12)) / projection.m11;
            float slope = x * x + y * y;
            radius -= sideways;
            if (radius <= 0f) return before;
            // A screen corner at depth z is inside if (z - depth)^2 + z^2 * slope <= radius^2.
            float a = 1f + slope;
            float root = depth * depth - a * (depth * depth - radius * radius);
            if (root <= 0f) return before;
            root = Mathf.Sqrt(root);
            float start = (depth - root) / a;
            return start <= before + 0.01f ? Mathf.Max(before, (depth + root) / a) : before;
        }

        /// <summary>
        /// Stretches the view volume towards the sun. Its sides that face away from the sun stay,
        /// and each edge between such a side and another one gets a plane along the direction of the light.
        /// </summary>
        private static int FindPlanes(Vector3 light, float margin)
        {
            int count = 0;
            for (int i = 0; i < 6; i++)
            {
                lit[i] = Vector3.Dot(normals[i], light) > 0f;
                if (!lit[i]) count = Add(count, normals[i], corners[sides[i][3]], margin);
            }
            foreach (var (a, b, corner) in edges)
            {
                if (lit[a] == lit[b]) continue;
                // Both sides meet in this edge, so the cross product of their normals is its direction even when it has no length.
                Vector3 normal = Vector3.Cross(Vector3.Cross(normals[a], normals[b]), light);
                if (normal.sqrMagnitude < 1e-6f) continue;
                normal.Normalize();
                // The normal lies between those of both sides, so their sum tells on which side the volume is.
                if (Vector3.Dot(normal, normals[a] + normals[b]) < 0f) normal = -normal;
                count = Add(count, normal, corners[corner], margin);
            }
            return count > MaxPlanes ? 0 : count;
        }

        private static int Add(int count, Vector3 normal, Vector3 point, float margin)
        {
            if (count < MaxPlanes) planes[count] = new Plane(normal, margin - Vector3.Dot(normal, point));
            return count + 1;
        }

        private static (int, int, int)[] BuildEdges()
        {
            var result = new System.Collections.Generic.List<(int, int, int)>(12);
            for (int a = 0; a < sides.Length; a++)
            {
                for (int b = a + 1; b < sides.Length; b++)
                {
                    int shared = 0;
                    foreach (int corner in sides[a])
                    {
                        if (System.Array.IndexOf(sides[b], corner) < 0) continue;
                        // Use the same endpoint as the original search to preserve floating-point rounding.
                        if (++shared == 2) result.Add((a, b, corner));
                    }
                }
            }
            return result.ToArray();
        }
    }
}
