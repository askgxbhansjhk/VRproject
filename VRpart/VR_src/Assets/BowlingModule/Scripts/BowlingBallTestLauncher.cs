using System.Collections;
using System.Collections.Generic;
using UnityEngine;


public class BowlingBallTestLauncher : MonoBehaviour
{
    [SerializeField] private float launchSpeed = 4f;
    [SerializeField] private BowlingScore bowlingScore;

    private Rigidbody ballBody;

    private void Awake()
    {
        ballBody = GetComponent<Rigidbody>();
    }

    private void Update()
    {
        if (!Input.GetKeyDown(KeyCode.Space))
        {
            return;
        }

        if (bowlingScore != null && !bowlingScore.TryBeginShot())
        {
            return;
        }

        ballBody.velocity = Vector3.forward * launchSpeed;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (isActiveAndEnabled && bowlingScore != null)
        {
            bowlingScore.NotifyBallCollision(collision);
        }
    }
}
