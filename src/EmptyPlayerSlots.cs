using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Animations.Rigging;

namespace SuperLiteLethal
{
    /// <summary>
    /// 게임은 접속자가 없는 플레이어 자리도 매 프레임 전부 갱신한다. MoreCompany로 자리를 50개로 늘리면
    /// 혼자 있어도 49명분을 계산하므로, 비어 있는 자리는 사람이 들어올 때까지 재운다.
    /// </summary>
    public static class EmptyPlayerSlots
    {
        /// <summary>퇴장 직후의 위치 이동과 정리가 끝나도록 기다리는 시간.</summary>
        private const float SettleSeconds = 3f;

        private sealed class Slot
        {
            public float EmptySince = -1f;
            public bool Asleep;
            public AnimatorCullingMode OriginalCulling;
            public RigBuilder[] Rigs;
        }

        private static readonly Dictionary<PlayerControllerB, Slot> Slots = new Dictionary<PlayerControllerB, Slot>();
        private static readonly HashSet<RigBuilder> SleepingRigs = new HashSet<RigBuilder>();

        public static int SleepingCount { get; private set; }

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerControllerB), "Update"), prefix: new HarmonyMethod(typeof(EmptyPlayerSlots), nameof(BeforeUpdate)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerControllerB), "LateUpdate"), prefix: new HarmonyMethod(typeof(EmptyPlayerSlots), nameof(BeforeLateUpdate)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(RigBuilder), "Update"), prefix: new HarmonyMethod(typeof(EmptyPlayerSlots), nameof(BeforeRigUpdate)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(StartOfRound), "Awake"), prefix: new HarmonyMethod(typeof(EmptyPlayerSlots), nameof(Clear)));
        }

        private static void Clear()
        {
            Slots.Clear();
            SleepingRigs.Clear();
            SleepingCount = 0;
        }

        [HarmonyPriority(Priority.First)]
        private static bool BeforeUpdate(PlayerControllerB __instance)
        {
            if (!Slots.TryGetValue(__instance, out Slot slot))
            {
                slot = new Slot();
                Slots.Add(__instance, slot);
            }

            if (!IsEmpty(__instance))
            {
                slot.EmptySince = -1f;
                if (slot.Asleep) Wake(__instance, slot);
                return true;
            }
            if (slot.Asleep) return false;

            float now = Time.realtimeSinceStartup;
            if (slot.EmptySince < 0f) slot.EmptySince = now;
            if (now - slot.EmptySince < SettleSeconds) return true;
            Sleep(__instance, slot);
            return false;
        }

        [HarmonyPriority(Priority.First)]
        private static bool BeforeLateUpdate(PlayerControllerB __instance)
        {
            return !Slots.TryGetValue(__instance, out Slot slot) || !slot.Asleep || !IsEmpty(__instance);
        }

        private static bool BeforeRigUpdate(RigBuilder __instance)
        {
            return SleepingRigs.Count == 0 || !SleepingRigs.Contains(__instance);
        }

        private static bool IsEmpty(PlayerControllerB player)
        {
            if (player.isPlayerControlled || player.isPlayerDead || player.isTestingPlayer) return false;
            // 이전 사람의 상태 이상이 남아 있으면 게임이 0으로 되돌릴 때까지 둔다.
            if (player.sinkingValue > 0f || player.isUnderwater || player.drunkness > 0f || player.poison > 0f) return false;
            PlayerControllerB local = GameNetworkManager.Instance == null ? null : GameNetworkManager.Instance.localPlayerController;
            return local != null && local != player;
        }

        private static void Sleep(PlayerControllerB player, Slot slot)
        {
            slot.Asleep = true;
            SleepingCount++;
            slot.Rigs = player.GetComponentsInChildren<RigBuilder>(true);
            SleepingRigs.UnionWith(slot.Rigs);
            Animator animator = player.playerBodyAnimator;
            if (animator == null) return;
            // 애니메이터를 끄면 리깅 그래프가 끊길 수 있어, 안 보일 때만 멈추는 컬링을 쓴다.
            slot.OriginalCulling = animator.cullingMode;
            animator.cullingMode = AnimatorCullingMode.CullCompletely;
        }

        private static void Wake(PlayerControllerB player, Slot slot)
        {
            slot.Asleep = false;
            SleepingCount--;
            SleepingRigs.ExceptWith(slot.Rigs);
            if (player.playerBodyAnimator != null) player.playerBodyAnimator.cullingMode = slot.OriginalCulling;
        }
    }
}
