using UnityEngine;

/// <summary>
/// 悬浮面板：轻微上下浮动 + 缓幅左右摇摆，营造"反重力悬浮"的存在感。
/// 挂在世界空间 Canvas 上即可，基座位姿取 Awake 时的局部位姿，运行时无副作用。
/// </summary>
public class FloatingPanel : MonoBehaviour
{
    [SerializeField] private float bobAmplitude = 0.015f;   // 上下浮动幅度（米）
    [SerializeField] private float bobSpeed = 0.7f;         // 上下浮动角速度（弧度/秒）
    [SerializeField] private float swayDegrees = 0.4f;      // 左右摇摆角度（度）
    [SerializeField] private float swaySpeed = 0.45f;       // 左右摇摆角速度（弧度/秒）

    private Vector3 baseLocalPosition;
    private Quaternion baseLocalRotation;

    private void Awake()
    {
        baseLocalPosition = transform.localPosition;
        baseLocalRotation = transform.localRotation;
    }

    private void Update()
    {
        transform.localPosition = baseLocalPosition +
            Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobAmplitude);
        transform.localRotation = baseLocalRotation *
            Quaternion.Euler(0f, Mathf.Sin(Time.time * swaySpeed) * swayDegrees, 0f);
    }
}
