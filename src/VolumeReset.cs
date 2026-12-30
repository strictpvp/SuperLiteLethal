using System.Collections.Generic;
using HarmonyLib;
using UnityEngine.Rendering;

namespace SuperLiteLethal
{
    /// <summary>
    /// Before the effect volumes are blended, every setting of every effect goes back to its default, for each camera and frame.
    /// Blending marks each setting that it writes, so only the marked ones can differ from their default.
    /// </summary>
    public static class VolumeReset
    {
        public static bool Enabled = true;

        /// <summary>Stacks that were reset completely once.</summary>
        private static readonly HashSet<VolumeStack> known = new HashSet<VolumeStack>();

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(VolumeManager), "ReplaceData"), prefix: new HarmonyMethod(typeof(VolumeReset), nameof(BeforeReplace)));
        }

        private static bool BeforeReplace(VolumeStack stack)
        {
            if (!Enabled || !known.Contains(stack))
            {
                // Stacks of cameras that are gone must not pile up.
                if (known.Count > 32) known.Clear();
                if (Enabled) known.Add(stack);
                return true;
            }
            foreach ((VolumeParameter parameter, VolumeParameter defaultValue) in stack.defaultParameters)
            {
                if (!parameter.m_OverrideState) continue;
                parameter.m_OverrideState = false;
                parameter.SetValue(defaultValue);
            }
            return false;
        }
    }
}
