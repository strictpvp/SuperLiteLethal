using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SuperLiteLethal
{
    /// <summary>매 프레임이나 AI 주기마다 장면 전체에서 오브젝트를 찾는 코드가 이전 결과를 다시 쓰게 한다.</summary>
    public static class SceneSearchCache
    {
        /// <summary>찾는 오브젝트가 없을 때 다시 찾기까지의 시간.</summary>
        private const float RetrySeconds = 0.5f;

        private static class Cache<T> where T : Component
        {
            public static T Found;
            public static float NextSearch;
        }

        private static EntranceTeleport outsideEntrance;
        private static EntranceTeleport insideEntrance;

        public static void Patch(Harmony harmony)
        {
            var transpiler = new HarmonyMethod(typeof(SceneSearchCache), nameof(CacheSearches)) { priority = Priority.Last };
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ClipboardItem), "Update"), transpiler: transpiler);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(RagdollGrabbableObject), "Update"), transpiler: transpiler);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(BushWolfEnemy), "Update"), transpiler: transpiler);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(GiantKiwiAI), "AttackIfThreatened"), transpiler: transpiler);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(GiantKiwiAI), "CheckLOSForCreatures"), transpiler: transpiler);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(GiantKiwiAI), "IsEggInsideClosedTruck"), transpiler: transpiler);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ManualCameraRenderer), "SetLineToExitFromRadarTarget"), transpiler: transpiler);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(RoundManager), "FindMainEntranceScript"),
                prefix: new HarmonyMethod(typeof(SceneSearchCache), nameof(BeforeFindMainEntrance)),
                postfix: new HarmonyMethod(typeof(SceneSearchCache), nameof(AfterFindMainEntrance)));
        }

        public static T Find<T>() where T : Component
        {
            T found = Cache<T>.Found;
            // 원래 검색처럼 꺼져 있는 오브젝트는 없는 것으로 본다.
            if (found != null && found.gameObject.activeInHierarchy) return found;
            float now = Time.realtimeSinceStartup;
            if (now < Cache<T>.NextSearch) return null;
            found = Object.FindObjectOfType<T>();
            Cache<T>.Found = found;
            Cache<T>.NextSearch = found == null ? now + RetrySeconds : 0f;
            return found;
        }

        public static IEnumerable<CodeInstruction> CacheSearches(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo find = AccessTools.DeclaredMethod(typeof(SceneSearchCache), nameof(Find));
            return CallReplacer.Replace(instructions, method =>
            {
                if (method.DeclaringType != typeof(Object) || method.Name != nameof(Object.FindObjectOfType)) return null;
                if (!method.IsGenericMethod || method.GetParameters().Length != 0) return null;
                Type type = method.GetGenericArguments()[0];
                return typeof(Component).IsAssignableFrom(type) ? find.MakeGenericMethod(type) : null;
            });
        }

        private static bool BeforeFindMainEntrance(bool getOutsideEntrance, ref EntranceTeleport __result)
        {
            EntranceTeleport cached = getOutsideEntrance ? outsideEntrance : insideEntrance;
            if (!IsMainEntrance(cached, getOutsideEntrance)) return true;
            __result = cached;
            return false;
        }

        private static void AfterFindMainEntrance(bool getOutsideEntrance, EntranceTeleport __result)
        {
            // 못 찾았을 때 대신 돌려주는 다른 문은 저장하지 않는다.
            if (!IsMainEntrance(__result, getOutsideEntrance)) return;
            if (getOutsideEntrance) outsideEntrance = __result;
            else insideEntrance = __result;
        }

        private static bool IsMainEntrance(EntranceTeleport entrance, bool outside)
        {
            return entrance != null && entrance.gameObject.activeInHierarchy && entrance.entranceId == 0 && entrance.isEntranceToBuilding == outside;
        }
    }
}
