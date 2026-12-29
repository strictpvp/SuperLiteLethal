using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>
    /// Items on the floor rewrite the same position every frame. While the position does not change, update only every few frames.
    /// </summary>
    public static class RestingItems
    {
        private const int RefreshFrames = 10;

        private sealed class State
        {
            public Vector3 Target;
            public int LastRun = -RefreshFrames;
            public int SkippedFrame = -1;
        }

        private static readonly ConditionalWeakTable<GrabbableObject, State> States = new ConditionalWeakTable<GrabbableObject, State>();

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(GrabbableObject), "Update"), prefix: new HarmonyMethod(typeof(RestingItems), nameof(BeforeUpdate)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(GrabbableObject), "LateUpdate"), prefix: new HarmonyMethod(typeof(RestingItems), nameof(BeforeLateUpdate)));
        }

        private static bool BeforeUpdate(GrabbableObject __instance)
        {
            if (!IsResting(__instance)) return true;
            State state = States.GetOrCreateValue(__instance);
            int frame = Time.frameCount;
            Vector3 target = __instance.targetFloorPosition;
            if (frame - state.LastRun >= RefreshFrames || target.x != state.Target.x || target.y != state.Target.y || target.z != state.Target.z)
            {
                state.Target = target;
                state.LastRun = frame;
                return true;
            }
            state.SkippedFrame = frame;
            return false;
        }

        /// <summary>If Update was skipped this frame and the item is still resting, its radar icon has not moved either.</summary>
        private static bool BeforeLateUpdate(GrabbableObject __instance)
        {
            return !IsResting(__instance)
                || __instance.rotateObject
                || !States.TryGetValue(__instance, out State state)
                || state.SkippedFrame != Time.frameCount;
        }

        private static bool IsResting(GrabbableObject item)
        {
            return item.reachedFloorTarget
                && item.hasHitGround
                && !item.isHeld
                && !item.isHeldByEnemy
                && !item.isBeingUsed
                && item.fallTime >= 1f
                && item.currentUseCooldown < 0f
                && item.parentObject is null;
        }
    }
}
