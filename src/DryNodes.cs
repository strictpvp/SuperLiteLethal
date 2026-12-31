using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>On dry moons the game aliases the dry nodes to all nodes but leaves the water cache empty.</summary>
    public static class DryNodes
    {
        private static GameObject[] confirmedDry;
        private static float retry;

        public static void Patch(Harmony harmony)
        {
            UnityEngine.SceneManagement.SceneManager.sceneUnloaded += _ => confirmedDry = null;
            harmony.Patch(AccessTools.DeclaredMethod(typeof(RoundManager), "GetOutsideAINodes"),
                prefix: new HarmonyMethod(typeof(DryNodes), nameof(Before)),
                postfix: new HarmonyMethod(typeof(DryNodes), nameof(After)));
        }

        private static bool Before(RoundManager __instance, bool __0, out bool __state)
        {
            __state = false;
            if (!__0 || StartOfRound.Instance == null || !StartOfRound.Instance.shipHasLanded) return true;
            GameObject[] nodes = __instance.outsideAINodes;
            if (nodes == null || !ReferenceEquals(nodes, confirmedDry) || Time.unscaledTime >= retry ||
                nodes.Length == 0 || nodes[0] == null || !ReferenceEquals(nodes, __instance.outsideAIDryNodes))
            {
                __state = true;
                return true;
            }
            // The original also copies the current ordering. Let it run if another search sorted the nodes.
            GameObject[] copy = __instance.outsideAIDryNodesUnordered;
            if (copy == null || copy.Length != nodes.Length) return true;
            for (int i = 0; i < nodes.Length; i++)
                if (!ReferenceEquals(nodes[i], copy[i])) return true;
            return false;
        }

        private static void After(RoundManager __instance, bool __state)
        {
            if (!__state) return;
            GameObject[] water = __instance.outsideAIWaterNodes;
            confirmedDry = (water == null || water.Length == 0 || water[0] == null)
                && ReferenceEquals(__instance.outsideAINodes, __instance.outsideAIDryNodes)
                ? __instance.outsideAINodes : null;
            retry = Time.unscaledTime + 0.5f;
        }
    }
}
