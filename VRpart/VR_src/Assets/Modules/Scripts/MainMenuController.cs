using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Valve.VR;
using Valve.VR.InteractionSystem;

/// <summary>
/// 主场景模块选择控制器：体验模块 / 学习模块 各含若干场景入口。
/// 按钮由 MainMenuBuilder 接线（按场景名进入）；未开放的入口点击后给"敬请期待"提示。
/// 交互同时支持鼠标与 SteamVR 手柄：手柄射线与 BowlingUIState 的菜单射线同一套接口
/// （LineRenderer 射线、悬停按钮绿色/普通青色、最近按钮判定、扣动扳机点击）。
/// </summary>
public class MainMenuController : MonoBehaviour
{
    /// <summary>射线未命中任何按钮时的显示长度（米）。</summary>
    private const float MenuRayLength = 10f;

    [Serializable]
    public class SceneEntry
    {
        public string displayName = "保龄球";
        public string sceneName = "BowlingMain";
        [TextArea] public string description = "";
        public bool available = true;
    }

    [Serializable]
    public class ModuleEntry
    {
        public string moduleTitle = "体验模块";
        public string subtitle = "";
        public List<SceneEntry> scenes = new List<SceneEntry>();
    }

    [Header("模块数据（由 MainMenuBuilder 填充）")]
    [SerializeField] private List<ModuleEntry> modules = new List<ModuleEntry>();

    [Header("页面（由 MainMenuBuilder 接线）")]
    [SerializeField] private GameObject welcomePage;
    [SerializeField] private GameObject[] modulePages = new GameObject[0];

    [Header("场景引用")]
    [SerializeField] private TMP_Text hintText;
    [SerializeField] private string defaultHint = "指向卡片并扣动扳机 · 或鼠标点击";

    private Camera eventCam;
    private Button[] sceneButtons = new Button[0];
    private Coroutine hintRoutine;
    private Coroutine pageTransition;
    private Color hintBaseColor = Color.white;
    private bool sceneLoading;
    private LineRenderer leftMenuRay;
    private LineRenderer rightMenuRay;
    private Material menuRayMaterial;

    private void Start()
    {
        sceneButtons = GetComponentsInChildren<Button>(true);
        eventCam = FindEventCamera();
        if (hintText != null)
        {
            hintBaseColor = hintText.color;
            hintText.text = defaultHint;
        }
        SetPageImmediate(welcomePage);
    }

    // ———————————————————————— 页面导航 ————————————————————————

    /// <summary>欢迎页 → 指定模块页（体验=0，学习=1）。</summary>
    public void SelectModule(int index)
    {
        if (index < 0 || index >= modulePages.Length || modulePages[index] == null)
        {
            return;
        }
        ShowPage(modulePages[index]);
    }

    /// <summary>模块页 → 欢迎页。</summary>
    public void ShowWelcomePage()
    {
        ShowPage(welcomePage);
    }

    /// <summary>预留位点击：只提示，不跳转。</summary>
    public void ShowComingSoon()
    {
        ShowHint("该场景筹备中 · 敬请期待");
    }

    private GameObject FindActivePage()
    {
        if (welcomePage != null && welcomePage.activeSelf)
        {
            return welcomePage;
        }
        foreach (GameObject page in modulePages)
        {
            if (page != null && page.activeSelf)
            {
                return page;
            }
        }
        return null;
    }

    /// <summary>不播动画地直接切到指定页（初始化用）。</summary>
    private void SetPageImmediate(GameObject page)
    {
        SetPageActive(welcomePage, page == welcomePage);
        foreach (GameObject modulePage in modulePages)
        {
            SetPageActive(modulePage, modulePage == page);
        }
        if (page != null)
        {
            CanvasGroup group = page.GetComponent<CanvasGroup>();
            if (group != null) group.alpha = 1f;
            page.transform.localScale = Vector3.one;
        }
    }

