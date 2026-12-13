using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Valve.VR;

/// <summary>
/// 击倒特写镜头：球出手后预测撞瓶时间，提前约 1~2 秒把画面切到右墙特写机位，
/// 看完击倒瞬间与计分横幅后自动切回玩家视角（流程：切特写 → 看计分 → 切回）。
/// 桌面模式直接切换活动相机；VR 模式搬运 SteamVR rig 让头显落到机位上，
/// 并用 SteamVR_Fade 黑屏过渡，头显仍可小幅转头环视瓶阵。
/// 事件处理器只置标志位，完整切换流程由 RunCloseUpCycle 单协程串行完成，
/// 避免过渡中被打断造成状态错乱（例如结算后立刻按空格开始下一球）。
/// </summary>
public class BowlingStrikeCam : MonoBehaviour
{
    [Header("场景引用（由 BowlingStrikeCamSetup 接线）")]
    [SerializeField] private Camera strikeCam;
    [SerializeField] private GameObject scoreBanner;
    [SerializeField] private TMP_Text bannerMainText;
    [SerializeField] private TMP_Text bannerSubText;

    [Header("触发与节奏（秒）")]
    [Tooltip("预计撞瓶时间小于该值时切入特写")]
    [SerializeField] private float triggerLeadSeconds = 1.8f;
    [Tooltip("计分横幅出现后继续保持特写的时长")]
    [SerializeField] private float holdAfterScoreSeconds = 1.8f;
    [Tooltip("特写总时长上限，防止慢球把特写拖满")]
    [SerializeField] private float closeUpTimeout = 12f;
    [Tooltip("VR 黑屏过渡时长；桌面模式为硬切")]
    [SerializeField] private float fadeSeconds = 0.25f;

    [Header("判定参数")]
    [SerializeField, Min(0.01f)] private float minForwardSpeed = 0.3f;
    [Tooltip("球瓶前沿 Z 坐标（setup 脚本按 PinRack 实测写入）")]
    [SerializeField] private float pinDeckZ = 16.3f;
    [Tooltip("球离瓶线小于该距离时无视速度直接触发（覆盖把球丢在瓶边的情形）")]
    [SerializeField] private float nearDeckFallback = 2f;

    private enum Phase { Idle, Watching, Entering, CloseUp, ScoreHold, Exiting }

    private Phase phase = Phase.Idle;
    private BowlingGameManager gameManager;
    private Rigidbody ballBody;
    private Coroutine activeCycle;

    // 事件只置标志，协程按标志推进
    private bool watchRequested;    // 当前有球在飞，需要监视
    private bool exitRequested;     // 要求立即切回（GameEnded / 新球打断上一球特写）
    private bool scoreArrived;      // 特写期间收到 ShotScored
    private int scoredRound;
    private int scoredPins;

    private bool vrCloseUp;         // 本次特写是否走了 VR 搬 rig 路径
    private Vector3 bannerBaseScale = Vector3.one;

    // 桌面路径：记录被关掉的玩家相机/音频监听，切回时还原
    private readonly List<Camera> swappedCameras = new List<Camera>();
    private readonly List<AudioListener> swappedListeners = new List<AudioListener>();

    // VR 路径：保存 SteamVR rig origin 的原始位姿，切回时还原
    private struct RigSnapshot { public SteamVR_Camera VrCam; public Transform Origin; public Vector3 Position; public Quaternion Rotation; }
    private RigSnapshot? vrRig;

    private void Start()
    {
        if (scoreBanner != null)
        {
            scoreBanner.SetActive(false);
            bannerBaseScale = scoreBanner.transform.localScale;
        }
    }

    private void OnEnable()
    {
        SubscribeToGame();
    }

