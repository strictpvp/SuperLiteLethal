using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace SuperLiteLethal
{
    [BepInPlugin(Guid, "SuperLiteLethal", "0.19.0")]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Guid = "me.strictpvp.superlitelethal";

        internal static ManualLogSource Log { get; private set; }
        internal static ConfigEntry<bool> LimitPhysicsCatchUp { get; private set; }
        internal static ConfigEntry<bool> ShowFps { get; private set; }
        internal static ConfigEntry<ScreenCorner> FpsCorner { get; private set; }

        private void Awake()
        {
            Log = Logger;
            ConfigEntry<bool> skipEmptySlots = Config.Bind("CPU", "SkipEmptyPlayerSlots", true, "사람이 없는 플레이어 자리의 매 프레임 계산을 건너뛴다");
            ConfigEntry<bool> stripLogs = Config.Bind("CPU", "StripDebugLogs", true, "자주 도는 코드의 디버그 로그를 문자열 조립까지 제거한다");
            ConfigEntry<bool> hideLogs = Config.Bind("CPU", "HideDebugLogs", true, "나머지 디버그 로그를 기록하지 않는다. 경고와 오류는 남긴다");
            ConfigEntry<bool> restingItems = Config.Bind("CPU", "RestingItems", true, "바닥에 놓인 아이템의 매 프레임 계산을 줄인다");
            ConfigEntry<bool> idleObjects = Config.Bind("CPU", "IdleWorldObjects", true, "재생하지 않는 소리, 열린 문, 스캔 UI의 반복 계산을 줄인다");
            ConfigEntry<bool> cacheSearches = Config.Bind("CPU", "CacheSceneSearches", true, "장면 전체에서 오브젝트를 찾는 코드가 이전 결과를 다시 쓰게 한다");
            ConfigEntry<bool> repeatedWork = Config.Bind("CPU", "FixRepeatedWork", true, "지도 화면의 길 계산, 출입구 검색, 풀숲 재질 복사가 매 프레임 반복되지 않게 한다");
            ConfigEntry<bool> redundantUpdates = Config.Bind("CPU", "SkipRedundantUpdates", true, "멈춰 있는 배 안 가구, 조준 안내 문구, 이미 사라진 화면 효과를 매 프레임 다시 계산하지 않는다");
            ConfigEntry<bool> nodeSorting = Config.Bind("CPU", "FasterNodeSorting", true, "적이 길을 고를 때 노드 위치를 한 번씩만 읽어 정렬한다. 주로 호스트에 효과가 있다");
            LimitPhysicsCatchUp = Config.Bind("CPU", "LimitPhysicsCatchUp", true, "멈칫한 다음 프레임에 밀린 물리 계산이 몰리지 않게 한 번에 최대 0.1초만 따라잡는다. 10 FPS 아래에서는 게임이 그만큼 느리게 흐른다");
            ConfigEntry<bool> quickStart = Config.Bind("Startup", "SkipLaunchScreen", true, "실행 모드 창 대신 로딩 화면을 띄우고 온라인으로 바로 메인 화면에 간다. LAN으로 하려면 끈다");
            ConfigEntry<bool> quickExit = Config.Bind("Startup", "QuickExit", true, "게임을 끌 때 저장이 끝나면 메모리 정리를 기다리지 않고 바로 닫는다");
            ConfigEntry<bool> loadingDisplay = Config.Bind("HUD", "ShowLoadingProgress", true, "행성을 불러올 때 오른쪽 아래에 진행률과 플레이어별 로딩 상태를 띄운다. 진행률은 어림값이다");
            ConfigEntry<bool> shadowReuse = Config.Bind("Experimental", "ReuseShadows", false, "실험용. 던전 조명의 벽과 바닥 그림자를 저장해 두고 움직이는 것의 그림자만 매 프레임 그린다. 그림자가 이상하면 끈다");
            ConfigEntry<bool> emptyPasses = Config.Bind("GPU", "SkipEmptyPasses", true, "보이는 데칼, 섀도마스크, 저해상도 투명 물체가 없으면 그 버퍼를 만들고 읽는 단계를 뺀다");
            ConfigEntry<bool> flatCameras = Config.Bind("GPU", "SimplifyFlatCameras", true, "HUD나 지도처럼 3D 물체가 없는 카메라가 3D용 렌더링 단계를 건너뛰게 한다. HUD가 이상하면 끈다");
            ConfigEntry<bool> unusedPasses = Config.Bind("GPU", "SkipUnusedPasses", true, "화면에 쓰이지 않는 렌더링 단계(모션 벡터, 피부 산란 버퍼)를 끈다. 쓰이는 상황이면 자동으로 다시 켠다");

            ConfigEntry<bool> fasterLoading = Config.Bind("Loading", "FasterLoading", true, "로딩 중에 프레임마다 더 많은 작업을 해서 배와 행성을 빨리 불러온다. 로딩 중 화면은 더 끊길 수 있다");
            ShowFps = Config.Bind("HUD", "ShowFps", true, "화면 구석에 FPS를 띄운다. 게임 중에 바꿔도 바로 적용된다");
            FpsCorner = Config.Bind("HUD", "FpsCorner", ScreenCorner.TopRight, "FPS를 띄울 위치");

            var harmony = new Harmony(Guid);
            if (skipEmptySlots.Value) TryPatch("SkipEmptyPlayerSlots", () => EmptyPlayerSlots.Patch(harmony));
            if (stripLogs.Value) TryPatch("StripDebugLogs", () => DebugLogStripper.Patch(harmony, typeof(PumaAI), typeof(StingrayAI)));
            if (stripLogs.Value) TryPatch("StripRepeatedLogs", () => DebugLogStripper.PatchRepeatedMethods(harmony));
            if (cacheSearches.Value) TryPatch("CacheSceneSearches", () => SceneSearchCache.Patch(harmony));
            if (repeatedWork.Value) TryPatch("FixRepeatedWork", () => RepeatedWork.Patch(harmony));
            if (restingItems.Value) TryPatch("RestingItems", () => RestingItems.Patch(harmony));
            if (redundantUpdates.Value) TryPatch("SkipRedundantUpdates", () => RedundantUpdates.Patch(harmony));
            if (nodeSorting.Value) TryPatch("FasterNodeSorting", () => NodeSorting.Patch(harmony));
            if (idleObjects.Value) TryPatch("IdleWorldObjects", () => IdleWorldObjects.Patch(harmony));
            if (quickExit.Value) TryPatch("QuickExit", () => QuickExit.Patch(harmony));
            if (emptyPasses.Value) TryPatch("SkipEmptyPasses", () => EmptyPasses.Patch(harmony));
            if (flatCameras.Value) TryPatch("SimplifyFlatCameras", () => FlatCameras.Patch(harmony));
            if (hideLogs.Value) Debug.unityLogger.filterLogType = LogType.Warning;

            // 게임이 BepInEx 오브젝트를 지워도 살아남도록 별도 오브젝트를 쓴다.
            var host = new GameObject("SuperLiteLethal") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            host.AddComponent<FrameRate>();
            host.AddComponent<FpsDisplay>();
            if (quickStart.Value)
            {
                TryPatch("SkipLaunchScreen", () =>
                {
                    QuickStart.Patch(harmony);
                    host.AddComponent<StartupScreen>();
                });
            }
            if (fasterLoading.Value)
            {
                TryPatch("FasterLoading", () => FasterLoading.Patch(harmony));
                host.AddComponent<FasterLoading>();
            }
            if (unusedPasses.Value) host.AddComponent<UnusedPasses>();
            if (loadingDisplay.Value)
            {
                TryPatch("ShowLoadingProgress", () => LoadingDisplay.Patch(harmony));
                host.AddComponent<LoadingDisplay>();
            }
            if (shadowReuse.Value)
            {
                TryPatch("ReuseShadows", () => ShadowReuse.Patch(harmony));
                host.AddComponent<ShadowReuse>();
            }
            Log.LogInfo("Loaded");
        }

        private static void TryPatch(string name, Action patch)
        {
            try
            {
                patch();
            }
            catch (Exception e)
            {
                Log.LogError($"{name} is disabled because patching failed: {e}");
            }
        }
    }
}
