using System.Collections.Generic;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>Points sorted into square columns, so that a search looks at the neighborhood instead of at every point.</summary>
    public sealed class PointGrid
    {
        private const float CellSize = 5f;

        /// <summary>Added around a search so that rounding cannot hide a point on the border of a cell.</summary>
        private const float Margin = 0.01f;

        private readonly Dictionary<long, List<Vector3>> cells = new Dictionary<long, List<Vector3>>();
        private readonly List<Vector3> points = new List<Vector3>();

        public int Count => points.Count;

        public void Clear()
        {
            cells.Clear();
            points.Clear();
        }

        public void Add(Vector3 point)
        {
            points.Add(point);
            long key = Key(Cell(point.x), Cell(point.z));
            if (!cells.TryGetValue(key, out List<Vector3> cell)) cells.Add(key, cell = new List<Vector3>());
            cell.Add(point);
        }

        /// <summary>The distance to the closest point, or the limit if there is none that near.</summary>
        public float ClosestDistance(Vector3 position, float limit)
        {
            float closest = Closest(position, limit, CellSize);
            // A point outside the searched cells is at least a cell away, so a closer one that was found is the closest of all.
            if (closest < CellSize) return closest;
            closest = limit;
            foreach (Vector3 point in points)
            {
                float distance = Vector3.Distance(position, point);
                if (distance < closest) closest = distance;
            }
            return closest;
        }

        private float Closest(Vector3 position, float limit, float radius)
        {
            float closest = limit;
            int lastX = Cell(position.x + radius + Margin);
            int firstZ = Cell(position.z - radius - Margin);
            int lastZ = Cell(position.z + radius + Margin);
            for (int x = Cell(position.x - radius - Margin); x <= lastX; x++)
            {
                for (int z = firstZ; z <= lastZ; z++)
                {
                    if (!cells.TryGetValue(Key(x, z), out List<Vector3> cell)) continue;
                    foreach (Vector3 point in cell)
                    {
                        float distance = Vector3.Distance(position, point);
                        if (distance < closest) closest = distance;
                    }
                }
            }
            return closest;
        }

        public int CountWithin(Vector3 position, float radius)
        {
            int count = 0;
            int lastX = Cell(position.x + radius + Margin);
            int firstZ = Cell(position.z - radius - Margin);
            int lastZ = Cell(position.z + radius + Margin);
            for (int x = Cell(position.x - radius - Margin); x <= lastX; x++)
            {
                for (int z = firstZ; z <= lastZ; z++)
                {
                    if (!cells.TryGetValue(Key(x, z), out List<Vector3> cell)) continue;
                    foreach (Vector3 point in cell)
                    {
                        Vector3 offset = point - position;
                        if (offset.sqrMagnitude <= radius * radius) count++;
                    }
                }
            }
            return count;
        }

        private static int Cell(float value)
        {
            return Mathf.FloorToInt(value / CellSize);
        }

        private static long Key(int x, int z)
        {
            return ((long)x << 32) | (uint)z;
        }
    }
}
