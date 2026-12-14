using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Valve.VR;
using Valve.VR.InteractionSystem;

public class BowlingUIState : MonoBehaviour
{
    private const string ScorePanelPath = "Canvas_Far/ScorePanel";
    private const string StartPanelPath = "Canvas_Near/StartPanel";
    private const string FinalPanelPath = "Canvas_Near/FinalPanel";

    [SerializeField] private BowlingReset bowlingReset;

    private BowlingGameManager gameManager;
    private GameObject near;
    private GameObject far;
    private GameObject startPanel;
    private GameObject finalPanel;
    private Camera eventCam;
    private Button[] menuButtons;
    private TMP_Text totalScoreText;
    private TMP_Text pinsText;
    private TMP_Text finalScoreText;
    private TMP_Text finalActionAverage;
    private sealed class ScoreboardView
    {
        public readonly TMP_Text[] FirstShots = new TMP_Text[BowlingGameManager.RoundCount];
        public readonly TMP_Text[] SecondShots = new TMP_Text[BowlingGameManager.RoundCount];
        public readonly TMP_Text[] Totals = new TMP_Text[BowlingGameManager.RoundCount];
        public readonly GameObject[] Highlights = new GameObject[BowlingGameManager.RoundCount];
        public readonly TMP_Text[,] ActionShots = new TMP_Text[BowlingGameManager.RoundCount, 2];
        public TMP_Text ActionAverage;
    }

    private readonly List<ScoreboardView> scoreboards = new List<ScoreboardView>();
    private LineRenderer leftMenuRay;
    private LineRenderer rightMenuRay;
    private Material menuRayMaterial;
    private bool laneMode;
    private bool showingFinal;
    private BowlingLane offeredLane;

    private const float MenuScale = .0017f;
    private const float FrontScoreScale = .0013f;
    private const float SideScoreScale = .00195f;
    private const float WallClearance = .035f;

    public void EnableLaneMode() => laneMode = true;

    public void SetLanePresence(BowlingLane lane, bool inside)
    {
        if (!laneMode || gameManager == null) return;
        if (!inside)
        {
            if (offeredLane != lane) return;
            offeredLane = null;
            if (!IsPlaying && !showingFinal) SetPanels(false, false, false);
            return;
        }

        if (offeredLane == lane) return;
        offeredLane = lane;
        if (!IsPlaying && !showingFinal) ShowLaneSelection();
    }

    private void MoveToLane(BowlingLane lane)
    {
        float center = lane.LaunchPosition.x;
        PlaceCanvas(near != null ? near.transform : null, new Vector3(center, 1.55f, 1.05f), 0f, MenuScale);
        PlaceCanvas(far != null ? far.transform : null, new Vector3(center, 2.48f, 9.2f), 0f, FrontScoreScale);
    }

    private void ShowLaneSelection()
    {
        if (offeredLane != null) MoveToLane(offeredLane);
        SetPanels(offeredLane != null, false, false);
    }

    private static void AnchorSideScoreboard(Transform canvas, BoxCollider wall, bool rightSide)
    {
        float x = rightSide ? wall.bounds.min.x - WallClearance : wall.bounds.max.x + WallClearance;
        PlaceCanvas(canvas, new Vector3(x, 1.6f, .45f), rightSide ? 90f : -90f, SideScoreScale);
        canvas.gameObject.SetActive(true);
    }

    private static void PlaceCanvas(Transform canvas, Vector3 position, float angle, float worldScale)
    {
        if (canvas == null) return;
        canvas.SetPositionAndRotation(position, Quaternion.Euler(0f, angle, 0f));
        Vector3 parentScale = canvas.parent != null ? canvas.parent.lossyScale : Vector3.one;
        canvas.localScale = new Vector3(worldScale / parentScale.x, worldScale / parentScale.y,
            worldScale / parentScale.z);
    }

    public int Rounds => BowlingGameManager.RoundCount;
    public bool IsPlaying => gameManager != null && gameManager.IsGameActive;

