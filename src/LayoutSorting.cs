using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace SuperLiteLethal
{
    /// <summary>Reuse hierarchy depths only during the layout queue sort, before any layout callbacks run.</summary>
    public static class LayoutSorting
    {
        private static readonly Dictionary<Transform, int> depths = new Dictionary<Transform, int>();
        private static readonly Comparison<ICanvasElement> compare = Compare;
        private static readonly MethodInfo original = AccessTools.DeclaredMethod(typeof(CanvasUpdateRegistry), "SortLayoutList");

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(CanvasUpdateRegistry), "PerformUpdate"),
                transpiler: new HarmonyMethod(typeof(LayoutSorting), nameof(PrepareSort)) { priority = Priority.Last });
        }

        public static IEnumerable<CodeInstruction> PrepareSort(IEnumerable<CodeInstruction> instructions)
        {
            var field = AccessTools.Field(typeof(CanvasUpdateRegistry), "s_SortLayoutFunction");
            var prepare = AccessTools.DeclaredMethod(typeof(LayoutSorting), nameof(Begin));
            foreach (CodeInstruction instruction in instructions)
            {
                yield return instruction;
                if (field?.FieldType == typeof(Comparison<ICanvasElement>) && instruction.LoadsField(field))
                    yield return new CodeInstruction(OpCodes.Call, prepare);
            }
        }

        public static Comparison<ICanvasElement> Begin(Comparison<ICanvasElement> current)
        {
            depths.Clear();
            return current != null && current.Method == original ? compare : current;
        }

        private static int Compare(ICanvasElement a, ICanvasElement b)
        {
            return Depth(a.transform) - Depth(b.transform);
        }

        private static int Depth(Transform transform)
        {
            if (transform == null) return 0;
            if (depths.TryGetValue(transform, out int depth)) return depth;
            for (Transform parent = transform.parent; parent != null; parent = parent.parent)
            {
                depth++;
                if (depths.TryGetValue(parent, out int known))
                {
                    depth += known;
                    break;
                }
            }
            depths.Add(transform, depth);
            return depth;
        }
    }
}
