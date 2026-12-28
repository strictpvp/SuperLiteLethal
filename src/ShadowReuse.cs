using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace SuperLiteLethal
{
    /// <summary>
    /// 실험용. 던전 조명마다 벽과 바닥의 그림자를 저장해 두고, 플레이어, 적, 문, 아이템의 그림자만 매 프레임 그린다.
    /// 저장할 자리가 없는 조명은 원래 방식으로 둔다.
    /// </summary>
    public sealed class ShadowReuse : MonoBehaviour
    {
        /// <summary>CullFactory가 숨겼던 방이 다시 보일 때를 위해, 저장한 그림자도 이 간격으로 새로 그린다.</summary>
        private const float RefreshSeconds = 0.5f;

        /// <summary>자리를 배정받을 시간. 지나도 없으면 그림자가 보이지 않으므로 되돌린다.</summary>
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

        // 자리가 있는지 정확히 알 수 있도록 한 프레임에 하나씩만 바꾼다.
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

        /// <summary>조명을 돌아가며 조금씩 처리해 한 프레임에 몰리지 않게 한다.</summary>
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
            // 꺼진 조명은 자리를 내놓았다가 켜질 때 다시 받는다.
            if (!light.isActiveAndEnabled || HDCachedShadowManager.instance.LightHasBeenPlacedInAtlas(light))
            {
                unplacedSince.Remove(light);
                if (light.isActiveAndEnabled) light.RequestShadowMapRendering();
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