    private void Awake()
    {
        near = Child(transform, "Canvas_Near");
        far = Child(transform, "Canvas_Far");

        startPanel = Child(transform, StartPanelPath);
        finalPanel = Child(transform, FinalPanelPath);

        totalScoreText = FindComponent<TMP_Text>(transform, ScorePanelPath + "/TotalCard/TotalScoreText");
        pinsText = FindComponent<TMP_Text>(transform, ScorePanelPath + "/PinsCard/PinsText");
        finalScoreText = FindComponent<TMP_Text>(transform, FinalPanelPath + "/FinalScoreText");

        Button backButton = FindComponent<Button>(transform, StartPanelPath + "/BackButton");
        Button finalBackButton = FindComponent<Button>(transform, FinalPanelPath + "/BackButtonFinal");
        menuButtons = new[]
        {
            FindComponent<Button>(transform, StartPanelPath + "/StartGameButton"),
            FindComponent<Button>(transform, FinalPanelPath + "/RestartButton"),
            backButton,
            finalBackButton
        };

        BowlingBackButton back = GetComponent<BowlingBackButton>();
        if (back == null)
        {
            back = gameObject.AddComponent<BowlingBackButton>();
        }

        BindBackButton(backButton, back);
        BindBackButton(finalBackButton, back);
    }

    private void Start()
    {
        BindCameras();
        BindScoreboard();
        if (laneMode && finalPanel != null)
        {
            var template = FindComponent<TMP_Text>(finalPanel.transform, "TotalLabel");
            finalActionAverage = CopyActionLabel(template, finalPanel.transform, "ActionAverage",
                new Vector2(0f, -176f), new Vector2(900f, 70f), 43);
        }

        if (bowlingReset == null)
        {
            bowlingReset = FindObjectOfType<BowlingReset>();
        }

        BowlingScore score = bowlingReset != null ? bowlingReset.GetComponent<BowlingScore>() : null;
        if (score == null)
        {
            Debug.LogWarning("[Bowling] 找不到同一个物体上的 BowlingReset 和 BowlingScore。", this);
            return;
        }

        gameManager = bowlingReset.GetComponent<BowlingGameManager>();
        if (gameManager == null)
        {
            gameManager = bowlingReset.gameObject.AddComponent<BowlingGameManager>();
        }

        TMP_Text shotScoreText = FindComponent<TMP_Text>(transform, ScorePanelPath + "/ScoreCard/ScoreText");
        if (shotScoreText != null)
        {
            score.scoreText = shotScoreText;
        }

        score.BindGameManager(gameManager);
        bowlingReset.BindGameManager(gameManager);
        SubscribeToGame();

        RefreshScores(1);
        if (laneMode)
        {
            var hint = FindComponent<TMP_Text>(transform, StartPanelPath + "/ControlHint");
            if (hint != null)
            {
                hint.enableAutoSizing = true;
                hint.fontSizeMax = hint.fontSize;
                hint.text = "电脑 左键选球 / 空格投球\nVR 扳机选球 / 握把投球";
            }
        }

        SetText(shotScoreText, "请投球");
        SetPanels(!laneMode, false, false);
    }

    private void OnEnable()
    {
        SubscribeToGame();
    }

    private void OnDisable()
    {
        HideMenuRays();
        if (gameManager != null)
        {
            gameManager.GameStarted -= ShowPlay;
            gameManager.ShotStarted -= ShowCurrentRound;
            gameManager.ShotScored -= OnShotScored;
            gameManager.GameEnded -= ShowFinal;
            gameManager.ActionScoresChanged -= RefreshActionScores;
        }
    }

    private void OnDestroy()
    {
        if (leftMenuRay != null) Destroy(leftMenuRay.gameObject);
        if (rightMenuRay != null) Destroy(rightMenuRay.gameObject);
        if (menuRayMaterial != null) Destroy(menuRayMaterial);
    }

    private void SubscribeToGame()
    {
        if (gameManager != null)
        {
            gameManager.GameStarted += ShowPlay;
            gameManager.ShotStarted += ShowCurrentRound;
            gameManager.ShotScored += OnShotScored;
            gameManager.GameEnded += ShowFinal;
            gameManager.ActionScoresChanged += RefreshActionScores;
        }
    }

    private void BindCameras()
    {
        // SteamVR 的编辑器回退相机和头显相机可能同时存在。
        foreach (Camera camera in FindObjectsOfType<Camera>())
        {
            if (camera.isActiveAndEnabled && camera.targetTexture == null &&
                (eventCam == null || camera.depth > eventCam.depth))
            {
                eventCam = camera;
            }
        }

        if (eventCam != null)
        {
            foreach (Canvas canvas in GetComponentsInChildren<Canvas>(true))
            {
                canvas.worldCamera = eventCam;
            }
        }
    }

