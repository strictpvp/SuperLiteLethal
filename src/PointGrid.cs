using System.Collections.Generic;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>Points sorted into square columns, so that a search looks at the neighborhood instead of at every point.</summary>
    public sealed class PointGrid
    {
        private const float CellSize = 5f;
        private const int LinearThreshold = 32;

        /// <summary>Added around a search so that rounding cannot hide a point on the border of a cell.</summary>
        private const float Margin = 0.01f;

        private readonly Dictionary<long, int> cells = new Dictionary<long, int>();
        // Each cell holds the index of its newest point. Reuse the backing array across moons.
        private readonly List<(Vector3 position, int previous)> points = new List<(Vector3, int)>();

        public int Count => points.Count;

        public void Clear()
        {
            cells.Clear();
            points.Clear();
        }

        public void Add(Vector3 point)
        {
            long key = Key(Cell(point.x), Cell(point.z));
            if (!cells.TryGetValue(key, out int previous)) previous = -1;
            cells[key] = points.Count;
            points.Add((point, previous));
        }

        /// <summary>The distance to the closest point, or the limit if there is none that near.</summary>
        public float ClosestDistance(Vector3 position, float limit)
        {
            if (points.Count == 0 || !(limit > 0f)) return limit;
            float best = float.PositiveInfinity;
            // For small sets a linear scan costs less than probing nine cells.
            if (points.Count > LinearThreshold)
            {
                int lastX = Cell(position.x + CellSize + Margin);
                int firstZ = Cell(position.z - CellSize - Margin);
                int lastZ = Cell(position.z + CellSize + Margin);
                for (int x = Cell(position.x - CellSize - Margin); x <= lastX; x++)
                {
                    for (int z = firstZ; z <= lastZ; z++)
                    {
                        if (!cells.TryGetValue(Key(x, z), out int i)) continue;
                        while (i >= 0)
                        {
                            var point = points[i];
                            float squared = SquaredDistance(position, point.position);
                            if (squared < best) best = squared;
                            i = point.previous;
                        }
                    }
                }
            }

            // Outside the neighborhood no point can be closer than CellSize.
            if (best >= CellSize * CellSize)
            {
                if (points.Count > LinearThreshold && limit <= CellSize) return limit;
                for (int i = 0; i < points.Count; i++)
                {
                    float squared = SquaredDistance(position, points[i].position);
                    if (squared < best) best = squared;
                }
            }
            float distance = Mathf.Sqrt(best);
            return distance < limit ? distance : limit;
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
                    if (!cells.TryGetValue(Key(x, z), out int i)) continue;
                    while (i >= 0)
                    {
                        var point = points[i];
                        i = point.previous;
                        if (SquaredDistance(position, point.position) <= radius * radius) count++;
                    }
                }
            }
            return count;
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        private static float SquaredDistance(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x;
            float y = a.y - b.y;
            float z = a.z - b.z;
            return x * x + y * y + z * z;
        }

        private static int Cell(float value)
        {
            return Mathf.FloorToInt(value / CellSize);
        }

        private static long Key(int x, int z)
        {
            // Int64 hashes by XORing its halves. Mix x to avoid collisions along diagonals.
            return ((long)unchecked(x * 73856093) << 32) | (uint)z;
        }
    }
}
