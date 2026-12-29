using System.Text;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SuperLiteLethal
{
    /// <summary>Shows a progress ring and each player's loading state in the bottom right corner while a planet loads.</summary>
    public sealed class LoadingDisplay : MonoBehaviour
    {
        private enum Stage
        {
            Hidden,
            Scene,
            Dungeon,
            Finished
        }

        private const float RefreshSeconds = 0.2f;
        private const float FinishedSeconds = 1.2f;
        private const float MaximumSeconds = 180f;
        private const float FillPerSecond = 0.8f;
        private const int MaximumNames = 8;

        private static Stage stage;
        private static AsyncOperation sceneOperation;
        private static float stageStart;
        private static float landingStart;
        private static float target;

        private readonly StringBuilder text = new StringBuilder(256);

        private GameObject canvasObject;
        private Image ring;
        private Image track;
        private TextMeshProUGUI percent;
        private TextMeshProUGUI players;
        private float shown;
        private int shownPercent;
        private float refreshTimer;

        public static void Patch(Harmony harmony)
        {
            harmony.Patch(AccessTools.DeclaredMethod(typeof(StartOfRound), "SceneManager_OnLoad"), postfix: new HarmonyMethod(typeof(LoadingDisplay), nameof(BeginScene)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(RoundManager), "InitializeRandomNumberGenerators"), postfix: new HarmonyMethod(typeof(LoadingDisplay), nameof(BeginDungeon)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(StartOfRound), "openingDoorsSequence"), postfix: new HarmonyMethod(typeof(LoadingDisplay), nameof(Finish)));
        }

        private static void BeginScene(string sceneName, AsyncOperation asyncOperation)
        {
            if (sceneName == "SampleSceneRelay" || sceneName == "MainMenu") return;
            sceneOperation = asyncOperation;
            target = 0f;
            landingStart = Time.realtimeSinceStartup;
            SetStage(Stage.Scene);
        }

        // When everyone has loaded the planet the host starts the dungeon generation, and this is called on every client.
        private static void BeginDungeon()
        {
            if (stage == Stage.Scene) SetStage(Stage.Dungeon);
        }

        private static void Finish()
        {
            if (stage != Stage.Hidden) SetStage(Stage.Finished);
        }

        private static void SetStage(Stage next)
        {
            stage = next;
            stageStart = Time.realtimeSinceStartup;
            if (next != Stage.Scene) sceneOperation = null;
        }

        private void Update()
        {
            if (stage == Stage.Hidden) return;
            float now = Time.realtimeSinceStartup;
            bool expired = now - landingStart > MaximumSeconds || (stage == Stage.Finished && now - stageStart > FinishedSeconds);
            if (expired || StartOfRound.Instance == null || RoundManager.Instance == null || HUDManager.Instance == null)
            {
                Hide();
                return;
            }
            if (canvasObject == null) Create();
            if (!canvasObject.activeSelf) Show();

            refreshTimer -= Time.unscaledDeltaTime;
            if (refreshTimer <= 0f)
            {
                refreshTimer = RefreshSeconds;
                Refresh();
            }
            // Do not jump after a long frame.
            shown = stage == Stage.Finished ? 1f : Mathf.MoveTowards(shown, target, FillPerSecond * Mathf.Min(Time.unscaledDeltaTime, 0.1f));
            ring.fillAmount = shown;
            int value = Mathf.FloorToInt(shown * 100f);
            if (value == shownPercent) return;
            shownPercent = value;
            percent.SetText("{0}%", value);
        }

        private void Hide()
        {
            stage = Stage.Hidden;
            sceneOperation = null;
            if (canvasObject != null) canvasObject.SetActive(false);
        }

        private void Show()
        {
            canvasObject.SetActive(true);
            shown = 0f;
            shownPercent = -1;
            refreshTimer = 0f;
            TMP_FontAsset font = HUDManager.Instance.weightCounter != null ? HUDManager.Instance.weightCounter.font : null;
            if (font != null)
            {
                percent.font = font;
                players.font = font;
            }
            Place();
        }

        private void Refresh()
        {
            StartOfRound round = StartOfRound.Instance;
            text.Clear();
            int total = 0;
            int finished = 0;
            int listed = 0;
            // List the players who are still loading first.
            for (int pass = 0; pass < 2; pass++)
            {
                foreach (PlayerControllerB player in round.allPlayerScripts)
                {
                    if (player == null || (!player.isPlayerControlled && !player.isPlayerDead)) continue;
                    bool done = IsDone(player);
                    if (pass == 0)
                    {
                        total++;
                        if (done) finished++;
                    }
                    if (done != (pass == 1) || listed >= MaximumNames) continue;
                    listed++;
                    AppendPlayer(player, done);
                }
            }
            if (total > listed) text.Append('+').Append(total - listed);
            players.SetText(text);
            target = Mathf.Max(target, Estimate(finished, total));
        }

        private void AppendPlayer(PlayerControllerB player, bool done)
        {
            text.Append(done ? "<alpha=#80>" : "<alpha=#FF>");
            text.Append((player.playerUsername ?? "").Replace("<", ""));
            text.Append(": ").Append(Describe(done)).Append('\n');
        }

        private string Describe(bool done)
        {
            if (done) return "Done";
            if (stage == Stage.Dungeon) return "Building dungeon";
            return "Loading";
        }

        private static bool IsDone(PlayerControllerB player)
        {
            if (stage == Stage.Finished) return true;
            StartOfRound round = StartOfRound.Instance;
            if (stage == Stage.Scene) return round.fullyLoadedPlayers.Contains(player.actualClientId);

            RoundManager manager = RoundManager.Instance;
            if (!manager.currentLevel.spawnEnemiesAndScrap) return true;
            if (player == GameNetworkManager.Instance.localPlayerController) return manager.dungeonCompletedGenerating;
            // Only the host is told that everyone has finished the dungeon.
            return manager.IsServer && (manager.dungeonFinishedGeneratingForAllPlayers || manager.playersFinishedGeneratingFloor.Contains(player.actualClientId));
        }

        private static float Estimate(int finished, int total)
        {
            if (stage == Stage.Scene)
            {
                bool loading = sceneOperation != null && !sceneOperation.isDone;
                return loading ? LoadingProgress.Scene(sceneOperation.progress) : LoadingProgress.WaitingForScene(finished, total);
            }

            RoundManager manager = RoundManager.Instance;
            if (!manager.currentLevel.spawnEnemiesAndScrap || manager.dungeonCompletedGenerating) return LoadingProgress.WaitingForDungeon(finished, total);
            return LoadingProgress.Dungeon(manager.dungeonGenerator != null ? (int)manager.dungeonGenerator.Generator.Status : 0);
        }

        private void Create()
        {
            canvasObject = LoadingUi.CreateCanvas("SuperLiteLethal Loading", transform, 999);
            LoadingUi.AddRing(canvasObject.transform, out track, out ring);
            percent = LoadingUi.AddText(canvasObject.transform, "Percent", TextAlignmentOptions.Center);
            players = LoadingUi.AddText(canvasObject.transform, "Players", TextAlignmentOptions.BottomRight);
            canvasObject.SetActive(false);
        }

        private void Place()
        {
            float size = Mathf.Max(72f, Screen.height / 9f);
            float margin = size * 0.25f;
            bool fpsBelow = Plugin.ShowFps.Value && Plugin.FpsCorner.Value == ScreenCorner.BottomRight;
            float bottom = fpsBelow ? margin + size * 0.35f : margin;
            var ringSize = new Vector2(size, size);
            Anchor(track.rectTransform, ringSize, margin, bottom);
            Anchor(ring.rectTransform, ringSize, margin, bottom);
            Anchor(percent.rectTransform, ringSize, margin, bottom);
            percent.fontSize = size * 0.24f;
            Anchor(players.rectTransform, new Vector2(Screen.width * 0.4f, size * 3f), margin * 1.6f + size, bottom);
            players.fontSize = size * 0.17f;
        }

        private static void Anchor(RectTransform rect, Vector2 size, float right, float bottom)
        {
            var corner = new Vector2(1f, 0f);
            rect.anchorMin = corner;
            rect.anchorMax = corner;
            rect.pivot = corner;
            rect.sizeDelta = size;
            rect.anchoredPosition = new Vector2(-right, bottom);
        }
    }
}