    private void BindScoreboard()
    {
        var scoreboard = GameObject.Find("BowlingScoreboard");
        var left = scoreboard != null ? scoreboard.transform.Find("Canvas_Scoreboard") : null;
        if (left == null) return;

        if (!laneMode)
        {
            RegisterScoreboard(left);
            return;
        }

        var enclosure = GameObject.Find("Hall enclosure");
        var leftWall = enclosure != null ? enclosure.transform.Find("Left wall") : null;
        if (leftWall != null && leftWall.TryGetComponent<BoxCollider>(out var leftSurface))
            AnchorSideScoreboard(left, leftSurface, false);

        var rightWall = enclosure != null ? enclosure.transform.Find("Right wall") : null;
        Transform right = null;
        if (rightWall != null && rightWall.TryGetComponent<BoxCollider>(out var rightSurface))
        {
            right = Instantiate(left, scoreboard.transform, false);
            right.name = "Canvas_Scoreboard_Right";
            AnchorSideScoreboard(right, rightSurface, true);
        }

        // Build the additional rows after cloning the original board.
        RegisterScoreboard(left);
        if (right != null) RegisterScoreboard(right);
    }

    private void RegisterScoreboard(Transform canvas)
    {
        var panel = canvas.Find("ScoreboardPanel");
        if (panel == null) return;

        var view = new ScoreboardView();
        for (int i = 0; i < Rounds; i++)
        {
            string round = (i + 1).ToString("00");
            view.FirstShots[i] = FindComponent<TMP_Text>(panel, $"RollRow/Roll{round}A/Value");
            view.SecondShots[i] = FindComponent<TMP_Text>(panel, $"RollRow/Roll{round}B/Value");
            view.Totals[i] = FindComponent<TMP_Text>(panel, $"TotalRow/Total{round}/Value");
            view.Highlights[i] = Child(panel, $"HighlightRow/RoundHighlight{round}");
        }

        if (laneMode) AddActionRow(panel, view);
        scoreboards.Add(view);
    }

    private void AddActionRow(Transform panel, ScoreboardView view)
    {
        var rollRow = panel.Find("RollRow") as RectTransform;
        if (rollRow == null) return;
        var row = Instantiate(rollRow, panel, false);
        row.name = "ActionCompletionRow";
        row.anchoredPosition = new Vector2(rollRow.anchoredPosition.x, -270f);

        var title = FindComponent<TMP_Text>(row, "RollsLabel");
        SetText(title, "动作完成度");
        view.ActionAverage = CopyActionLabel(title, row, "ActionAverage",
            new Vector2(870f, 0f), new Vector2(205f, 105f), 35);

        for (int index = 0; index < Rounds; index++)
        {
            string round = (index + 1).ToString("00");
            for (int shot = 0; shot < 2; shot++)
            {
                string suffix = shot == 0 ? "A" : "B";
                var score = FindComponent<TMP_Text>(row, $"Roll{round}{suffix}/Value");
                view.ActionShots[index, shot] = score;
                if (score == null) continue;
                score.enableAutoSizing = true;
                score.fontSizeMin = 26;
                score.fontSizeMax = score.fontSize;
                score.text = "—";
            }

            var highlight = view.Highlights[index] != null
                ? view.Highlights[index].transform as RectTransform
                : null;
            if (highlight != null)
            {
                highlight.sizeDelta += Vector2.up * 115f;
                highlight.anchoredPosition -= Vector2.up * 57.5f;
            }
        }
    }

    private static TMP_Text CopyActionLabel(TMP_Text template, Transform parent, string name,
        Vector2 position, Vector2 size, int fontSize)
    {
        if (template == null) return null;
        var label = Instantiate(template, parent, false);
        label.name = name;
        label.text = "—";
        label.fontSize = fontSize;
        label.rectTransform.anchoredPosition = position;
        label.rectTransform.sizeDelta = size;
        return label;
    }

    private void RefreshActionScores()
    {
        if (!laneMode || gameManager == null) return;
        var average = gameManager.GetAverageActionScore();
        foreach (var scoreboard in scoreboards)
        {
            SetText(scoreboard.ActionAverage, gameManager.IsGameActive ? "" : $"平均 {FormatActionScore(average)}");
            for (int round = 0; round < Rounds; round++)
            for (int shot = 0; shot < 2; shot++)
                SetText(scoreboard.ActionShots[round, shot], FormatActionScore(gameManager.GetActionScore(round + 1, shot + 1)));
        }

        SetText(finalActionAverage, $"动作平均分 {FormatActionScore(average)}");
    }

