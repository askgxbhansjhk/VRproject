using System.Collections;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using TMPro;

public class BowlingScore : MonoBehaviour
{
    public TMP_Text scoreText;

    [SerializeField] private BowlingGameManager gameManager;
    [SerializeField] private Rigidbody ballBody;
    [SerializeField, FormerlySerializedAs("noHitTimeout")] private float shotTimeout = 15f;
    [SerializeField] private float pinOutOfLaneHeight = -0.5f;

    private const float PinTiltTolerance = 1f;
    private const float PinSettleTime = 1f;
    private const float PinRackMargin = 0.5f;
    private const float BallStoppedSpeed = 0.1f;

    private readonly List<Rigidbody> knockedPinsThisShot = new List<Rigidbody>();
    private Bounds pinRackBounds;
    private bool hasPinRack;
    private bool waitingForPinHit;
    private Coroutine pinSettlement;
    private float shotDeadline;

    public IReadOnlyList<Rigidbody> KnockedPinsThisShot => knockedPinsThisShot;
    public bool CanBeginShot =>
        isActiveAndEnabled && !waitingForPinHit && pinSettlement == null &&
        (gameManager == null || gameManager.CanBeginShot);

    private void Awake()
    {
        if (ballBody == null)
        {
            GameObject ball = GameObject.FindGameObjectWithTag("Ball");
            if (ball != null)
            {
                ballBody = ball.GetComponent<Rigidbody>();
            }
        }

        RefreshPinBounds();
    }

    private void RefreshPinBounds()
    {
        var pins = CurrentPins().ToArray();
        hasPinRack = pins.Length > 0;
        if (pins.Length == 0)
        {
            return;
        }

        pinRackBounds = new Bounds(pins[0].transform.position, Vector3.zero);
        foreach (Rigidbody pin in pins)
        {
            pinRackBounds.Encapsulate(pin.transform.position);
        }

        pinRackBounds.Expand(2f * PinRackMargin);
    }

    private IEnumerable<Rigidbody> CurrentPins()
    {
        if (gameManager != null && gameManager.ActiveLane != null)
            return gameManager.ActiveLane.Pins.Where(pin => pin && pin.gameObject.activeInHierarchy);

        return GameObject.FindGameObjectsWithTag("Pin")
            .Select(pin => pin.GetComponent<Rigidbody>()).Where(pin => pin != null);
    }

    private void OnEnable()
    {
        if (gameManager != null)
        {
            gameManager.GameEnded += CancelPendingShot;
        }
    }

    private void OnDisable()
    {
        if (gameManager != null)
        {
            gameManager.GameEnded -= CancelPendingShot;
        }

        CancelPendingShot();
    }

    public void BindGameManager(BowlingGameManager manager)
    {
        if (gameManager == manager)
        {
            return;
        }

        if (gameManager != null)
        {
            gameManager.GameEnded -= CancelPendingShot;
        }

        gameManager = manager;
        if (gameManager != null && isActiveAndEnabled)
        {
            gameManager.GameEnded += CancelPendingShot;
        }
    }

    private void Start()
    {
        ShowScoreText("请投球");
    }

    public void BeginShot()
    {
        TryBeginShot();
    }

    public bool TryBeginShot() => TryBeginShot(null);

    public bool TryBeginShot(Rigidbody releasedBall)
    {
        if (!CanBeginShot)
        {
            return false;
        }

        if (gameManager != null && !gameManager.TryBeginShot())
        {
            return false;
        }

        if (releasedBall != null) ballBody = releasedBall;
        if (ballBody != null && ballBody.TryGetComponent(out BowlingPhysicsAudio ballAudio))
        {
            ballAudio.BeginRollingShot();
        }

        knockedPinsThisShot.Clear();
        waitingForPinHit = true;
        shotDeadline = Time.time + shotTimeout;
        ShowScoreText("结算中…");
        return true;
    }

    private void Update()
    {
        if (Time.time < shotDeadline)
        {
            return;
        }

        if (waitingForPinHit)
        {
            FinishMiss();
        }
        else if (pinSettlement != null)
        {
            FinishShot();
        }
    }

    public void NotifyBallCollision(Collision collision)
    {
        if (!waitingForPinHit)
        {
            return;
        }

        Rigidbody otherBody = collision.rigidbody;
        if (otherBody != null && CurrentPins().Contains(otherBody))
        {
            NotifyPinHit(otherBody.position);
            return;
        }

        string colliderName = collision.collider.gameObject.name;
        if (IsGutterCollider(colliderName))
        {
            // 还没碰到任何球瓶就进了凹槽：直接结束本次投球，记 0 分。
            FinishOutOfBounds();
            return;
        }

        if (colliderName == "BackWall")
        {
            FinishMiss();
        }
    }

