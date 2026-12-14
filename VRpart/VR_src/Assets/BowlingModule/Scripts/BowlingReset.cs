using System.Collections.Generic;
using UnityEngine;
using Valve.VR;
using Valve.VR.InteractionSystem;

public class BowlingReset : MonoBehaviour
{
    [SerializeField] private SteamVR_Action_Boolean vrResetAction;
    [SerializeField] private BowlingGameManager gameManager;

    private BowlingScore bowlingScore;
    private readonly Dictionary<Rigidbody, Pose> startingPoses =
        new Dictionary<Rigidbody, Pose>();

    private void Awake()
    {
        bowlingScore = GetComponent<BowlingScore>();

        SaveStartingPoses("Ball");
        SaveStartingPoses("Pin");
    }

    public void RegisterLanePins(BowlingLane lane)
    {
        foreach (var pin in lane.Pins)
            if (!startingPoses.ContainsKey(pin)) startingPoses.Add(pin, new Pose(pin.position, pin.rotation));
    }

    private void OnEnable()
    {
        if (gameManager != null)
        {
            gameManager.ShotScored += OnShotScored;
        }
    }

    private void OnDisable()
    {
        if (gameManager != null)
        {
            gameManager.ShotScored -= OnShotScored;
        }
    }

    public void BindGameManager(BowlingGameManager manager)
    {
        if (gameManager == manager)
        {
            return;
        }

        if (gameManager != null)
        {
            gameManager.ShotScored -= OnShotScored;
        }

        gameManager = manager;
        if (gameManager != null && isActiveAndEnabled)
        {
            gameManager.ShotScored += OnShotScored;
        }
    }

    private void SaveStartingPoses(string objectTag)
    {
        foreach (GameObject item in GameObject.FindGameObjectsWithTag(objectTag))
        {
            if (item.TryGetComponent<Rigidbody>(out Rigidbody body))
            {
                startingPoses.Add(body, new Pose(body.position, body.rotation));
            }
        }
    }

    private void Update()
    {
        if (SteamVR_Input.initialized && gameManager != null && vrResetAction == null)
        {
            vrResetAction = SteamVR_Input.GetBooleanAction("default", "PressButton");
        }

        bool vrResetPressed = SteamVR_Input.initialized &&
            vrResetAction != null &&
            vrResetAction.GetStateDown(SteamVR_Input_Sources.Any);

        if (Input.GetKeyDown(KeyCode.R) || vrResetPressed)
        {
            ResetShot();
        }
    }

    public void ResetShot()
    {
        if (gameManager != null)
        {
            gameManager.EndGame();
            return;
        }

        StartNewGame();
    }

    public void StartNewGame()
    {
        var lane = gameManager != null ? gameManager.ActiveLane : null;
        if (lane != null)
        {
            if (lane.Rack.HasHeldBall) return;
            RegisterLanePins(lane);
            lane.Rack.ResetStock();
        }

        foreach (Rigidbody body in startingPoses.Keys)
        {
            if (IsBallHeld(body))
            {
                return;
            }
        }

        RestoreObjects(true);
        bowlingScore.ResetScore();

        if (gameManager != null)
        {
            gameManager.StartGame();
        }
    }

    private void OnShotScored(int round, int shot, int knockedPins)
    {
        if (gameManager.CurrentRound > round)
        {
            RestoreObjects(true);
            return;
        }

        if (shot == 1 && knockedPins < BowlingGameManager.PinsPerRound)
        {
            foreach (Rigidbody pin in bowlingScore.KnockedPinsThisShot)
            {
                pin.gameObject.SetActive(false);
            }

            RestoreObjects(false);
        }
    }

    private void RestoreObjects(bool restoreHiddenPins)
    {
        var lane = gameManager != null ? gameManager.ActiveLane : null;
        foreach (var entry in startingPoses)
        {
            Rigidbody body = entry.Key;
            if (lane != null && System.Array.IndexOf(lane.Pins, body) < 0) continue;
            if ((!restoreHiddenPins && !body.gameObject.activeSelf) || IsBallHeld(body))
            {
                continue;
            }

            Pose startingPose = entry.Value;
            if (!body.gameObject.activeSelf)
            {
                // 瓶子在隐藏时先摆正 Transform，启用后再同步刚体。
                body.transform.SetPositionAndRotation(startingPose.position, startingPose.rotation);
                body.gameObject.SetActive(true);
            }

            body.position = startingPose.position;
            body.rotation = startingPose.rotation;
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        Physics.SyncTransforms();
    }

    private bool IsBallHeld(Rigidbody body)
    {
        return body.CompareTag("Ball") &&
            body.TryGetComponent<Interactable>(out Interactable ball) &&
            ball.attachedToHand != null;
    }
}