    private static string FormatActionScore(float? score) =>
        score.HasValue ? score.Value.ToString("0.#", CultureInfo.InvariantCulture) : "—";

    private void Update()
    {
        if (IsPlaying)
        {
            if (laneMode && gameManager.ActiveLane != null)
            {
                var player = Player.instance;
                bool tracked = SteamVR_Input.initialized && player != null &&
                    (IsTracked(player.leftHand) || IsTracked(player.rightHand));
                if (tracked)
                {
                    UpdateGrabRay(player.leftHand, ref leftMenuRay);
                    UpdateGrabRay(player.rightHand, ref rightMenuRay);
                }
                else
                {
                    HideMenuRays();
                    UpdateDesktopBallInput(player);
                }
            }
            else HideMenuRays();
            return;
        }

        if (laneMode && offeredLane == null && !showingFinal)
        {
            HideMenuRays();
            return;
        }

        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            if (laneMode && showingFinal) BackToStart();
            else StartNewGame();
            return;
        }

        if (Input.GetMouseButtonDown(0) && eventCam != null &&
            TryClickMenu(eventCam.ScreenPointToRay(Input.mousePosition)))
        {
            return;
        }

        if (SteamVR_Input.initialized)
        {
            Player player = Player.instance;
            if (player != null)
            {
                if (!UpdateMenuHand(player.leftHand, ref leftMenuRay) && !IsPlaying)
                    UpdateMenuHand(player.rightHand, ref rightMenuRay);
                return;
            }
        }

