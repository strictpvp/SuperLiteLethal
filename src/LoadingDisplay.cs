using System.Text;
using GameNetcodeStuff;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SuperLiteLethal
{
    /// <summary>행성을 불러오는 동안 오른쪽 아래에 원형 진행률과 플레이어별 로딩 상태를 띄운다.</summary>
    public sealed class LoadingDisplay : MonoBehaviour
    {
        private enum Stage
        {
            Hidden,
            Scene,
            Dungeon,
            Finished
        }

        private const int RingPixels = 256;
        private const float RingThickness = 0.16f;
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
        private bool korean;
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

        // 모두가 행성을 불러오면 호스트가 던전 생성을 시작시키고, 그때 모든 클라이언트에서 불린다.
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
            // 길게 멈춘 프레임 다음에도 한 번에 튀지 않게 한다.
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
            // 한글 글꼴 모드가 없으면 네모로 나오므로 영어로 쓴다.
            korean = players.font != null && players.font.HasCharacter('로', true, true) && players.font.HasCharacter('딩', true, true);
            Place();
        }

        private void Refresh()
        {
            StartOfRound round = StartOfRound.Instance;
            text.Clear();
            int total = 0;
            int finished = 0;
            int listed = 0;
            // 아직 불러오는 사람을 먼저 보여 준다.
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
            if (done) return korean ? "완료" : "Done";
            if (stage == Stage.Dungeon) return korean ? "던전 만드는 중" : "Building dungeon";
            return korean ? "로딩 중" : "Loading";
        }

        private static bool IsDone(PlayerControllerB player)
        {
            if (stage == Stage.Finished) return true;
            StartOfRound round = StartOfRound.Instance;
            if (stage == Stage.Scene) return round.fullyLoadedPlayers.Contains(player.actualClientId);

            RoundManager manager = RoundManager.Instance;
            if (!manager.currentLevel.spawnEnemiesAndScrap) return true;
            if (player == GameNetworkManager.Instance.localPlayerController) return manager.dungeonCompletedGenerating;
            // 던전을 다 만들었다는 신호는 호스트만 받는다.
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
            canvasObject = new GameObject("SuperLiteLethal Loading");
            canvasObject.transform.SetParent(transform, false);
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 999;

            Sprite sprite = CreateRing();
            track = AddRing("Track", sprite, HudOrange(0.18f));
            ring = AddRing("Ring", sprite, HudOrange(0.95f));
            ring.type = Image.Type.Filled;
            ring.fillMethod = Image.FillMethod.Radial360;
            ring.fillOrigin = (int)Image.Origin360.Top;
            ring.fillClockwise = true;
            percent = AddText("Percent", TextAlignmentOptions.Center);
            players = AddText("Players", TextAlignmentOptions.BottomRight);
            canvasObject.SetActive(false);
        }

        private Image AddRing(string objectName, Sprite sprite, Color color)
        {
            var child = new GameObject(objectName);
            child.transform.SetParent(canvasObject.transform, false);
            Image image = child.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private TextMeshProUGUI AddText(string objectName, TextAlignmentOptions alignment)
        {
            var child = new GameObject(objectName);
            child.transform.SetParent(canvasObject.transform, false);
            TextMeshProUGUI label = child.AddComponent<TextMeshProUGUI>();
            label.color = HudOrange(0.95f);
            label.raycastTarget = false;
            label.enableWordWrapping = false;
            label.alignment = alignment;
            return label;
        }

        private static Color HudOrange(float alpha)
        {
            return new Color(1f, 0.42f, 0.05f, alpha);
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

        private static Sprite CreateRing()
        {
            var pixels = new Color32[RingPixels * RingPixels];
            float center = (RingPixels - 1) / 2f;
            float outer = RingPixels / 2f - 1f;
            float inner = outer * (1f - RingThickness);
            for (int y = 0; y < RingPixels; y++)
            {
                for (int x = 0; x < RingPixels; x++)
                {
                    float distance = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                    float alpha = Mathf.Clamp01(outer - distance) * Mathf.Clamp01(distance - inner);
                    pixels[y * RingPixels + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            // LethalSponge의 메모리 정리에 지워지지 않게 한다.
            var texture = new Texture2D(RingPixels, RingPixels, TextureFormat.RGBA32, false) { name = "SuperLiteLethal Ring", hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, RingPixels, RingPixels), new Vector2(0.5f, 0.5f));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}
