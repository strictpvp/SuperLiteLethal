using System.Collections.Generic;
using System.Reflection;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace SuperLiteLethal
{
    /// <summary>결과가 같은데도 매 프레임 다시 쓰는 가구 위치, 조준 안내 문구, 화면 효과를 줄인다.</summary>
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
            // 문구를 바꾸는 다른 모드의 postfix가 마지막에 적용되도록 먼저 쓴다.
            harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerControllerB), "SetHoverTipAndCurrentInteractTrigger"),
                prefix: new HarmonyMethod(typeof(RedundantUpdates), nameof(BeforeHoverTip)),
                postfix: new HarmonyMethod(typeof(RedundantUpdates), nameof(AfterHoverTip)) { priority = Priority.First },
                transpiler: new HarmonyMethod(typeof(RedundantUpdates), nameof(BufferHoverTip)));
        }

        /// <summary>게임은 가구를 배의 기준점으로 옮겼다가 제자리로 되돌린다. 최종 위치만 계산해 다를 때만 옮긴다.</summary>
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
            // q와 -q는 같은 회전이다.
            float sign = a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w < 0f ? -1f : 1f;
            float x = a.x - b.x * sign;
            float y = a.y - b.y * sign;
            float z = a.z - b.z * sign;
            float w = a.w - b.w * sign;
            return x * x + y * y + z * z + w * w <= SameRotation;
        }

        // 창고에 넣은 가구는 배에서 먼 곳에 멈춰 있다.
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

        /// <summary>Lerp로는 0에 닿는 데 수십 초가 걸려 보이지 않는 효과가 계속 켜져 있다. 사라지는 중일 때만 끝낸다.</summary>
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

        /// <summary>한 프레임에 [LMB]를 썼다가 [E]로 바꾸면 글자를 두 번 새로 그린다. 마지막 문구만 쓰게 한다.</summary>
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
