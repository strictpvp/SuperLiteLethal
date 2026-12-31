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
        /// <summary>Allow for rounding when combining room bounds.</summary>
        private const float Margin = 0.1f;

        public static bool Enabled = true;

        private static readonly Queue<Tile> pending = new Queue<Tile>();
        private static readonly HashSet<Tile> seen = new HashSet<Tile>();
        private static readonly Dictionary<AdjacentRoomCullingModified, (int Count, Bounds Box)> boxes = new Dictionary<AdjacentRoomCullingModified, (int, Bounds)>();

        public static void Patch(Harmony harmony)
        {
            var changed = new HarmonyMethod(typeof(TileSearch), nameof(Forget));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(AdjacentRoomCullingModified), "AddDungeon"), postfix: changed);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(AdjacentRoomCullingModified), "RemoveDungeon"), postfix: changed);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(AdjacentRoomCullingModified), "ClearAllDungeons"), postfix: changed);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(AdjacentRoomCullingModified), "FindCurrentTile"), prefix: new HarmonyMethod(typeof(TileSearch), nameof(BeforeFind)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(AdjacentRoomCullingModified), "SearchForNewCurrentTile"), prefix: new HarmonyMethod(typeof(TileSearch), nameof(BeforeMove)));
        }

        private static void Forget()
        {
            boxes.Clear();
        }

        private static bool BeforeFind(AdjacentRoomCullingModified __instance, List<Tile> ___allTiles, ref Tile __result)
        {
            if (!Enabled) return true;
            Vector3 position = TargetPosition(__instance);
            __result = null;
            if (!InsideDungeon(__instance, ___allTiles, position)) return false;
            foreach (Tile tile in ___allTiles)
            {
                if (tile == null || !tile.Bounds.Contains(position)) continue;
                __result = tile;
                break;
            }
            return false;
        }

        // Follow the original breadth-first order, including ties at overlapping room boundaries.
        private static bool BeforeMove(AdjacentRoomCullingModified __instance, List<Tile> ___allTiles, Tile ___currentTile, ref Tile __result)
        {
            if (!Enabled || ___currentTile == null || RoundManager.Instance == null) return true;
            Vector3 position = TargetPosition(__instance);
            Collider entrance = RoundManager.Instance.startRoomSpecialBounds;
            if (entrance != null && entrance.bounds.Contains(position)) return true;

            __result = null;
            if (!InsideDungeon(__instance, ___allTiles, position)) return false;
            try
            {
                EnqueueNeighbors(___currentTile);
                while (pending.Count != 0)
                {
                    Tile tile = pending.Dequeue();
                    if (tile.Bounds.Contains(position))
                    {
                        __result = tile;
                        break;
                    }
                    EnqueueNeighbors(tile);
                }
                return false;
            }
            finally
            {
                pending.Clear();
                seen.Clear();
            }
        }

        private static void EnqueueNeighbors(Tile tile)
        {
            foreach (Doorway door in tile.UsedDoorways)
            {
                if (door == null) continue;
                Doorway connected = door.ConnectedDoorway;
                if (connected == null) continue;
                Tile neighbor = connected.Tile;
                if (neighbor != null && seen.Add(neighbor)) pending.Enqueue(neighbor);
            }
        }

        private static Vector3 TargetPosition(AdjacentRoomCullingModified owner)
        {
            Transform target = owner.TargetOverride;
            return (target == null ? owner.transform : target).position;
        }

        private static bool InsideDungeon(AdjacentRoomCullingModified owner, List<Tile> tiles, Vector3 position)
        {
            if (!boxes.TryGetValue(owner, out var known) || known.Count != tiles.Count)
            {
                known = (tiles.Count, FindBox(tiles));
                boxes[owner] = known;
            }
            return known.Box.Contains(position);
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
