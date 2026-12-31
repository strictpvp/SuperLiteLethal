using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// Experimental. Keeps the shadows of walls and floors for each dungeon light and draws only those of players, enemies, doors and items every frame.
    /// Lights that do not fit into the cache keep the original behaviour.
    /// </summary>
    public sealed class ShadowReuse : MonoBehaviour
    {
        /// <summary>Kept shadows are also redrawn at this interval, for rooms that CullFactory hid and shows again.</summary>
        private const float RefreshSeconds = 0.5f;

        /// <summary>Time to get a place in the cache. A light without a place has no shadows, so it is reverted after this.</summary>
        private const float PlacementSeconds = 0.25f;

        private static bool dungeonReady;

        private readonly List<HDAdditionalLightData> waiting = new List<HDAdditionalLightData>();
        private readonly List<HDAdditionalLightData> reused = new List<HDAdditionalLightData>();
        private readonly Dictionary<HDAdditionalLightData, float> unplacedSince = new Dictionary<HDAdditionalLightData, float>();

        private int next;
        private float refreshBudget;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(StartOfRound), "openingDoorsSequence"), postfix: new HarmonyMethod(typeof(ShadowReuse), nameof(AfterLoading)));
        }

        private static void AfterLoading()
        {
            dungeonReady = true;
        }

        private void Update()
        {
            if (dungeonReady)
            {
                dungeonReady = false;
                Prepare();
            }
            if (waiting.Count > 0) ConvertNext();
            if (reused.Count > 0) RefreshSome();
        }

        private void Prepare()
        {
            waiting.Clear();
            reused.Clear();
            unplacedSince.Clear();
            next = 0;
            refreshBudget = 0f;
            DunGen.Dungeon dungeon = FindObjectOfType<DunGen.Dungeon>();
            if (dungeon == null) return;

            Transform root = dungeon.transform;
            var movers = new HashSet<Transform>();
            AddMovers<Animator>(root, movers);
            AddMovers<Animation>(root, movers);
            AddMovers<Rigidbody>(root, movers);
            AddMovers<NetworkObject>(root, movers);

            int still = 0;
            foreach (MeshRenderer renderer in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (IsMoving(renderer.transform, root, movers)) continue;
                renderer.staticShadowCaster = true;
                still++;
            }
            foreach (HDAdditionalLightData light in root.GetComponentsInChildren<HDAdditionalLightData>(true))
            {
                if (light.shadowUpdateMode == ShadowUpdateMode.EveryFrame && (light.type == HDLightType.Spot || light.type == HDLightType.Point)) waiting.Add(light);
            }
            Plugin.Log.LogInfo($"Shadow reuse: {waiting.Count} lights, {still} still objects");
        }

        private static void AddMovers<T>(Transform root, HashSet<Transform> movers) where T : Component
        {
            foreach (T component in root.GetComponentsInChildren<T>(true))
            {
                if (component.transform != root) movers.Add(component.transform);
            }
        }

        private static bool IsMoving(Transform part, Transform root, HashSet<Transform> movers)
        {
            for (Transform current = part; current != null && current != root; current = current.parent)
            {
                if (movers.Contains(current)) return true;
            }
            return false;
        }

        // Convert only one light per frame so that the free space is known exactly.
        private void ConvertNext()
        {
            int last = waiting.Count - 1;
            HDAdditionalLightData light = waiting[last];
            waiting.RemoveAt(last);
            if (light == null || !HDCachedShadowManager.instance.WouldFitInAtlas(light)) return;
            light.alwaysDrawDynamicShadows = true;
            light.updateUponLightMovement = true;
            light.onDemandShadowRenderOnPlacement = true;
            light.shadowUpdateMode = ShadowUpdateMode.OnDemand;
            reused.Add(light);
        }

        /// <summary>Goes through the lights a few at a time so that the work does not pile up in one frame.</summary>
        private void RefreshSome()
        {
            refreshBudget = Mathf.Min(refreshBudget + reused.Count * Time.deltaTime / RefreshSeconds, reused.Count);
            for (; refreshBudget >= 1f && reused.Count > 0; refreshBudget--)
            {
                if (next >= reused.Count) next = 0;
                HDAdditionalLightData light = reused[next];
                if (light == null || !KeepReusing(light))
                {
                    reused.RemoveAt(next);
                    continue;
                }
                next++;
            }
        }

        private bool KeepReusing(HDAdditionalLightData light)
        {
            // A disabled light gives up its place and gets a new one when it is enabled.
            bool active = light.isActiveAndEnabled;
            if (!active || HDCachedShadowManager.instance.LightHasBeenPlacedInAtlas(light))
            {
                unplacedSince.Remove(light);
                if (active) light.RequestShadowMapRendering();
                return true;
            }
            float now = Time.realtimeSinceStartup;
            if (!unplacedSince.TryGetValue(light, out float since))
            {
                unplacedSince.Add(light, now);
                return true;
            }
            if (now - since < PlacementSeconds) return true;
            unplacedSince.Remove(light);
            light.shadowUpdateMode = ShadowUpdateMode.EveryFrame;
            light.alwaysDrawDynamicShadows = false;
            return false;
        }
    }
}