        HideMenuRays();
    }

    private static bool IsTracked(Hand hand) =>
        hand != null && hand.isActiveAndEnabled && hand.trackedObject != null && hand.trackedObject.isValid;

    private void UpdateGrabRay(Hand hand, ref LineRenderer line)
    {
        if (!IsTracked(hand))
        {
            if (line != null) line.enabled = false;
            return;
        }

        if (hand.currentAttachedObject != null)
        {
            if (line != null) line.enabled = false;
            if (hand.grabGripAction != null && hand.grabGripAction.GetStateDown(hand.handType) &&
                hand.currentAttachedObject.TryGetComponent<BowlingThrowable>(out var held))
                held.ThrowFromHand(hand);
            return;
        }

        const float reach = 3f;
        var ray = new Ray(hand.transform.position, hand.transform.forward);
        var player = Player.instance;
        var hit = FindFirstSolidHit(ray, reach, player);
        var target = hit.rigidbody != null ? hit.rigidbody.GetComponent<BowlingThrowable>() : null;
        bool canGrab = target != null && target.CanRayGrab;

        if (line == null) line = CreateMenuRay(hand.transform);
        if (line != null)
        {
            line.enabled = true;
            line.startColor = line.endColor = canGrab ? Color.green : Color.cyan;
            line.SetPosition(0, ray.origin);
            line.SetPosition(1, ray.GetPoint(hit.collider != null ? hit.distance : reach));
        }

        if (canGrab && hand.uiInteractAction != null && hand.uiInteractAction.GetStateDown(hand.handType))
            target.RayGrab(hand);
    }

    private void UpdateDesktopBallInput(Player player)
    {
        if (player == null) return;
        var hand = player.hands.FirstOrDefault(candidate => candidate != null && candidate.isActiveAndEnabled &&
            candidate.noSteamVRFallbackCamera != null);
        if (hand == null) return;

        if (hand.currentAttachedObject != null)
        {
            if (Input.GetKeyDown(KeyCode.Space) &&
                hand.currentAttachedObject.TryGetComponent<BowlingThrowable>(out var ball))
                ball.ThrowFromHand(hand);
            return;
        }

        if (!Input.GetMouseButtonDown(0)) return;
        var ray = hand.noSteamVRFallbackCamera.ScreenPointToRay(Input.mousePosition);
        var hit = FindFirstSolidHit(ray, 3f, player);
        if (hit.rigidbody != null && hit.rigidbody.TryGetComponent<BowlingThrowable>(out var target) && target.CanRayGrab)
            target.RayGrab(hand);
    }

    private static RaycastHit FindFirstSolidHit(Ray ray, float reach, Player player)
    {
        RaycastHit nearest = default;
        float nearestDistance = reach;
        foreach (var contact in Physics.RaycastAll(ray, reach, ~0, QueryTriggerInteraction.Ignore))
        {
            if (contact.distance > nearestDistance ||
                (player != null && contact.collider.transform.IsChildOf(player.transform))) continue;
            nearest = contact;
            nearestDistance = contact.distance;
        }

        return nearest;
    }

    private bool UpdateMenuHand(Hand hand, ref LineRenderer line)
    {
        if (!IsTracked(hand))
        {
            if (line != null) line.enabled = false;
            return false;
        }

        Ray ray = new Ray(hand.transform.position, hand.transform.forward);
        Button target = FindMenuButton(ray, out float distance);
        if (line == null)
        {
            line = CreateMenuRay(hand.transform);
        }

        if (line != null)
        {
            Color color = target != null ? Color.green : Color.cyan;
            line.enabled = true;
            line.startColor = color;
            line.endColor = color;
            line.SetPosition(0, ray.origin);
            line.SetPosition(1, ray.GetPoint(distance));
        }

        if (target == null || hand.uiInteractAction == null ||
            !hand.uiInteractAction.GetStateDown(hand.handType)) return false;

        target.onClick.Invoke();
        return true;
    }

    private LineRenderer CreateMenuRay(Transform hand)
    {
        if (menuRayMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                return null;
            }
            menuRayMaterial = new Material(shader);
        }

        GameObject pointer = new GameObject("BowlingMenuRay");
        pointer.transform.SetParent(hand, false);
        LineRenderer line = pointer.AddComponent<LineRenderer>();
        line.sharedMaterial = menuRayMaterial;
        line.positionCount = 2;
        line.useWorldSpace = true;
        line.startWidth = 0.003f;
        line.endWidth = 0.003f;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    private void HideMenuRays()
    {
        if (leftMenuRay != null) leftMenuRay.enabled = false;
        if (rightMenuRay != null) rightMenuRay.enabled = false;
    }

    private bool TryClickMenu(Ray ray)
    {
        Button target = FindMenuButton(ray, out _);
        if (target == null)
        {
            return false;
        }

        target.onClick.Invoke();
        return true;
    }

    private Button FindMenuButton(Ray ray, out float nearestDistance)
    {
        nearestDistance = 10f;
        if (laneMode)
        {
            var obstacle = FindFirstSolidHit(ray, nearestDistance, Player.instance);
            if (obstacle.collider != null) nearestDistance = obstacle.distance;
        }

        Button target = null;
        foreach (Button button in menuButtons)
        {
            if (button == null || !button.isActiveAndEnabled || !button.IsInteractable())
            {
                continue;
            }

            RectTransform rect = (RectTransform)button.transform;
            var plane = new Plane(rect.forward, rect.position);
            if (plane.Raycast(ray, out float distance) && distance < nearestDistance &&
                rect.rect.Contains(rect.InverseTransformPoint(ray.GetPoint(distance))))
            {
                nearestDistance = distance;
                target = button;
            }
        }

        return target;
    }

    // 保留现有预制体的按钮回调，开始游戏统一进入固定八轮。
    public void SelectRounds(int rounds)
    {
        StartNewGame();
    }

    public void BackToStart()
    {
        if (!laneMode)
        {
            StartNewGame();
            return;
        }

        if (gameManager == null || IsPlaying || !showingFinal) return;
        showingFinal = false;
        gameManager.SelectLane(null);
        HideMenuRays();
        ShowLaneSelection();
    }

    private void StartNewGame()
    {
        if (gameManager == null || IsPlaying) return;
        if (laneMode)
        {
            var lane = offeredLane;
            if (showingFinal || !lane || lane.Rack.HasHeldBall) return;
            gameManager.SelectLane(lane);
            MoveToLane(lane);
        }

        bowlingReset.StartNewGame();
    }

    private void ShowPlay()
    {
        showingFinal = false;
        HideMenuRays();
        RefreshScores(gameManager.CurrentRound);
        SetPanels(false, true, false);
    }

    private void ShowCurrentRound()
    {
        RefreshScores(gameManager.CurrentRound);
    }

    private void OnShotScored(int round, int shot, int knockedPins)
    {
        RefreshScores(round);
    }

    /// <summary>
    /// 在 Console 打印 UI 面板的空间状态，用于排查"看不到界面"。
    /// </summary>
    public void DiagnoseLayout()
    {
        var sb = new System.Text.StringBuilder("[Bowling] UI 诊断\n");
        sb.AppendLine("near.active=" + (near != null && near.activeInHierarchy) + " far.active=" + (far != null && far.activeInHierarchy));
        sb.AppendLine("start.active=" + (startPanel != null && startPanel.activeInHierarchy) + " final.active=" + (finalPanel != null && finalPanel.activeInHierarchy));
        if (near != null)
        {
            sb.AppendLine("near.pos=" + near.transform.position + " scale=" + near.transform.lossyScale + " cam=" + (eventCam != null ? eventCam.name : "null"));
        }
        if (startPanel != null)
        {
            var r = (RectTransform)startPanel.transform;
            sb.AppendLine("start.rect=" + r.rect + " lossyScale=" + r.lossyScale);
        }
        if (eventCam != null && near != null)
        {
            var vp = eventCam.WorldToViewportPoint(near.transform.position);
            sb.AppendLine("near.viewport=" + vp + " (x,y in 0..1 表示在屏幕内)");
        }
        Debug.Log(sb.ToString());
    }

    /// <summary>
    /// 强制回到开始界面：供编辑器/调试调用，清掉任何残留的特写或面板状态。
    /// </summary>
    public void ResetToStart()
    {
        if (gameManager != null && gameManager.IsGameActive)
        {
            gameManager.EndGame();
        }
        if (bowlingReset != null)
        {
            bowlingReset.StartNewGame();
        }
        SetText(totalScoreText, "000");
        SetText(pinsText, "0 / " + BowlingGameManager.PinsPerRound);
        SetText(finalScoreText, "000");
        foreach (var scoreboard in scoreboards)
        {
            for (int i = 0; i < Rounds; i++)
            {
                SetText(scoreboard.FirstShots[i], "0");
                SetText(scoreboard.SecondShots[i], "0");
                SetText(scoreboard.Totals[i], "0");
            }
        }
        SetPanels(true, false, false);
        Debug.Log("[Bowling] 已重置到开始界面");
    }

    public void ShowFinal()
    {
        showingFinal = true;
        if (gameManager != null)
        {
            SetText(finalScoreText, gameManager.TotalScore.ToString("000"));
        }

        RefreshActionScores();
        SetPanels(false, true, true);
    }

    private void RefreshScores(int round)
    {
        SetText(totalScoreText, gameManager.TotalScore.ToString("000"));
        SetText(pinsText, $"{gameManager.GetRoundScore(round)} / {BowlingGameManager.PinsPerRound}");
        RefreshActionScores();

        for (int i = 0; i < Rounds; i++)
        {
            int roundNumber = i + 1;
            string first = gameManager.GetShotScore(roundNumber, 1).ToString();
            string second = gameManager.GetShotScore(roundNumber, 2).ToString();
            string total = gameManager.GetRoundScore(roundNumber).ToString();
            foreach (var scoreboard in scoreboards)
            {
                SetText(scoreboard.FirstShots[i], first);
                SetText(scoreboard.SecondShots[i], second);
                SetText(scoreboard.Totals[i], total);
                SetVisible(scoreboard.Highlights[i], roundNumber == gameManager.CurrentRound);
            }
        }
    }

    private void SetPanels(bool showStart, bool showScore, bool showFinal)
    {
        SetVisible(near, showStart || showFinal);
        SetVisible(far, showScore);
        SetVisible(startPanel, showStart);
        SetVisible(finalPanel, showFinal);
        // Frame 底板必须跟随对应面板，否则会盖住面板只剩空框
        var startFrame = near != null ? near.transform.Find("StartPanelFrame") : null;
        var finalFrame = near != null ? near.transform.Find("FinalPanelFrame") : null;
        SetVisible(startFrame != null ? startFrame.gameObject : null, showStart);
        SetVisible(finalFrame != null ? finalFrame.gameObject : null, showFinal);
    }

    private static void BindBackButton(Button button, BowlingBackButton back)
    {
        if (button != null && button.onClick.GetPersistentEventCount() == 0)
        {
            button.onClick.AddListener(back.GoToStartScene);
        }
    }

    private static GameObject Child(Transform root, string path)
    {
        Transform node = root.Find(path);
        return node != null ? node.gameObject : null;
    }

    private static T FindComponent<T>(Transform root, string path) where T : Component
    {
        Transform node = root.Find(path);
        return node != null ? node.GetComponent<T>() : null;
    }

    private static void SetText(TMP_Text label, string value)
    {
        if (label != null)
        {
            label.text = value;
        }
    }

    private static void SetVisible(GameObject item, bool visible)
    {
        if (item != null)
        {
            item.SetActive(visible);
        }
    }
}