    /// <summary>翻页：旧页淡出缩小 → 新页放大淡入。</summary>
    private void ShowPage(GameObject target)
    {
        if (target == null || pageTransition != null)
        {
            return;
        }
        pageTransition = StartCoroutine(PageFlipRoutine(target));
    }

    private IEnumerator PageFlipRoutine(GameObject target)
    {
        GameObject current = FindActivePage();
        if (current == target)
        {
            pageTransition = null;
            yield break;
        }

        // 旧页淡出 + 轻微缩小
        if (current != null)
        {
            CanvasGroup group = current.GetComponent<CanvasGroup>();
            Transform tf = current.transform;
            const float outTime = 0.12f;
            float t = 0f;
            while (t < outTime)
            {
                t += Time.deltaTime;
                float k = 1f - Mathf.Clamp01(t / outTime);
                if (group != null) group.alpha = k;
                tf.localScale = Vector3.one * Mathf.Lerp(0.94f, 1f, k);
                yield return null;
            }
            current.SetActive(false);
        }

        // 新页淡入 + 放大
        SetPageActive(target, true);
        CanvasGroup targetGroup = target.GetComponent<CanvasGroup>();
        Transform targetTf = target.transform;
        const float inTime = 0.15f;
        float elapsed = 0f;
        while (elapsed < inTime)
        {
            elapsed += Time.deltaTime;
            float k = Mathf.Clamp01(elapsed / inTime);
            if (targetGroup != null) targetGroup.alpha = k;
            targetTf.localScale = Vector3.one * Mathf.Lerp(0.96f, 1f, k);
            yield return null;
        }
        if (targetGroup != null) targetGroup.alpha = 1f;
        targetTf.localScale = Vector3.one;

        pageTransition = null;
    }

    private static void SetPageActive(GameObject page, bool active)
    {
        if (page != null && page.activeSelf != active)
        {
            page.SetActive(active);
        }
    }

    /// <summary>按钮回调：按场景名进入；未开放入口给出提示反馈。</summary>
    public void EnterSceneByName(string sceneName)
    {
        if (sceneLoading || string.IsNullOrEmpty(sceneName))
        {
            return;
        }

        SceneEntry entry = null;
        foreach (ModuleEntry module in modules)
        {
            foreach (SceneEntry scene in module.scenes)
            {
                if (scene.sceneName == sceneName)
                {
                    entry = scene;
                    break;
                }
            }
            if (entry != null)
            {
                break;
            }
        }

        if (entry == null)
        {
            Debug.LogWarning("[MainMenu] 未登记的入口: " + sceneName, this);
            return;
        }

        if (!entry.available)
        {
            ShowHint($"{entry.displayName} · 敬请期待");
            return;
        }

        sceneLoading = true;
        SceneManager.LoadScene(sceneName);
    }

    private void Update()
    {
        if (sceneLoading)
        {
            HideMenuRays();
            return;
        }

        if (eventCam == null)
        {
            eventCam = FindEventCamera();
            return;
        }

        if (Input.GetMouseButtonDown(0) &&
            TryClick(eventCam.ScreenPointToRay(Input.mousePosition)))
        {
            return;
        }

        if (SteamVR_Input.initialized)
        {
            Player player = Player.instance;
            if (player != null)
            {
                UpdateMenuHand(player.leftHand, ref leftMenuRay);
                UpdateMenuHand(player.rightHand, ref rightMenuRay);
                return;
            }
        }

        HideMenuRays();
    }

