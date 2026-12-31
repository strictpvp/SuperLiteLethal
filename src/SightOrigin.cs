using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>Reuse the eye position for range, angle and both ray directions in one player search.</summary>
    public static class SightOrigin
    {
        public static void Patch(Harmony harmony)
        {
            var patch = new HarmonyMethod(typeof(SightOrigin), nameof(Replace)) { priority = Priority.Last };
            harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyAI), "CheckLineOfSightForPlayer"), transpiler: patch);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyAI), "CheckLineOfSightForClosestPlayer"), transpiler: patch);
        }

        public static Vector3 Read(Transform eye, ref Transform previous, ref Vector3 position)
        {
            if (previous is null || !ReferenceEquals(eye, previous))
            {
                position = eye.position;
                previous = eye;
            }
            return position;
        }

        public static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            FieldInfo eye = AccessTools.Field(typeof(EnemyAI), "eye");
            MethodInfo getter = AccessTools.PropertyGetter(typeof(Transform), nameof(Transform.position));
            MethodInfo read = AccessTools.DeclaredMethod(typeof(SightOrigin), nameof(Read));
            LocalBuilder previous = generator.DeclareLocal(typeof(Transform));
            LocalBuilder position = generator.DeclareLocal(typeof(Vector3));
            bool loadedEye = false;
            foreach (CodeInstruction op in instructions)
            {
                if (loadedEye && op.Calls(getter) && op.labels.Count == 0 && op.blocks.Count == 0)
                {
                    yield return new CodeInstruction(OpCodes.Ldloca, previous);
                    yield return new CodeInstruction(OpCodes.Ldloca, position);
                    yield return new CodeInstruction(OpCodes.Call, read);
                }
                else yield return op;
                loadedEye = op.LoadsField(eye);
            }
        }
    }
}
