using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>
    /// To pick a path, enemies sort all path nodes by distance and read both positions from the engine for every comparison.
    /// Computes each distance once and sorts into the same order.
    /// </summary>
    public static class NodeSorting
    {
        private static readonly Dictionary<Type, FieldInfo> CenterFields = new Dictionary<Type, FieldInfo>();
        private static float[] distances = new float[256];

        public static void Patch(Harmony harmony)
        {
            // Replace last so that PathfindingLagFix, which patches the same methods, sees the original code.
            var transpiler = new HarmonyMethod(typeof(NodeSorting), nameof(ReplaceSort)) { priority = Priority.Last };
            foreach (Type type in new[] { typeof(EnemyAI), typeof(CaveDwellerAI), typeof(PumaAI), typeof(StingrayAI) })
            {
                foreach (MethodInfo method in AccessTools.GetDeclaredMethods(type))
                {
                    if (SortsNodes(method)) harmony.Patch(method, transpiler: transpiler);
                }
            }
        }

        private static bool SortsNodes(MethodInfo method)
        {
            if (method.IsAbstract || method.GetMethodBody() == null) return false;
            foreach (CodeInstruction instruction in PatchProcessor.GetOriginalInstructions(method))
            {
                if (instruction.operand is MethodInfo called && IsNodeSort(called)) return true;
            }
            return false;
        }

        private static bool IsNodeSort(MethodInfo method)
        {
            if (method.DeclaringType != typeof(Array) || method.Name != nameof(Array.Sort)) return false;
            ParameterInfo[] parameters = method.GetParameters();
            return parameters.Length == 2 && parameters[0].ParameterType == typeof(GameObject[]) && parameters[1].ParameterType == typeof(Comparison<GameObject>);
        }

        public static IEnumerable<CodeInstruction> ReplaceSort(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo sort = AccessTools.DeclaredMethod(typeof(NodeSorting), nameof(Sort));
            return CallReplacer.Replace(instructions, method => IsNodeSort(method) ? sort : null);
        }

        public static void Sort(GameObject[] nodes, Comparison<GameObject> comparison)
        {
            FieldInfo centerField = FindCenterField(comparison.Target);
            if (centerField == null)
            {
                Array.Sort(nodes, comparison);
                return;
            }

            int count = nodes.Length;
            if (distances.Length < count) distances = new float[count * 2];
            var center = (Vector3)centerField.GetValue(comparison.Target);
            int other = 0;
            for (int i = 0; i < count; i++)
            {
                distances[i] = (center - nodes[i].transform.position).sqrMagnitude;
                if (distances[i] != distances[0]) other = i;
            }
            if (other == 0) return;

            // To learn whether it sorts by nearest or farthest, give the original comparison two nodes at different distances.
            bool nearestFirst = comparison(nodes[0], nodes[other]) < 0 == distances[0] < distances[other];
            Array.Sort(distances, nodes, 0, count);
            if (!nearestFirst) Array.Reverse(nodes);
        }

        /// <summary>The point that distances are measured from is in the pos variable captured by the comparison.</summary>
        private static FieldInfo FindCenterField(object closure)
        {
            if (closure == null) return null;
            Type type = closure.GetType();
            if (CenterFields.TryGetValue(type, out FieldInfo field)) return field;
            field = type.GetField("pos", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (field != null && field.FieldType != typeof(Vector3)) field = null;
            CenterFields.Add(type, field);
            return field;
        }
    }
}
