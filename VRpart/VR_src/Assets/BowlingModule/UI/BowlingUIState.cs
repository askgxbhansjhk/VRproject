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
    private readonly TMP_Text[] firstShotTexts = new TMP_Text[BowlingGameManager.RoundCount];
    private readonly TMP_Text[] secondShotTexts = new TMP_Text[BowlingGameManager.RoundCount];
    private readonly TMP_Text[] roundScoreTexts = new TMP_Text[BowlingGameManager.RoundCount];
    private readonly GameObject[] roundHighlights = new GameObject[BowlingGameManager.RoundCount];
    private LineRenderer leftMenuRay;
    private LineRenderer rightMenuRay;
    private Material menuRayMaterial;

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
        SetText(shotScoreText, "请投球");
        SetPanels(true, false, false);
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
        GameObject scoreboard = GameObject.Find("BowlingScoreboard");
        Transform panel = scoreboard != null
            ? scoreboard.transform.Find("Canvas_Scoreboard/ScoreboardPanel")
            : null;
        if (panel == null)
        {
            return;
        }

        for (int i = 0; i < Rounds; i++)
        {
            string round = (i + 1).ToString("00");
            firstShotTexts[i] = FindComponent<TMP_Text>(panel, $"RollRow/Roll{round}A/Value");
            secondShotTexts[i] = FindComponent<TMP_Text>(panel, $"RollRow/Roll{round}B/Value");
            roundScoreTexts[i] = FindComponent<TMP_Text>(panel, $"TotalRow/Total{round}/Value");
            roundHighlights[i] = Child(panel, $"HighlightRow/RoundHighlight{round}");
        }
    }

    private void Update()
    {
        if (IsPlaying)
        {
            HideMenuRays();
            return;
        }

        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            StartNewGame();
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
                UpdateMenuHand(player.leftHand, ref leftMenuRay);
                if (!IsPlaying)
                {
                    UpdateMenuHand(player.rightHand, ref rightMenuRay);
                }
                return;
            }
        }

        HideMenuRays();
    }

    private void UpdateMenuHand(Hand hand, ref LineRenderer line)
    {
        if (hand == null || !hand.isActiveAndEnabled || hand.trackedObject == null ||
            !hand.trackedObject.isValid)
        {
            if (line != null) line.enabled = false;
            return;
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

        if (target != null && hand.uiInteractAction != null &&
            hand.uiInteractAction.GetStateDown(hand.handType))
        {
            target.onClick.Invoke();
        }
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
        StartNewGame();
    }

    private void StartNewGame()
    {
        if (gameManager != null && !IsPlaying)
        {
            bowlingReset.StartNewGame();
        }
    }

    private void ShowPlay()
    {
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
        for (int i = 0; i < Rounds; i++)
        {
            SetText(firstShotTexts[i], "0");
            SetText(secondShotTexts[i], "0");
            SetText(roundScoreTexts[i], "0");
        }
        SetPanels(true, false, false);
        Debug.Log("[Bowling] 已重置到开始界面");
    }

    public void ShowFinal()
    {
        if (gameManager != null)
        {
            SetText(finalScoreText, gameManager.TotalScore.ToString("000"));
        }

        SetPanels(false, true, true);
    }

    private void RefreshScores(int round)
    {
        SetText(totalScoreText, gameManager.TotalScore.ToString("000"));
        SetText(pinsText, $"{gameManager.GetRoundScore(round)} / {BowlingGameManager.PinsPerRound}");

        for (int i = 0; i < Rounds; i++)
        {
            int roundNumber = i + 1;
            SetText(firstShotTexts[i], gameManager.GetShotScore(roundNumber, 1).ToString());
            SetText(secondShotTexts[i], gameManager.GetShotScore(roundNumber, 2).ToString());
            SetText(roundScoreTexts[i], gameManager.GetRoundScore(roundNumber).ToString());
            SetVisible(roundHighlights[i], roundNumber == gameManager.CurrentRound);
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
