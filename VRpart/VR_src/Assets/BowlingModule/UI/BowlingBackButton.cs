using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 返回按钮的最小实现：切回模块选择主场景。
/// 只负责响应 UI 点击，不含任何玩法逻辑；若项目另有指定的场景切换脚本，
/// 直接在 Button.OnClick 里替换目标即可，无需改动本文件。
/// MainMenu 已登记在 EditorBuildSettings 中（由 MainMenuBuilder 置顶）。
/// </summary>
public class BowlingBackButton : MonoBehaviour
{
    [SerializeField] private string sceneName = "MainMenu";

    public void GoToStartScene()
    {
        if (!string.IsNullOrEmpty(sceneName))
        {
            SceneManager.LoadScene(sceneName);
        }
    }
}
