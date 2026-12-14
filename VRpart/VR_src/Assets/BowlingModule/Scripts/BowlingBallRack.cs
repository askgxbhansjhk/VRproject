using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Events;
using Valve.VR.InteractionSystem;

public sealed class BowlingBallRack : MonoBehaviour
{
    private readonly Dictionary<Rigidbody, Pose> slots = new Dictionary<Rigidbody, Pose>();
    private readonly HashSet<Rigidbody> used = new HashSet<Rigidbody>();
    private BowlingLane lane;
    private BowlingGameManager manager;
    private BowlingScore score;
    private BowlingKinectBridge kinectBridge;
    private Rigidbody inFlight;
    private PhysicMaterial ballContact;
    private PhysicMaterial rackContact;

    internal void Configure(BowlingLane owner, Rigidbody[] balls, BowlingGameManager game,
        BowlingScore scoring, BowlingThrowable template, BowlingKinectBridge bridge)
    {
        lane = owner;
        manager = game;
        score = scoring;
        kinectBridge = bridge;
        var audio = template.GetComponent<BowlingPhysicsAudio>();
        var ballMaterial = template.GetComponent<SphereCollider>().sharedMaterial;
        ballContact = new PhysicMaterial("Bowling ball contact")
        {
            staticFriction = .28f,
            dynamicFriction = .2f,
            bounciness = ballMaterial != null ? ballMaterial.bounciness : 0f,
            bounceCombine = ballMaterial != null ? ballMaterial.bounceCombine : PhysicMaterialCombine.Average,
            frictionCombine = PhysicMaterialCombine.Average
        };
        rackContact = new PhysicMaterial("Ball rack contact")
        {
            staticFriction = .62f,
            dynamicFriction = .48f,
            bounciness = 0f,
            frictionCombine = PhysicMaterialCombine.Average
        };
        foreach (var collider in GetComponentsInChildren<Collider>())
            collider.sharedMaterial = rackContact;

        foreach (var body in balls)
        {
            slots.Add(body, new Pose(body.position, body.rotation));
            body.GetComponent<SphereCollider>().sharedMaterial = ballContact;
            body.gameObject.AddComponent<VelocityEstimator>();
            var ball = body.gameObject.AddComponent<BowlingThrowable>();
            ball.onPickUp = new UnityEvent();
            ball.onDetachFromHand = new UnityEvent();
            ball.attachmentFlags = template.attachmentFlags | Hand.AttachmentFlags.SnapOnAttach;
            ball.releaseVelocityStyle = template.releaseVelocityStyle;
            ball.scaleReleaseVelocity = template.scaleReleaseVelocity;
            ball.restoreOriginalParent = true;
            ball.ConfigureRack(this, scoring);
            if (audio != null)
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(audio), body.gameObject.AddComponent<BowlingPhysicsAudio>());
        }

        manager.ShotScored += OnScored;
        manager.GameEnded += OnGameEnded;
    }

    public bool CanTake(Rigidbody ball)
    {
        return manager.ActiveLane == lane && score.CanBeginShot && slots.ContainsKey(ball) &&
            !used.Contains(ball) && !slots.Keys.Any(IsHeld);
    }

    internal void NotifyGrab(Rigidbody ball) => kinectBridge?.BeginGrab(lane, ball);

    internal void NotifyUnthrownDetach(Rigidbody ball) => kinectBridge?.CancelGrab(ball);

    public bool TryThrow(Rigidbody ball, Vector3 velocity)
    {
        if (manager.ActiveLane != lane || !slots.ContainsKey(ball) || used.Contains(ball) ||
            velocity.z < .55f || Mathf.Abs(ball.position.x - lane.LaunchPosition.x) > 1.37f)
            return false;
        if (!score.TryBeginShot(ball)) return false;

        used.Add(ball);
        inFlight = ball;
        kinectBridge?.EndAtRelease(ball);
        return true;
    }

    public bool IsShotBall(Rigidbody ball) => inFlight == ball;

    public bool HasHeldBall => slots.Keys.Any(IsHeld);

    public void ResetStock()
    {
        if (HasHeldBall) return;
        foreach (var ball in slots.Keys) RestoreBall(ball);
        used.Clear();
        inFlight = null;
        Physics.SyncTransforms();
    }

    private void OnScored(int round, int shot, int knockedPins)
    {
        if (!inFlight) return;
        if (used.Count == slots.Count) ResetStock();
        else RetireShotBall();
    }

    private void OnGameEnded()
    {
        RetireShotBall();
        foreach (var ball in slots.Keys.Where(IsHeld))
        {
            ball.GetComponent<BowlingThrowable>().CancelRayHold();
            if (!IsHeld(ball)) RestoreBall(ball);
        }
    }

    private void RetireShotBall()
    {
        if (!inFlight) return;
        inFlight.gameObject.SetActive(false);
        inFlight = null;
    }

    private void RestoreBall(Rigidbody ball)
    {
        Pose slot = slots[ball];
        ball.transform.SetPositionAndRotation(slot.position, slot.rotation);
        ball.gameObject.SetActive(true);
        ball.position = slot.position;
        ball.rotation = slot.rotation;
        ball.velocity = Vector3.zero;
        ball.angularVelocity = Vector3.zero;
    }

    private static bool IsHeld(Rigidbody body) =>
        body.TryGetComponent<Interactable>(out var interactable) && interactable.attachedToHand != null;

    private void OnDestroy()
    {
        if (ballContact != null) Destroy(ballContact);
        if (rackContact != null) Destroy(rackContact);
        if (!manager) return;
        manager.ShotScored -= OnScored;
        manager.GameEnded -= OnGameEnded;
    }
}

