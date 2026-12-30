using System.Collections.Generic;
using GameNetcodeStuff;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Animations.Rigging;

namespace SuperLiteLethal
{
    /// <summary>
    /// The game updates every player slot each frame, even without a player in it. When MoreCompany raises the slots to 50,
    /// 49 of them are computed while playing alone, so empty slots sleep until somebody joins.
    /// </summary>
    public static class EmptyPlayerSlots
    {
        /// <summary>Time left after a player leaves for the game to move and clean up the slot.</summary>
        private const float SettleSeconds = 3f;

        private sealed class Slot
        {
            public float EmptySince = -1f;
            public bool Asleep;
            public RigBuilder[] Rigs;

            /// <summary>Everything that was changed for the sleep, to undo exactly that.</summary>
            public readonly List<KeyValuePair<Animator, AnimatorCullingMode>> Animators = new List<KeyValuePair<Animator, AnimatorCullingMode>>();
            public readonly List<Behaviour> Paused = new List<Behaviour>();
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
            // If a status effect of the previous player remains, wait until the game has brought it back to 0.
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
            // Disabling an animator can break the rigging graph, so use culling that stops it only while it is not visible.
            foreach (Animator animator in player.GetComponentsInChildren<Animator>(true))
            {
                slot.Animators.Add(new KeyValuePair<Animator, AnimatorCullingMode>(animator, animator.cullingMode));
                animator.cullingMode = AnimatorCullingMode.CullCompletely;
            }
            // Both only have an Update. It muffles sounds that nobody makes here, or looks for a change of scene that players never go through.
            Pause(slot, player.GetComponentsInChildren<OccludeAudio>(true));
            Pause(slot, player.GetComponentsInChildren<NetworkObject>(true));
        }

        private static void Pause(Slot slot, Behaviour[] behaviours)
        {
            foreach (Behaviour behaviour in behaviours)
            {
                if (!behaviour.enabled) continue;
                behaviour.enabled = false;
                slot.Paused.Add(behaviour);
            }
        }

        private static void Wake(PlayerControllerB player, Slot slot)
        {
            slot.Asleep = false;
            SleepingCount--;
            SleepingRigs.ExceptWith(slot.Rigs);
            foreach (KeyValuePair<Animator, AnimatorCullingMode> entry in slot.Animators)
            {
                if (entry.Key != null) entry.Key.cullingMode = entry.Value;
            }
            foreach (Behaviour behaviour in slot.Paused)
            {
                if (behaviour != null) behaviour.enabled = true;
            }
            slot.Animators.Clear();
            slot.Paused.Clear();
        }
    }
}
