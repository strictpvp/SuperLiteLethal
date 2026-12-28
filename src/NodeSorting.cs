using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>
    /// 적은 길을 고를 때 모든 길 노드를 거리순으로 정렬하는데, 비교할 때마다 두 노드의 위치를 엔진에서 읽는다.
    /// 거리를 노드마다 한 번만 계산해 같은 순서로 정렬한다.
    /// </summary>
    public static class NodeSorting
    {
        private static readonly Dictionary<Type, FieldInfo> CenterFields = new Dictionary<Type, FieldInfo>();
        private static float[] distances = new float[256];

        public static void Patch(Harmony harmony)
        {
            // 같은 메서드를 고치는 PathfindingLagFix가 원래 코드를 볼 수 있도록 마지막에 바꾼다.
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

            // 가까운 순인지 먼 순인지는 거리가 다른 두 노드를 원래 비교 함수에 넣어 알아낸다.
            bool nearestFirst = comparison(nodes[0], nodes[other]) < 0 == distances[0] < distances[other];
            Array.Sort(distances, nodes, 0, count);
            if (!nearestFirst) Array.Reverse(nodes);
        }

        /// <summary>거리를 재는 기준점은 비교 함수가 붙잡아 둔 pos 변수에 있다.</summary>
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
