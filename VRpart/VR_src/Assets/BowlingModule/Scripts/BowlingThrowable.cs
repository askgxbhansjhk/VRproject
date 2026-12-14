using UnityEngine;
using Valve.VR.InteractionSystem;

public class BowlingThrowable : Throwable
{
    [SerializeField] private BowlingScore bowlingScore;

    private BowlingBallRack rack;
    private Hand rayHand;
    private int selectedFrame;
    private Vector3 buttonVelocity;
    private Vector3 buttonAngularVelocity;

    private bool CanGrabBall => rack != null ? rack.CanTake(rigidbody) :
        bowlingScore == null || bowlingScore.CanBeginShot;

    public void ConfigureRack(BowlingBallRack owner, BowlingScore scoring)
    {
        rack = owner;
        bowlingScore = scoring;
    }

    public bool CanRayGrab => rack != null && CanGrabBall && !attached;

    public void RayGrab(Hand hand)
    {
        if (!CanRayGrab || hand == null || hand.currentAttachedObject != null) return;
        rayHand = hand;
        selectedFrame = Time.frameCount;
        hand.AttachObject(gameObject, GrabTypes.Scripted,
            attachmentFlags | Hand.AttachmentFlags.ParentToHand | Hand.AttachmentFlags.SnapOnAttach |
            Hand.AttachmentFlags.TurnOnKinematic, attachmentOffset);
        if (hand.currentAttachedObject != gameObject)
        {
            rayHand = null;
        }
        else
        {
            hand.HideGrabHint();
            rack.NotifyGrab(rigidbody);
        }
    }

    public void ThrowFromHand(Hand hand)
    {
        if (rayHand != hand || !attached || Time.frameCount == selectedFrame) return;
        if (hand.noSteamVRFallbackCamera)
        {
            buttonVelocity = Vector3.forward * 4f;
            buttonAngularVelocity = Vector3.zero;
        }
        else if (hand.trackedObject != null && hand.trackedObject.isValid)
        {
            GetReleaseVelocities(hand, out buttonVelocity, out buttonAngularVelocity);
        }
        else
        {
            buttonVelocity = buttonAngularVelocity = Vector3.zero;
        }

        if (buttonVelocity.z < .55f)
        {
            var aim = Vector3.ProjectOnPlane(hand.transform.forward, Vector3.up).normalized;
            buttonVelocity = (aim.z > .2f ? aim : Vector3.forward) * 4f;
        }

        if (rack.TryThrow(rigidbody, buttonVelocity))
            hand.DetachObject(gameObject, restoreOriginalParent);
    }

    public void CancelRayHold()
    {
        if (rayHand != null && attached) rayHand.DetachObject(gameObject, restoreOriginalParent);
    }

    protected override void HandAttachedUpdate(Hand hand)
    {
        // A ray selection remains attached when the selection button is released.
        if (rayHand == hand)
        {
            onHeldUpdate?.Invoke(hand);
            return;
        }

        base.HandAttachedUpdate(hand);
    }

    protected override void OnHandHoverBegin(Hand hand)
    {
        if (rack == null && CanGrabBall)
        {
            base.OnHandHoverBegin(hand);
        }
    }

    protected override void HandHoverUpdate(Hand hand)
    {
        if (rack == null && CanGrabBall)
        {
            base.HandHoverUpdate(hand);
        }
    }

    public override void GetReleaseVelocities(
        Hand hand, out Vector3 velocity, out Vector3 angularVelocity)
    {
        base.GetReleaseVelocities(hand, out velocity, out angularVelocity);

        // 球道是水平的，松手时只保留左右和前后的速度。
        velocity.y = 0f;
    }

    protected override void OnDetachedFromHand(Hand hand)
    {
        if (rack != null)
        {
            bool launched = rack.IsShotBall(rigidbody);
            if (!launched) rack.NotifyUnthrownDetach(rigidbody);
            attached = false;
            rayHand = null;
            onDetachFromHand?.Invoke();
            hand.HoverUnlock(null);
            rigidbody.interpolation = hadInterpolation;
            if (velocityEstimator != null) velocityEstimator.FinishEstimatingVelocity();
            rigidbody.velocity = launched ? buttonVelocity : Vector3.zero;
            rigidbody.angularVelocity = launched ? buttonAngularVelocity : Vector3.zero;
            return;
        }

        // SteamVR 换手时也会触发脱离，先确认玩家松开了抓球键。
        bool releasedByPlayer = attached && hand.IsGrabEnding(gameObject);

        bool allowThrow = !releasedByPlayer || bowlingScore == null || bowlingScore.TryBeginShot();
        base.OnDetachedFromHand(hand);

        // 例如玩家拿球时结束了本局，松手时让球自然落下。
        if (!allowThrow && !rigidbody.isKinematic)
        {
            rigidbody.velocity = Vector3.zero;
            rigidbody.angularVelocity = Vector3.zero;
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!isActiveAndEnabled || attached || bowlingScore == null || (rack != null && !rack.IsShotBall(rigidbody)))
        {
            return;
        }

        bowlingScore.NotifyBallCollision(collision);
    }
}
