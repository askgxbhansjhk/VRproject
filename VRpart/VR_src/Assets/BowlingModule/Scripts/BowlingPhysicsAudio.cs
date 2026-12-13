using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[DisallowMultipleComponent]
public class BowlingPhysicsAudio : MonoBehaviour
{
    [Header("物体类型")]
    [Tooltip("球勾选，瓶子不勾选。挂在 Rigidbody 所在的物体上。")]
    [SerializeField] private bool isBall = true;

    [Header("音效")]
    [Tooltip("纯滚动声，需要适合循环播放；瓶子可以不填。")]
    [SerializeField] private AudioClip rollingClip;
    [Tooltip("球或瓶子撞到球道、地板、墙壁等普通表面的声音。")]
    [SerializeField] private AudioClip groundImpactClip;
    [Tooltip("球撞瓶、瓶撞瓶时的短撞击声。")]
    [SerializeField] private AudioClip pinImpactClip;
    [Tooltip("撞到凹槽侧面（GutterLeft/GutterRight/SideDeckLeft/SideDeckRight）时播放。")]
    [SerializeField] private AudioClip sideGutterClip;
    [Tooltip("撞到凹槽正前方端面（GutterEnd）时播放。")]
    [SerializeField] private AudioClip endGutterClip;

    [Header("滚动声音")]
    [Tooltip("只有接触这些层的静态或运动学物体，才播放滚动声。")]
    [SerializeField] private LayerMask rollingLayers = ~0;
    [SerializeField, Min(0f)] private float minimumRollingSpeed = 0.15f;
    [SerializeField, Min(0.01f)] private float fullRollingSpeed = 6f;
    [SerializeField, Range(0f, 1f)] private float rollingVolume = 0.5f;

    [Header("碰撞声音")]
    [SerializeField, Min(0f)] private float minimumImpactSpeed = 0.4f;
    [SerializeField, Min(0.01f)] private float fullImpactSpeed = 6f;
    [Tooltip("普通撞击（地面、墙壁、球瓶）的音量。")]
    [SerializeField, Range(0f, 1f)] private float impactVolume = 0.8f;
    [Tooltip("撞进凹槽时的音量，瓶子可以设得比球小。")]
    [SerializeField, Range(0f, 1f)] private float gutterImpactVolume = 0.8f;
    [SerializeField, Min(0f)] private float impactInterval = 0.1f;

    [Header("3D 声音距离")]
    [SerializeField, Min(0.01f)] private float minimumDistance = 2f;
    [SerializeField, Min(0.01f)] private float maximumDistance = 25f;

    private Rigidbody body;
    private AudioSource rollingSource;
    private AudioSource impactSource;
    private float lastGroundContactTime = float.NegativeInfinity;
    private Vector3 groundNormal = Vector3.up;
    private float nextImpactTime;
    private float nextSideGutterImpactTime;
    private float nextEndGutterImpactTime;
    private bool rollingInterrupted;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();

