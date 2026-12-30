using System.Collections.Generic;
using DunGen;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>
    /// The game asks every room of the building, every frame, whether the player is in it, also while the player is outside.
    /// A position outside of the box around all rooms is in none of them.
    /// </summary>
    public static class TileSearch
    {
        /// <summary>Keeps positions on the border of a room for the game itself.</summary>
        private const float Margin = 0.1f;

        public static bool Enabled = true;

        private static readonly Dictionary<AdjacentRoomCullingModified, (int Count, Bounds Box)> boxes = new Dictionary<AdjacentRoomCullingModified, (int, Bounds)>();

        public static void Patch(Harmony harmony)
        {
            var changed = new HarmonyMethod(typeof(TileSearch), nameof(Forget));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(AdjacentRoomCullingModified), "AddDungeon"), postfix: changed);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(AdjacentRoomCullingModified), "RemoveDungeon"), postfix: changed);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(AdjacentRoomCullingModified), "ClearAllDungeons"), postfix: changed);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(AdjacentRoomCullingModified), "FindCurrentTile"), prefix: new HarmonyMethod(typeof(TileSearch), nameof(BeforeFind)));
        }

        private static void Forget()
        {
            boxes.Clear();
        }

        private static bool BeforeFind(AdjacentRoomCullingModified __instance, List<Tile> ___allTiles, ref Tile __result)
        {
            if (!Enabled) return true;
            if (!boxes.TryGetValue(__instance, out (int Count, Bounds Box) known) || known.Count != ___allTiles.Count)
            {
                known = (___allTiles.Count, FindBox(___allTiles));
                boxes[__instance] = known;
            }
            Transform target = __instance.TargetOverride;
            if (target == null) target = __instance.transform;
            if (known.Box.Contains(target.position)) return true;
            __result = null;
            return false;
        }

        private static Bounds FindBox(List<Tile> tiles)
        {
            var box = new Bounds();
            bool empty = true;
            foreach (Tile tile in tiles)
            {
                if (tile == null) continue;
                if (empty) box = tile.Bounds;
                else box.Encapsulate(tile.Bounds);
                empty = false;
            }
            box.Expand(Margin * 2f);
            return box;
        }
    }
}