    private static bool IsGutterCollider(string colliderName)
    {
        return colliderName == "GutterLeft" || colliderName == "GutterRight" ||
            colliderName == "SideDeckLeft" || colliderName == "SideDeckRight" ||
            colliderName == "GutterEnd";
    }

    private void FinishMiss()
    {
        CompleteShot(0);
    }

    private void FinishOutOfBounds()
    {
        CompleteShot(0, "出界");
    }

    public void NotifyPinHit()
    {
        NotifyPinHit(null);
    }

    private void NotifyPinHit(Vector3? hitPosition)
    {
        if (!waitingForPinHit)
        {
            return;
        }

        waitingForPinHit = false;

        var pins = CurrentPins().ToArray();

        if (gameManager != null && hitPosition.HasValue)
        {
            gameManager.PlayPinCrash(hitPosition.Value, pins.Length);
        }

        pinSettlement = StartCoroutine(WaitForPinsToSettle(pins));
    }

    private int CountKnockedPins(List<Rigidbody> knockedPins = null)
    {
        int count = 0;

        foreach (Rigidbody pin in CurrentPins())
        {
            float tilt = Vector3.Angle(pin.transform.up, Vector3.up);
            if (HasPinFallenOffLane(pin.transform) || tilt >= 45f)
            {
                count++;
                knockedPins?.Add(pin);
            }
        }

        return count;
    }

    private void CapturePinTilts(Rigidbody[] pins, float[] tilts)
    {
        for (int i = 0; i < pins.Length; i++)
        {
            tilts[i] = Vector3.Angle(pins[i].transform.up, Vector3.up);
        }
    }

    private bool ArePinTiltsStable(Rigidbody[] pins, float[] startingTilts)
    {
        for (int i = 0; i < pins.Length; i++)
        {
            Transform pin = pins[i].transform;
            if (HasPinFallenOffLane(pin))
            {
                continue;
            }

            float tilt = Vector3.Angle(pin.up, Vector3.up);
            if (Mathf.Abs(tilt - startingTilts[i]) > PinTiltTolerance)
            {
                return false;
            }
        }

        return true;
    }

    private bool HasPinFallenOffLane(Transform pin)
    {
        return pin.position.y < pinOutOfLaneHeight;
    }

    private IEnumerator WaitForPinsToSettle(Rigidbody[] pins)
    {
        float stableTime = 0f;
        float[] startingTilts = new float[pins.Length];
        CapturePinTilts(pins, startingTilts);

        while (stableTime < PinSettleTime)
        {
            yield return new WaitForFixedUpdate();

            if (IsBallClearOrSlow() && ArePinTiltsStable(pins, startingTilts))
            {
                stableTime += Time.fixedDeltaTime;
            }
            else
            {
                stableTime = 0f;
                CapturePinTilts(pins, startingTilts);
            }
        }

        pinSettlement = null;
        FinishShot();
    }

    private bool IsBallClearOrSlow()
    {
        if (ballBody == null)
        {
            return false;
        }

        if (ballBody.velocity.sqrMagnitude <= BallStoppedSpeed * BallStoppedSpeed)
        {
            return true;
        }

        Vector3 position = ballBody.position;
        position.y = pinRackBounds.center.y;
        return hasPinRack && !pinRackBounds.Contains(position);
    }

    public void FinishShot()
    {
        knockedPinsThisShot.Clear();
        int knockedPins = CountKnockedPins(knockedPinsThisShot);
        CompleteShot(knockedPins);
    }

    private void CompleteShot(int knockedPins, string resultText = null)
    {
        CancelPendingShot();
        ShowScoreText(resultText ?? $"击倒 {knockedPins} 个");
        if (gameManager != null)
        {
            gameManager.RecordShot(knockedPins);
        }
    }

    private void CancelPendingShot()
    {
        waitingForPinHit = false;

        if (pinSettlement != null)
        {
            StopCoroutine(pinSettlement);
            pinSettlement = null;
        }
    }

    public void ResetScore()
    {
        CancelPendingShot();
        RefreshPinBounds();
        knockedPinsThisShot.Clear();
        ShowScoreText("请投球");
    }

    private void ShowScoreText(string value)
    {
        if (scoreText != null)
        {
            scoreText.text = value;
        }
    }

    [ContextMenu("测试倒瓶计数")]
    private void TestPinCount()
    {
        Debug.Log($"击倒 {CountKnockedPins()} 个");
    }
}