        // 两个声源分别负责循环滚动声和单次撞击声，互不打断。
        rollingSource = CreateAudioSource();
        rollingSource.loop = true;
        rollingSource.volume = 0f;
        impactSource = CreateAudioSource();
    }

    private AudioSource CreateAudioSource()
    {
        AudioSource source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.dopplerLevel = 0f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = Mathf.Max(0.01f, minimumDistance);
        source.maxDistance = Mathf.Max(source.minDistance, maximumDistance);
        return source;
    }

    private void Update()
    {
        if (!isBall || rollingClip == null || body.isKinematic)
        {
            StopRolling();
            return;
        }

        bool grounded = Time.fixedTime - lastGroundContactTime <=
            Time.fixedDeltaTime * 1.5f;
        float speed = Vector3.ProjectOnPlane(body.velocity, groundNormal).magnitude;
        float targetVolume = 0f;

        if (!rollingInterrupted && grounded && !body.IsSleeping() && speed > minimumRollingSpeed)
        {
            float intensity = Mathf.Clamp01(speed / Mathf.Max(fullRollingSpeed, 0.01f));
            targetVolume = rollingVolume * intensity;
            rollingSource.pitch = Mathf.Lerp(0.82f, 1f, intensity);
        }

        rollingSource.volume = Mathf.MoveTowards(
            rollingSource.volume, targetVolume, Time.deltaTime * rollingVolume / 0.12f);

        if (targetVolume > 0f && !rollingSource.isPlaying)
        {
            rollingSource.clip = rollingClip;
            rollingSource.Play();
        }
        else if (targetVolume == 0f && rollingSource.volume <= 0f)
        {
            rollingSource.Stop();
        }
    }

    public void BeginRollingShot()
    {
        rollingInterrupted = false;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (isBall && ((collision.rigidbody != null && collision.rigidbody.CompareTag("Pin"))
            || IsSideGutter(collision.collider.name) || collision.collider.name == "GutterEnd"))
        {
            rollingInterrupted = true;
        }

        RecordGroundContact(collision);
        PlayImpact(collision);
    }

    private void OnCollisionStay(Collision collision)
    {
        RecordGroundContact(collision);
    }

    private void RecordGroundContact(Collision collision)
    {
        if (!isBall)
        {
            return;
        }

        Rigidbody otherBody = collision.rigidbody;
        if (otherBody != null && !otherBody.isKinematic)
        {
            return;
        }

        if ((rollingLayers.value & (1 << collision.collider.gameObject.layer)) == 0)
        {
            return;
        }

        for (int i = 0; i < collision.contactCount; i++)
        {
            Vector3 normal = collision.GetContact(i).normal;
            if (Vector3.Dot(normal, Vector3.up) > 0.5f)
            {
                groundNormal = normal;
                lastGroundContactTime = Time.fixedTime;
                return;
            }
        }
    }

    private static bool IsSideGutter(string colliderName)
    {
        // 凹槽底面（GutterLeft/Right）和凹槽外侧壁（SideDeckLeft/Right）都算侧面。
        return colliderName == "GutterLeft" || colliderName == "GutterRight" ||
            colliderName == "SideDeckLeft" || colliderName == "SideDeckRight";
    }

    private void PlayImpact(Collision collision)
    {
        string colliderName = collision.collider.name;
        bool isEndGutter = colliderName == "GutterEnd";
        bool isSideGutter = IsSideGutter(colliderName);
        AudioClip gutterClip = isEndGutter ? endGutterClip
            : isSideGutter ? sideGutterClip : null;
        bool isGutter = gutterClip != null;

        float nextAllowedTime = isEndGutter ? nextEndGutterImpactTime
            : isSideGutter ? nextSideGutterImpactTime : nextImpactTime;
        if (body.isKinematic || Time.time < nextAllowedTime)
        {
            return;
        }

        Rigidbody otherBody = collision.rigidbody;
        BowlingPhysicsAudio other = otherBody != null
            ? otherBody.GetComponent<BowlingPhysicsAudio>() : null;

        // 优先识别另一边脚本的类型；未挂脚本时，使用工程已有的 Ball/Pin 标签。
        GameObject otherObject = otherBody != null
            ? otherBody.gameObject : collision.collider.gameObject;
        bool otherIsBall = other != null ? other.isBall : otherObject.CompareTag("Ball");
        bool otherIsPin = other != null ? !other.isBall : otherObject.CompareTag("Pin");
        bool pinCollision = otherIsPin || (!isBall && otherIsBall);

        AudioClip clip = isGutter ? gutterClip : (pinCollision ? pinImpactClip : groundImpactClip);
        if (clip == null || OtherObjectHandlesImpact(other, pinCollision))
        {
            return;
        }

        float impactSpeed;
        if (isGutter)
        {
            // 凹槽端面是低矮平板，球滚上去时沿法线的速度很小；
            // 改用整体相对速度，保证球滚到槽端也能听到敲击声。
            impactSpeed = collision.relativeVelocity.magnitude;
        }
        else
        {
            impactSpeed = 0f;
            for (int i = 0; i < collision.contactCount; i++)
            {
                float normalSpeed = Mathf.Abs(Vector3.Dot(
                    collision.relativeVelocity, collision.GetContact(i).normal));
                impactSpeed = Mathf.Max(impactSpeed, normalSpeed);
            }
        }

        if (impactSpeed < minimumImpactSpeed)
        {
            return;
        }

        float intensity = Mathf.Clamp01(impactSpeed / Mathf.Max(fullImpactSpeed, 0.01f));
        if (isGutter)
        {
            // 轻碰凹槽也要保持可听度，凹槽音效本身就是短促的撞击声。
            intensity = Mathf.Max(intensity, 0.35f);
        }

        float sourceVolume = isGutter ? gutterImpactVolume : impactVolume;
        impactSource.PlayOneShot(clip, sourceVolume * intensity);

        if (isEndGutter)
        {
            nextEndGutterImpactTime = Time.time + impactInterval;
        }
        else if (isSideGutter)
        {
            nextSideGutterImpactTime = Time.time + impactInterval;
        }
        else
        {
            nextImpactTime = Time.time + impactInterval;
        }
    }

    private bool OtherObjectHandlesImpact(BowlingPhysicsAudio other, bool pinCollision)
    {
        if (other == null || !other.isActiveAndEnabled || other.body.isKinematic)
        {
            return false;
        }

        AudioClip otherClip = pinCollision ? other.pinImpactClip : other.groundImpactClip;
        if (otherClip == null)
        {
            return false;
        }

        // 球撞瓶优先由球播放；瓶撞瓶固定选一边，避免同一次碰撞响两遍。
        if (isBall != other.isBall)
        {
            return other.isBall;
        }

        return other.GetInstanceID() < GetInstanceID();
    }

    private void StopRolling()
    {
        if (rollingSource != null)
        {
            rollingSource.Stop();
            rollingSource.volume = 0f;
        }
    }

    private void OnDisable()
    {
        StopRolling();
        if (impactSource != null)
        {
            impactSource.Stop();
        }

        lastGroundContactTime = float.NegativeInfinity;
        nextImpactTime = 0f;
        nextSideGutterImpactTime = 0f;
        nextEndGutterImpactTime = 0f;
        rollingInterrupted = false;
    }
}