    /// <summary>
    /// 与 BowlingUIState.UpdateMenuHand 相同的手柄射线接口：
    /// 有效性检查 → 最近按钮判定 → 绿/青射线反馈 → 扣动扳机点击。
    /// </summary>
    private void UpdateMenuHand(Hand hand, ref LineRenderer line)
    {
        if (hand == null || !hand.isActiveAndEnabled || hand.trackedObject == null ||
            !hand.trackedObject.isValid)
        {
            if (line != null) line.enabled = false;
            return;
        }

        Ray ray = new Ray(hand.transform.position, hand.transform.forward);
        Button target = FindMenuButton(ray, out float distance);
        if (line == null)
        {
            line = CreateMenuRay(hand.transform);
        }

        if (line != null)
        {
            Color color = target != null ? Color.green : Color.cyan;
            line.enabled = true;
            line.startColor = color;
            line.endColor = color;
            line.SetPosition(0, ray.origin);
            line.SetPosition(1, ray.GetPoint(distance));
        }

        if (target != null && hand.uiInteractAction != null &&
            hand.uiInteractAction.GetStateDown(hand.handType))
        {
            target.onClick.Invoke();
        }
    }

    private LineRenderer CreateMenuRay(Transform hand)
    {
        if (menuRayMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                return null;
            }
            menuRayMaterial = new Material(shader);
        }

        GameObject pointer = new GameObject("MainMenuRay");
        pointer.transform.SetParent(hand, false);
        LineRenderer line = pointer.AddComponent<LineRenderer>();
        line.sharedMaterial = menuRayMaterial;
        line.positionCount = 2;
        line.useWorldSpace = true;
        line.startWidth = 0.003f;
        line.endWidth = 0.003f;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        return line;
    }

    private void HideMenuRays()
    {
        if (leftMenuRay != null) leftMenuRay.enabled = false;
        if (rightMenuRay != null) rightMenuRay.enabled = false;
    }

    private void OnDisable()
    {
        HideMenuRays();
    }

    private void OnDestroy()
    {
        if (leftMenuRay != null) Destroy(leftMenuRay.gameObject);
        if (rightMenuRay != null) Destroy(rightMenuRay.gameObject);
        if (menuRayMaterial != null) Destroy(menuRayMaterial);
    }

    private static Camera FindEventCamera()
    {
        Camera best = null;
        foreach (Camera camera in Camera.allCameras)
        {
            if (camera.targetTexture != null)
            {
                continue;
            }
            if (best == null || camera.depth > best.depth)
            {
                best = camera;
            }
        }
        return best;
    }

    private bool TryClick(Ray ray)
    {
        Button target = FindMenuButton(ray, out _);
        if (target == null)
        {
            return false;
        }

        target.onClick.Invoke();
        return true;
    }

    /// <summary>命中判定与 BowlingUIState.FindMenuButton 一致：取射线命中的最近按钮。</summary>
    private Button FindMenuButton(Ray ray, out float nearestDistance)
    {
        nearestDistance = MenuRayLength;
        Button target = null;
        foreach (Button button in sceneButtons)
        {
            if (button == null || !button.isActiveAndEnabled || !button.IsInteractable())
            {
                continue;
            }

            RectTransform rect = (RectTransform)button.transform;
            var plane = new Plane(rect.forward, rect.position);
            if (plane.Raycast(ray, out float distance) && distance < nearestDistance &&
                rect.rect.Contains(rect.InverseTransformPoint(ray.GetPoint(distance))))
            {
                nearestDistance = distance;
                target = button;
            }
        }

        return target;
    }

    private void ShowHint(string message)
    {
        if (hintText == null)
        {
            Debug.Log("[MainMenu] " + message, this);
            return;
        }

        if (hintRoutine != null)
        {
            StopCoroutine(hintRoutine);
        }
        hintRoutine = StartCoroutine(HintRoutine(message));
    }

    private IEnumerator HintRoutine(string message)
    {
        hintText.text = message;

        // 轻闪两下，强调"这个入口还没开放"
        for (int i = 0; i < 2; i++)
        {
            yield return new WaitForSeconds(0.18f);
            hintText.color = new Color(hintBaseColor.r, hintBaseColor.g, hintBaseColor.b, 0.35f);
            yield return new WaitForSeconds(0.18f);
            hintText.color = hintBaseColor;
        }

        yield return new WaitForSeconds(0.9f);
        hintText.text = defaultHint;
        hintRoutine = null;
    }
}
