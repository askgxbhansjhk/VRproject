using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Valve.VR.InteractionSystem;

public class BowlingThrowable : Throwable
{
    [SerializeField] private BowlingScore bowlingScore;

    private bool CanGrabBall => bowlingScore == null || bowlingScore.CanBeginShot;

    protected override void OnHandHoverBegin(Hand hand)
    {
        if (CanGrabBall)
        {
            base.OnHandHoverBegin(hand);
        }
    }

    protected override void HandHoverUpdate(Hand hand)
    {
        if (CanGrabBall)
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
        if (!isActiveAndEnabled || attached || bowlingScore == null)
        {
            return;
        }

        bowlingScore.NotifyBallCollision(collision);
    }
}