    private void OnDisable()
    {
        if (gameManager != null)
        {
            gameManager.ShotStarted -= OnShotStarted;
            gameManager.ShotScored -= OnShotScored;
            gameManager.GameEnded -= OnGameEnded;
        }

        // 场景卸载等异常退出时立刻还原视角，避免玩家画面被卡在特写
        if (activeCycle != null)
        {
            StopCoroutine(activeCycle);
            activeCycle = null;
        }
        if (vrCloseUp)
        {
            RestoreVrRig();
        }
        else
        {
            RestoreDesktopCameras();
        }
        if (scoreBanner != null)
        {
            scoreBanner.SetActive(false);
        }
        phase = Phase.Idle;
        watchRequested = false;
        scoreArrived = false;
        exitRequested = false;
    }

    private void Update()
    {
        BindGameManagerIfNeeded();

        if (phase == Phase.Idle || phase == Phase.Watching)
        {
            WatchBall();
        }
    }

    private void BindGameManagerIfNeeded()
    {
        if (gameManager != null)
        {
            return;
        }

        // 与 BowlingUIState 相同的来源顺序，但只查找、不 AddComponent，
        // 避免和 UIState 运行时补充 GameManager 的逻辑重复。
        gameManager = FindObjectOfType<BowlingGameManager>();
        if (gameManager == null)
        {
            BowlingReset reset = FindObjectOfType<BowlingReset>();
            if (reset != null)
            {
                gameManager = reset.GetComponent<BowlingGameManager>();
            }
        }

        if (gameManager != null)
        {
            SubscribeToGame();
        }
    }

    private void SubscribeToGame()
    {
        if (gameManager == null)
        {
            return;
        }
        gameManager.ShotStarted += OnShotStarted;
        gameManager.ShotScored += OnShotScored;
        gameManager.GameEnded += OnGameEnded;
    }

    private void OnShotStarted()
    {
        bool cycleActive = phase == Phase.Entering || phase == Phase.CloseUp ||
            phase == Phase.ScoreHold || phase == Phase.Exiting;

        scoreArrived = false;
        // 上一球的特写还没走完就开始了新球：请求尽快退回玩家视角
        exitRequested = cycleActive;
        watchRequested = true;
        if (!cycleActive)
        {
            phase = Phase.Watching; // 无循环运行时直接进入监视
        }
    }

    private void OnShotScored(int round, int shot, int knockedPins)
    {
        if (phase == Phase.Entering || phase == Phase.CloseUp)
        {
            scoredRound = round;
            scoredPins = knockedPins;
            scoreArrived = true;
        }
        else if (phase == Phase.Watching || phase == Phase.Idle)
        {
            // 球从未接近瓶区（超时/中途停下），计分在玩家视角正常出现
            watchRequested = false;
            phase = Phase.Idle;
        }
    }

    private void OnGameEnded()
    {
        // 终局/重置：立即切回，让玩家马上看到结算或开始面板
        exitRequested = true;
        watchRequested = false;
        if (phase == Phase.Watching)
        {
            phase = Phase.Idle; // 球还在滚：停止监视，避免终局后又误切特写
        }
    }

    private void WatchBall()
    {
        if (ballBody == null)
        {
            GameObject ball = GameObject.FindGameObjectWithTag("Ball");
            if (ball != null)
            {
                ballBody = ball.GetComponent<Rigidbody>();
            }
            if (ballBody == null)
            {
                return;
            }
        }

        // 球被抓住（kinematic）时不预测
        if (ballBody.isKinematic)
        {
            return;
        }

        float forwardSpeed = ballBody.velocity.z;
        float distanceToDeck = pinDeckZ - ballBody.position.z;

        if (distanceToDeck <= 0f)
        {
            return; // 已过瓶线，交给结算流程
        }

        bool nearDeck = distanceToDeck <= nearDeckFallback;
        bool predicted = forwardSpeed >= minForwardSpeed &&
            distanceToDeck / forwardSpeed <= triggerLeadSeconds;

        if (nearDeck || predicted)
        {
            BeginCloseUp();
        }
    }

