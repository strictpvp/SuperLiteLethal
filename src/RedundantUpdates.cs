using System.Collections.Generic;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace SuperLiteLethal
{
    /// <summary>Reduces furniture positions, cursor tips and screen effects that are rewritten every frame with the same result.</summary>
    public static class RedundantUpdates
    {
        private const float SamePosition = 1e-8f;
        private const float SameRotation = 1e-10f;
        private const float SameStoragePosition = 1e-6f;
        private const float InvisibleWeight = 0.001f;

        private static TMP_Text tipLabel;
        private static string tipText;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(AutoParentToShip), "MoveToOffset"), prefix: new HarmonyMethod(typeof(RedundantUpdates), nameof(BeforeMoveToOffset)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(AutoParentToShip), "LateUpdate"), prefix: new HarmonyMethod(typeof(RedundantUpdates), nameof(BeforeFurniture)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(HUDManager), "SetScreenFilters"),
                prefix: new HarmonyMethod(typeof(RedundantUpdates), nameof(BeforeFilters)),
                postfix: new HarmonyMethod(typeof(RedundantUpdates), nameof(AfterFilters)));
            // Write early so that postfixes of other mods that change the text are applied last.
            harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerControllerB), "SetHoverTipAndCurrentInteractTrigger"),
                prefix: new HarmonyMethod(typeof(RedundantUpdates), nameof(BeforeHoverTip)),
                postfix: new HarmonyMethod(typeof(RedundantUpdates), nameof(AfterHoverTip)) { priority = Priority.First },
                transpiler: new HarmonyMethod(typeof(RedundantUpdates), nameof(BufferHoverTip)));
        }

        /// <summary>The game moves furniture to the ship's origin and back. Compute only the final position and move it only if it differs.</summary>
        private static bool BeforeMoveToOffset(AutoParentToShip __instance)
        {
            Transform ship = StartOfRound.Instance.elevatorTransform;
            Transform furniture = __instance.transform;
            Quaternion shipRotation = ship.rotation;
            Quaternion rotation = shipRotation * Quaternion.Euler(__instance.rotationOffset);
            Vector3 position = ship.position + shipRotation * __instance.positionOffset;
            if ((furniture.position - position).sqrMagnitude > SamePosition || !IsSameRotation(furniture.rotation, rotation)) furniture.SetPositionAndRotation(position, rotation);
            return false;
        }

        private static bool IsSameRotation(Quaternion a, Quaternion b)
        {
            // q and -q are the same rotation.
            float sign = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w < 0f ? -1f : 1f;
            float x = a.x - b.x * sign;
            float y = a.y - b.y * sign;
            float z = a.z - b.z * sign;
            float w = a.w - b.w * sign;
            return x * x + y * y + z * z + w * w <= SameRotation;
        }

        // Furniture in storage stays still at a place far from the ship.
        private static bool BeforeFurniture(AutoParentToShip __instance)
        {
            return !__instance.disableObject || (__instance.transform.position - new Vector3(800f, -100f, 0f)).sqrMagnitude > SameStoragePosition;
        }

        private static void BeforeFilters(HUDManager __instance, out Vector3 __state)
        {
            __state = new Vector3(__instance.insanityScreenFilter.weight, __instance.drunknessFilter.weight, __instance.poisonFilter.weight);
        }

        private static void AfterFilters(HUDManager __instance, Vector3 __state)
        {
            FinishFade(__instance.insanityScreenFilter, __state.x);
            FinishFade(__instance.drunknessFilter, __state.y);
            FinishFade(__instance.poisonFilter, __state.z);
        }

        /// <summary>Lerp takes tens of seconds to reach 0, so invisible effects stay enabled. Finish them, but only while they fade out.</summary>
        private static void FinishFade(Volume filter, float previousWeight)
        {
            float weight = filter.weight;
            if (weight > 0f && weight < InvisibleWeight && weight < previousWeight) filter.weight = 0f;
        }

        private static void BeforeHoverTip()
        {
            tipLabel = null;
        }

        private static void AfterHoverTip()
        {
            if (tipLabel == null) return;
            if (tipLabel.text != tipText) tipLabel.text = tipText;
            tipLabel = null;
        }

        public static string GetTip(TMP_Text label)
        {
            return ReferenceEquals(label, tipLabel) ? tipText : label.text;
        }

        public static void SetTip(TMP_Text label, string text)
        {
            tipLabel = label;
            tipText = text ?? "";
        }

        /// <summary>Writing [LMB] and then [E] in one frame rebuilds the text twice. Write only the last text.</summary>
        public static IEnumerable<CodeInstruction> BufferHoverTip(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo getTip = AccessTools.DeclaredMethod(typeof(RedundantUpdates), nameof(GetTip));
            MethodInfo setTip = AccessTools.DeclaredMethod(typeof(RedundantUpdates), nameof(SetTip));
            return CallReplacer.Replace(instructions, method =>
            {
                if (method.DeclaringType != typeof(TMP_Text)) return null;
                if (method.Name == "get_text") return getTip;
                return method.Name == "set_text" ? setTip : null;
            });
        }
    }
}
