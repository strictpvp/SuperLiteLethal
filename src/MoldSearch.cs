using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>
    /// While a moon loads, the game compares every vain shroud with every other one, several times and through the engine.
    /// The shrouds are kept in a grid instead, which finds exactly the same ones.
    /// </summary>
    public static class MoldSearch
    {
        private const float NothingFound = 2000f;

        public static bool Enabled = true;

        private static readonly PointGrid growing = new PointGrid();
        private static readonly PointGrid grown = new PointGrid();
        private static bool choosing;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(MoldSpreadManager), nameof(MoldSpreadManager.GenerateMold)), prefix: Method(nameof(Reset)), finalizer: Method(nameof(Reset)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(MoldSpreadManager), nameof(MoldSpreadManager.GetClosestMoldDistance), new[] { typeof(Vector3), typeof(bool) }), prefix: Method(nameof(FindClosest)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(MoldSpreadManager), nameof(MoldSpreadManager.GetBiggestWeedPatch)), prefix: Method(nameof(BeforeChoosing)), finalizer: Method(nameof(AfterChoosing)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(MoldSpreadManager), nameof(MoldSpreadManager.GetAllMoldPositionsInRadius)), prefix: Method(nameof(CountNear)));
        }

        private static HarmonyMethod Method(string name)
        {
            return new HarmonyMethod(typeof(MoldSearch), name);
        }

        private static void Reset()
        {
            growing.Clear();
        }

        private static bool FindClosest(MoldSpreadManager __instance, Vector3 position, ref float __result)
        {
            if (!Enabled) return true;
            List<GameObject> mold = __instance.generatedMold;
            if (mold.Count < growing.Count) growing.Clear();
            while (growing.Count < mold.Count) growing.Add(mold[growing.Count].transform.position);
            __result = growing.ClosestDistance(position, NothingFound);
            return false;
        }

        private static void BeforeChoosing(MoldSpreadManager __instance)
        {
            List<Vector3> positions = __instance.grassInstancer.batchedPositions;
            if (!Enabled || positions == null) return;
            grown.Clear();
            foreach (Vector3 position in positions) grown.Add(position);
            choosing = true;
        }

        private static void AfterChoosing()
        {
            choosing = false;
            grown.Clear();
        }

        private static bool CountNear(Vector3 position, float radius, bool fillArray, ref int __result)
        {
            if (!choosing || fillArray) return true;
            __result = grown.CountWithin(position, radius);
            return false;
        }
    }
}
