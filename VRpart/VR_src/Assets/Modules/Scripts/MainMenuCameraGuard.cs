using UnityEngine;

/// <summary>
/// 主场景的桌面相机守卫：若场景里出现其他活动相机（例如 SteamVR 头显相机），
/// 自动关闭自己，避免双相机叠加渲染与音频监听冲突，兼容 VR / 桌面两种运行方式。
/// </summary>
public class MainMenuCameraGuard : MonoBehaviour
{
    [SerializeField] private float checkInterval = 1f;

    private float nextCheck;

    private void Update()
    {
        if (Time.time < nextCheck)
        {
            return;
        }
        nextCheck = Time.time + checkInterval;

        Camera self = GetComponent<Camera>();
        if (self == null)
        {
            return;
        }

        foreach (Camera camera in Camera.allCameras)
        {
            if (camera != self && camera.targetTexture == null)
            {
                gameObject.SetActive(false);
                return;
            }
        }
    }
}