    private void BeginCloseUp()
    {
        if (activeCycle != null)
        {
            return; // 上一循环（退出段）还没跑完；之后 WatchBall 会再次评估
        }
        if (phase != Phase.Watching || gameManager == null || !gameManager.IsGameActive)
        {
            return; // 只有"本局进行中有球在飞"才允许切入
        }

        watchRequested = false;
        activeCycle = StartCoroutine(RunCloseUpCycle());
    }

    /// <summary>
    /// 一次特写的完整生命周期：切入 → 保持到计分/超时/打断 → 弹横幅 → 保持 → 切回。
    /// 所有视角切换集中在此，天然串行、不可重入。
    /// </summary>
    private IEnumerator RunCloseUpCycle()
    {
        // —— 切入段
        phase = Phase.Entering;
        vrRig = CaptureVrRig();
        vrCloseUp = vrRig.HasValue;

        if (vrCloseUp)
        {
            SteamVR_Fade.View(Color.black, fadeSeconds);
            yield return new WaitForSeconds(fadeSeconds + 0.05f);
            ApplyVrRigPose(vrRig.Value);
            SteamVR_Fade.View(Color.clear, fadeSeconds);
        }
        else
        {
            SwitchToDesktopStrikeView();
        }

        float closeUpStart = Time.time;
        phase = Phase.CloseUp;

        // —— 保持段：等计分、打断或超时
        while (!scoreArrived && !exitRequested &&
            Time.time - closeUpStart < closeUpTimeout)
        {
            yield return null;
        }

        // —— 计分段：展示横幅并保持一会儿
        if (scoreArrived && !exitRequested)
        {
            phase = Phase.ScoreHold;
            ShowScoreBanner();

            float holdEnd = Time.time + holdAfterScoreSeconds;
            while (Time.time < holdEnd && !exitRequested)
            {
                yield return null;
            }
        }

        // —— 切回段
        phase = Phase.Exiting;
        if (scoreBanner != null)
        {
            scoreBanner.SetActive(false);
        }

        if (vrCloseUp)
        {
            SteamVR_Fade.View(Color.black, fadeSeconds);
            yield return new WaitForSeconds(fadeSeconds + 0.05f);
            RestoreVrRig();
            SteamVR_Fade.View(Color.clear, fadeSeconds);
        }
        else
        {
            RestoreDesktopCameras();
        }

        vrCloseUp = false;
        vrRig = null;

        // 退出途中若已开了新球，直接进入监视
        phase = watchRequested ? Phase.Watching : Phase.Idle;
        activeCycle = null;
    }

    /// <summary>
    /// 查找场景中活动的 SteamVR 相机；找不到时说明是桌面模式，返回 null。
    /// 不用 SteamVR_Render.instance/Top()：它们在 SteamVR 未初始化时会空引用。
    /// </summary>
    private static RigSnapshot? CaptureVrRig()
    {
        SteamVR_Camera top = null;
        foreach (SteamVR_Camera vrCam in FindObjectsOfType<SteamVR_Camera>())
        {
            Camera cam = vrCam.GetComponent<Camera>();
            if (cam != null && cam.enabled && cam.targetTexture == null)
            {
                top = vrCam;
                break;
            }
        }

        if (top == null || top.origin == null || top.head == null)
        {
            return null;
        }

        Transform origin = top.origin;
        return new RigSnapshot
        {
            VrCam = top,
            Origin = origin,
            Position = origin.position,
            Rotation = origin.rotation,
        };
    }

