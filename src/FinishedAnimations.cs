using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    /// <summary>
    /// Unity keeps computing an animation after it has ended, so every lamp, door, vent and hidden HUD message costs time in every frame.
    /// Such an animator is turned off once its motion is over, and turned on again right before code gives it a new command.
    /// </summary>
    public sealed class FinishedAnimations : MonoBehaviour
    {
        /// <summary>
        /// Controllers of the base game in which a finished motion only changes when code sets a parameter, and which only animate their own parts.
        /// Enemies, players and controllers of other mods are left alone. LEDHangingLight, MineshaftSpotlight and LeverSwitch are missing on purpose:
        /// they react at a fixed point of a running loop, so stopping the loop would change when they react.
        /// </summary>
        private static readonly HashSet<string> controllers = new HashSet<string>
        {
            "HangingLight", "MansionWallLamp", "light supports",
            "SteelDoorAnim", "DoorMesh", "DoorLeft", "MineDoorMesh", "BigDoor", "GarageDoor", "storage door",
            "EntranceVisualDoorsContainer", "ManorEntranceTeleVisualDoorsContainer",
            "VentEntrance", "SteamValve", "PowerBox", "BreakerSwitch1", "Cube_000", "Cube_002", "ButtonLights", "ShipFixtures",
            "HangarDoorLever", "ChargeStation", "ItemShip", "ScanSphere", "CameraGreenTransition",
            "ScrapItemInfo", "SystemNotificationText", "SavingIcon", "ProfitQuotaMet", "SignalAnimContainer", "RadiationIncrease", "ShipAlarmHorn", "DialogueBox",
            "Image 1", "AdContainer", "GameOverScreen", "DeathScreens", "BlackCover", "LevelUp", "RewardsScreen (1)", "Weight (1)"
        };

        /// <summary>The latest moment at which one of the game's motions moves on by itself is 2 times its length.</summary>
        private const float FinishedTime = 3f;

        /// <summary>A new command needs a frame to take effect.</summary>
        private const int QuietFrames = 5;

        private const int ChecksPerFrame = 8;
        private const float SearchSeconds = 5f;

        public static bool Enabled = true;

        /// <summary>Tracked animators and the frame of their last command.</summary>
        private static readonly Dictionary<Animator, int> commands = new Dictionary<Animator, int>();
        private static readonly Dictionary<Animator, GameObject> sleeping = new Dictionary<Animator, GameObject>();
        private static readonly List<Animator> tracked = new List<Animator>();
        private static readonly List<Animator> woken = new List<Animator>();

        private float searchTimer;
        private int next;

        public static int SleepingCount => sleeping.Count;

        public static void Patch(Harmony harmony)
        {
            var wake = new HarmonyMethod(typeof(FinishedAnimations), nameof(BeforeCommand));
            foreach (MethodInfo method in typeof(Animator).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (IsCommand(method.Name) && method.GetMethodBody() != null) harmony.Patch(method, prefix: wake);
            }
        }

        private static bool IsCommand(string name)
        {
            switch (name)
            {
                case "SetBool":
                case "SetTrigger":
                case "ResetTrigger":
                case "SetFloat":
                case "SetInteger":
                case "Play":
                case "PlayInFixedTime":
                case "CrossFade":
                case "CrossFadeInFixedTime":
                case "Rebind":
                    return true;
                default:
                    return false;
            }
        }

        private static void BeforeCommand(Animator __instance)
        {
            if (commands.Count == 0 || !commands.ContainsKey(__instance)) return;
            commands[__instance] = Time.frameCount;
            if (sleeping.Remove(__instance)) __instance.enabled = true;
        }

        private void OnDisable()
        {
            WakeAll();
        }

        private void LateUpdate()
        {
            if (!Enabled)
            {
                if (sleeping.Count > 0) WakeAll();
                return;
            }
            WakeHidden();
            searchTimer -= Time.unscaledDeltaTime;
            if (searchTimer <= 0f)
            {
                searchTimer = SearchSeconds;
                Search();
            }
            // Nothing moves while time stands still, so it cannot be told whether a motion is over.
            if (Time.deltaTime <= 0f) return;
            for (int i = 0; i < ChecksPerFrame && i < tracked.Count; i++)
            {
                if (next >= tracked.Count) next = 0;
                Animator animator = tracked[next++];
                if (animator == null || !IsFinished(animator)) continue;
                animator.enabled = false;
                sleeping[animator] = animator.gameObject;
            }
        }

        /// <summary>An object that is turned off and on starts its animations over, which needs the animator to be on.</summary>
        private static void WakeHidden()
        {
            woken.Clear();
            foreach (var pair in sleeping)
            {
                Animator animator = pair.Key;
                if (animator == null || animator.enabled || !pair.Value.activeInHierarchy) woken.Add(animator);
            }
            foreach (Animator animator in woken)
            {
                sleeping.Remove(animator);
                if (animator != null) animator.enabled = true;
            }
        }

        private static void WakeAll()
        {
            foreach (Animator animator in sleeping.Keys)
            {
                if (animator != null) animator.enabled = true;
            }
            sleeping.Clear();
        }

        private static void Search()
        {
            tracked.RemoveAll(animator => animator == null);
            if (commands.Count > tracked.Count)
            {
                woken.Clear();
                foreach (Animator animator in commands.Keys)
                {
                    if (animator == null) woken.Add(animator);
                }
                foreach (Animator animator in woken) commands.Remove(animator);
            }
            // A controller can drive many props. Read its name once per search so renames remain visible.
            var matches = new Dictionary<RuntimeAnimatorController, bool>();
            foreach (Animator animator in FindObjectsByType<Animator>(FindObjectsSortMode.None))
            {
                if (commands.ContainsKey(animator) || !animator.enabled) continue;
                RuntimeAnimatorController controller = animator.runtimeAnimatorController;
                if (controller == null) continue;
                if (!matches.TryGetValue(controller, out bool supported))
                {
                    supported = controllers.Contains(controller.name);
                    matches.Add(controller, supported);
                }
                if (!supported) continue;
                commands.Add(animator, Time.frameCount);
                tracked.Add(animator);
            }
        }

        private static bool IsFinished(Animator animator)
        {
            if (!animator.isActiveAndEnabled || Time.frameCount - commands[animator] < QuietFrames) return false;
            if (!animator.isInitialized || animator.cullingMode != AnimatorCullingMode.AlwaysAnimate || animator.updateMode != AnimatorUpdateMode.Normal || animator.speed <= 0f) return false;
            for (int layer = 0, count = animator.layerCount; layer < count; layer++)
            {
                if (animator.IsInTransition(layer)) return false;
                AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(layer);
                if (state.normalizedTime < FinishedTime) return false;
                if (state.loop && animator.GetCurrentAnimatorClipInfoCount(layer) > 0) return false;
            }
            return true;
        }
    }
}
