using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SuperLiteLethal
{
    /// <summary>Lets code that searches the whole scene every frame or AI interval reuse the previous result.</summary>
    public static class SceneSearchCache
    {
        /// <summary>Time before searching again when the object was not found.</summary>
        private const float RetrySeconds = 0.5f;

        private static class Cache<T> where T : Component
        {
            public static T Found;
            public static float NextSearch;

            static Cache()
            {
                Forget += () =>
                {
                    Found = null;
                    NextSearch = 0f;
                };
            }
        }

        private static event Action Forget;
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
            harmony.Patch(AccessTools.DeclaredMethod(typeof(MaskedPlayerEnemy), "DoAIInterval"), transpiler: transpiler);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(VehicleController), "FixedUpdate"), transpiler: transpiler);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(RoundManager), "FindMainEntrancePosition"),
                prefix: new HarmonyMethod(typeof(SceneSearchCache), nameof(BeforePosition)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(RoundManager), "FindMainEntranceScript"),
                prefix: new HarmonyMethod(typeof(SceneSearchCache), nameof(BeforeFindMainEntrance)),
                postfix: new HarmonyMethod(typeof(SceneSearchCache), nameof(AfterFindMainEntrance)));

            // A new object must be found right away, as in the original search.
            var appeared = new HarmonyMethod(typeof(SceneSearchCache), nameof(ForgetAll));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(VehicleController), "Awake"), prefix: appeared);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(MineshaftElevatorController), "OnEnable"), prefix: appeared);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ItemDropship), "Start"), prefix: appeared);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(DepositItemsDesk), "Start"), prefix: appeared);
            harmony.Patch(AccessTools.DeclaredMethod(typeof(EntranceTeleport), "Awake"), prefix: appeared);
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (_, _) => ForgetAll();
        }

        private static void ForgetAll()
        {
            outsideEntrance = null;
            insideEntrance = null;
            Forget?.Invoke();
        }

        public static T Find<T>() where T : Component
        {
            T found = Cache<T>.Found;
            // Like the original search, treat inactive objects as missing.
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

        // Both game searches use the same ID and direction. Keep reading the live transform.
        private static bool BeforePosition(bool __0, bool __1, ref Vector3 __result)
        {
            EntranceTeleport entrance = __1 ? outsideEntrance : insideEntrance;
            if (!IsMainEntrance(entrance, __1))
            {
                // During generation the script search may return a different door as a fallback.
                if (StartOfRound.Instance == null || !StartOfRound.Instance.shipHasLanded) return true;
                entrance = RoundManager.FindMainEntranceScript(__1);
                if (!IsMainEntrance(entrance, __1)) return true;
            }
            Transform point = __0 ? entrance.entrancePoint : entrance.transform;
            if (point == null) return true;
            __result = point.position;
            return false;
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
            // Do not store the other door that is returned as a fallback.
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