    /// <summary>
    /// 平移/旋转 rig origin，使 head（头显）的世界位姿落在特写机位上，
    /// head 的局部追踪不受影响，玩家还能小幅转头环视瓶阵。
    /// </summary>
    private void ApplyVrRigPose(RigSnapshot rig)
    {
        if (rig.VrCam == null || rig.VrCam.origin != rig.Origin || rig.VrCam.head == null)
        {
            return;
        }

        Transform head = rig.VrCam.head;
        Vector3 headLocalPosition = rig.Origin.InverseTransformPoint(head.position);
        Quaternion headLocalRotation = Quaternion.Inverse(rig.Origin.rotation) * head.rotation;

        rig.Origin.rotation = strikeCam.transform.rotation * Quaternion.Inverse(headLocalRotation);
        rig.Origin.position = strikeCam.transform.position - rig.Origin.rotation * headLocalPosition;
    }

    private void RestoreVrRig()
    {
        if (vrRig == null || vrRig.Value.Origin == null)
        {
            return;
        }

        vrRig.Value.Origin.SetPositionAndRotation(vrRig.Value.Position, vrRig.Value.Rotation);
    }

    /// <summary>
    /// 桌面模式：关掉所有玩家视角相机（与 BowlingUIState.BindCameras 同一判定：
    /// 已启用、无 targetTexture），启用特写相机与音频监听。
    /// </summary>
    private void SwitchToDesktopStrikeView()
    {
        swappedCameras.Clear();
        swappedListeners.Clear();

        foreach (Camera cam in Camera.allCameras)
        {
            if (cam == strikeCam || cam.targetTexture != null)
            {
                continue;
            }

            swappedCameras.Add(cam);
            cam.enabled = false;

            AudioListener listener = cam.GetComponent<AudioListener>();
            if (listener != null && listener.enabled)
            {
                listener.enabled = false;
                swappedListeners.Add(listener);
            }
        }

        if (swappedCameras.Count == 0)
        {
            Debug.LogWarning("[Bowling] 特写切换：未找到可关闭的玩家相机，玩家可能没有可见画面。", this);
        }

        strikeCam.enabled = true;
        AudioListener strikeListener = strikeCam.GetComponent<AudioListener>();
        if (strikeListener != null)
        {
            strikeListener.enabled = true;
        }
    }

    private void RestoreDesktopCameras()
    {
        foreach (Camera cam in swappedCameras)
        {
            if (cam != null)
            {
                cam.enabled = true;
            }
        }
        foreach (AudioListener listener in swappedListeners)
        {
            if (listener != null)
            {
                listener.enabled = true;
            }
        }
        swappedCameras.Clear();
        swappedListeners.Clear();

        if (strikeCam != null)
        {
            strikeCam.enabled = false;
        }
        if (strikeCam != null)
        {
            AudioListener strikeListener = strikeCam.GetComponent<AudioListener>();
            if (strikeListener != null)
            {
                strikeListener.enabled = false;
            }
        }
    }

    private void ShowScoreBanner()
    {
        if (scoreBanner == null)
        {
            return;
        }

        int total = gameManager != null ? gameManager.TotalScore : 0;
        SetText(bannerMainText, scoredPins > 0 ? $"击倒 {scoredPins} 个" : "未击倒球瓶");
        SetText(bannerSubText, $"第 {scoredRound} 轮 · 累计 {total:000} 分");

        scoreBanner.SetActive(true);
        StartCoroutine(BannerPop());
    }

    private IEnumerator BannerPop()
    {
        const float duration = 0.25f;
        const float startScale = 0.55f;
        float elapsed = 0f;

        while (elapsed < duration && scoreBanner.activeSelf)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            // easeOutBack：带一点回弹的弹入
            float overshoot = 1.70158f;
            float eased = 1f + (overshoot + 1f) * Mathf.Pow(t - 1f, 3f) + overshoot * Mathf.Pow(t - 1f, 2f);
            scoreBanner.transform.localScale = bannerBaseScale * Mathf.Lerp(startScale, 1f, eased);
            yield return null;
        }

        if (scoreBanner.activeSelf)
        {
            scoreBanner.transform.localScale = bannerBaseScale;
        }
    }

    private static void SetText(TMP_Text label, string value)
    {
        if (label != null)
        {
            label.text = value;
        }
    }
}
