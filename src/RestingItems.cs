using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>
    /// 바닥에 놓인 아이템은 매 프레임 같은 위치를 다시 쓴다. 위치가 그대로면 몇 프레임에 한 번만 갱신한다.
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

        /// <summary>같은 프레임의 Update를 건너뛰었고 여전히 놓여 있으면 레이더 아이콘도 그대로다.</summary>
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
