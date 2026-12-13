#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

namespace BowlingModule.Editor
{
    /// <summary>
    /// 在 BowlingMain 场景右墙装配「击倒特写」系统：
    ///   1. StrikeCamView：特写相机（默认禁用，运行时由 BowlingStrikeCam 切换）；
    ///   2. CameraProp：挂在墙上的实体摄像头道具（机身/镜头/REC 灯/支架，无碰撞体）；
    ///   3. ScoreBanner：瓶阵上方的悬浮计分横幅（沿用现有卡通配色，默认隐藏）；
    ///   4. 根物体挂 BowlingStrikeCam 运行时脚本并接线引用。
    /// 机位从 WallRight / PinRack 实测计算，不写死坐标；幂等，可重复运行。
    /// 装配后从特写机位渲染一张预览图，验证"瓶阵 + 远处计分板"同框构图。
    /// </summary>
    public static class BowlingStrikeCamSetup
    {
        private const string ScenePath = "Assets/BowlingModule/Scenes/BowlingMain.unity";
        private const string InstanceName = "BowlingStrikeCam";
        private const string SdfFontPath = "Assets/BowlingModule/UI/Fonts/TMP_LXGWWenKai_Full SDF.asset";
        private const string MatBodyPath = "Assets/BowlingModule/Materials/M_StrikeCam_Body.mat";
        private const string MatRecPath = "Assets/BowlingModule/Materials/M_StrikeCam_Rec.mat";

        // 相机摆位参数（世界坐标，随实测墙面/瓶位自适应）
        private const float WallOffset = 0.35f;      // 机位离右墙内表面的距离
        private const float CamHeight = 1.15f;       // 机位高度：略低于视线形成仰角构图
        private const float DeckBackOffset = 1.6f;   // 机位在前排瓶前方多少米（越近瓶阵越大）
        private const float LookAtHeight = 0.5f;     // 构图注视点高度（瓶阵中部，仰角让计分板入画）
        private const float CamFov = 55f;
        private const float BannerHeight = 1.3f;     // 横幅悬浮高度（瓶阵上方，与特写机位同高）

        // 沿用现有 UI 的卡通配色，保持视觉一致
        private static readonly Color Ink = new Color(0.141f, 0.231f, 0.325f, 1f);
        private static readonly Color Bg = new Color(1f, 0.965f, 0.898f, 1f);
        private static readonly Color Coral = new Color(1f, 0.42f, 0.42f, 1f);
        private static readonly Color Muted = new Color(0.361f, 0.478f, 0.6f, 1f);

        private static TMP_FontAsset sdfFont;
        private static Sprite uiSprite;

        private static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;
        private static string ReportPath => Path.Combine(ProjectRoot, "Tools", "bowling_strikecam_report.txt");
        private static string PreviewDir => Path.Combine(ProjectRoot, "Tools", "preview");

        [MenuItem("Tools/Bowling/Setup Strike Cam")]
        public static void Setup()
        {
            var log = new List<string>();
            log.Add("time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            try
            {
                sdfFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(SdfFontPath);
                if (sdfFont == null) throw new Exception("中文 SDF 字体未找到: " + SdfFontPath);
                uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");

                Scene scene = EditorSceneManager.GetActiveScene();
                if (scene.path != ScenePath)
                {
                    // 换场景前先让用户决定是否保存当前场景的未保存改动
                    if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    {
                        log.Insert(0, "OK=false");
                        log.Add("abort=用户取消了未保存场景的处理");
                        WriteReport(log);
                        return;
                    }
                    scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                }

                // —— 实测场景几何
                Transform wallRight = FindTransform("WallRight");
                Transform pinRack = FindTransform("PinRack");
                if (wallRight == null || pinRack == null)
                    throw new Exception("WallRight / PinRack 未找到，无法计算特写机位");

                var wallRenderer = wallRight.GetComponent<Renderer>();
                float wallInnerX = wallRenderer != null
                    ? wallRenderer.bounds.min.x
                    : wallRight.position.x;

                var pinBounds = new Bounds(pinRack.position, Vector3.zero);
                foreach (Transform pin in pinRack)
                {
                    pinBounds.Encapsulate(pin.position);
                }
                float frontPinZ = pinBounds.min.z;
                float deckCenterZ = pinBounds.center.z;

                Vector3 camPos = new Vector3(
                    wallInnerX - WallOffset, CamHeight, frontPinZ - DeckBackOffset);
                Vector3 lookAt = new Vector3(pinBounds.center.x, LookAtHeight, deckCenterZ);
                Quaternion camRot = Quaternion.LookRotation(lookAt - camPos, Vector3.up);

                log.Add($"wallInnerX={wallInnerX:0.###}");
                log.Add($"frontPinZ={frontPinZ:0.###}");
                log.Add($"deckCenterZ={deckCenterZ:0.###}");
                log.Add($"camPos={camPos:0.###}");
                log.Add($"camRot={camRot.eulerAngles:0.#}");

                // —— 幂等：删旧建新
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (root.name == InstanceName)
                    {
                        UnityEngine.Object.DestroyImmediate(root);
                        break;
                    }
                }

                var rootGo = new GameObject(InstanceName);

                // 1) 特写相机
                var camGo = new GameObject("StrikeCamView", typeof(Camera), typeof(AudioListener));
                camGo.transform.SetParent(rootGo.transform, false);
                camGo.transform.position = camPos;
                camGo.transform.rotation = camRot;
                var cam = camGo.GetComponent<Camera>();
                cam.fieldOfView = CamFov;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 120f;
                cam.depth = 10f;
                cam.enabled = false;                       // 默认禁用，由运行时切换
                camGo.GetComponent<AudioListener>().enabled = false;

                // 2) 摄像头道具（略靠后靠下，避开相机视锥与近裁剪面）
                BuildCameraProp(rootGo.transform, camPos, camRot, wallInnerX, log);

                // 3) 悬浮计分横幅
                Transform bannerPanel = BuildScoreBanner(rootGo.transform, camPos, frontPinZ, log);

                // 4) 运行时脚本与接线
                var controller = rootGo.AddComponent<BowlingStrikeCam>();
                var mainText = bannerPanel.Find("MainText").GetComponent<TMP_Text>();
                var subText = bannerPanel.Find("SubText").GetComponent<TMP_Text>();
                var so = new SerializedObject(controller);
                so.FindProperty("strikeCam").objectReferenceValue = cam;
                so.FindProperty("scoreBanner").objectReferenceValue = bannerPanel.gameObject;
                so.FindProperty("bannerMainText").objectReferenceValue = mainText;
                so.FindProperty("bannerSubText").objectReferenceValue = subText;
                so.FindProperty("pinDeckZ").floatValue = frontPinZ;   // 球心抵达前排瓶的 Z
                so.ApplyModifiedPropertiesWithoutUndo();
                log.Add("wired=strikeCam/scoreBanner/bannerMainText/bannerSubText/pinDeckZ");

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new Exception("SaveScene failed: " + ScenePath);
                log.Add("scene saved=" + ScenePath);

                // —— 预览：从特写机位渲染，验证瓶阵 + 计分板同框
                RenderStrikePreview(rootGo, cam, log);

                log.Insert(0, "OK=true");
                Debug.Log("[Bowling] strike cam set up: " + InstanceName);
            }
            catch (Exception e)
            {
                log.Insert(0, "OK=false");
                log.Add("ERROR=" + e);
                Debug.LogException(e);
            }
            WriteReport(log);
        }

        private static Transform FindTransform(string name)
        {
            GameObject found = GameObject.Find(name);
            return found != null ? found.transform : null;
        }

        /// <summary>实体摄像头道具：机身 + 镜头筒 + REC 指示灯 + 沿 X 轴插进墙的支架。</summary>
        private static void BuildCameraProp(Transform parent, Vector3 camPos, Quaternion camRot,
            float wallInnerX, List<string> log)
        {
            Material bodyMat = GetOrCreateMaterial(MatBodyPath,
                new Color(0.09f, 0.09f, 0.11f, 1f), gloss: 0.65f, metallic: 0.35f, emission: null);
            Material recMat = GetOrCreateMaterial(MatRecPath,
                new Color(1f, 0.1f, 0.1f, 1f), gloss: 0.5f, metallic: 0f,
                emission: new Color(1f, 0.12f, 0.12f, 1f) * 1.6f);

            var prop = new GameObject("CameraProp");
            prop.transform.SetParent(parent, false);
            // 道具后退 0.30m、下沉 0.15m 并整体缩小：
            // 距离不够时镜头筒会切进特写相机的视锥，变成画面下缘的黑色遮挡物
            prop.transform.position = camPos - camRot * Vector3.forward * 0.30f + Vector3.down * 0.15f;
            prop.transform.rotation = camRot;

            var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
            body.name = "Body";
            SetPrimitive(body, prop.transform, new Vector3(0f, 0f, 0f),
                new Vector3(0.08f, 0.08f, 0.15f), bodyMat);

            var lens = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            lens.name = "Lens";
            SetPrimitive(lens, prop.transform, new Vector3(0f, 0f, 0.10f),
                new Vector3(0.055f, 0.03f, 0.055f), bodyMat);
            lens.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // 圆柱轴向 Y → 指向 +Z

            var rec = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            rec.name = "RecLED";
            SetPrimitive(rec, prop.transform, new Vector3(0.045f, 0.045f, 0.055f),
                new Vector3(0.02f, 0.02f, 0.02f), recMat);

            // 支架：沿世界 X 轴伸进墙里（右墙在 +X 侧）
            var mount = GameObject.CreatePrimitive(PrimitiveType.Cube);
            mount.name = "Mount";
            SetPrimitive(mount, prop.transform.parent, Vector3.zero, Vector3.one, bodyMat);
            float armCenterX = (prop.transform.position.x + wallInnerX) * 0.5f;
            float armLength = Mathf.Max(wallInnerX - prop.transform.position.x, 0.05f) + 0.08f;
            mount.transform.position = new Vector3(armCenterX, prop.transform.position.y + 0.015f,
                prop.transform.position.z);
            mount.transform.localScale = new Vector3(armLength, 0.045f, 0.045f);

            log.Add("prop=CameraProp body/lens/rec/mount built (colliders removed)");
        }

        private static void SetPrimitive(GameObject primitive, Transform parent, Vector3 localPos,
            Vector3 localScale, Material mat)
        {
            var collider = primitive.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.DestroyImmediate(collider); // 不干扰球道物理
            primitive.transform.SetParent(parent, false);
            primitive.transform.localPosition = localPos;
            primitive.transform.localScale = localScale;
            primitive.GetComponent<Renderer>().sharedMaterial = mat;
        }

        /// <summary>瓶阵上方的悬浮计分横幅：世界空间 Canvas，正对特写机位，默认隐藏。</summary>
        private static Transform BuildScoreBanner(Transform parent, Vector3 camPos, float frontPinZ,
            List<string> log)
        {
            var canvasGo = new GameObject("ScoreBanner",
                typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasGo.transform.SetParent(parent, false);
            var rt = canvasGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(1100f, 380f);
            rt.localScale = Vector3.one * 0.003f;
            // 横幅放在瓶阵左前上方：实测 x=-3.2 会被右侧木墙边缘切掉一截，x=-3.8 会被画面左缘切掉，
            // 取更靠近球道中线和镜头的 (-2.2, 1.3, 瓶线前 0.9m) 可完整入画
            canvasGo.transform.position = new Vector3(-2.2f, BannerHeight, frontPinZ - 0.9f);
            // 世界空间 Canvas 的可见面是本地 -Z：让 +Z 背向特写机位，正面正对镜头
            canvasGo.transform.rotation = Quaternion.LookRotation(
                (canvasGo.transform.position - camPos).normalized, Vector3.up);

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;

            var panel = new GameObject("Panel", typeof(RectTransform));
            panel.transform.SetParent(canvasGo.transform, false);
            var panelRt = panel.GetComponent<RectTransform>();
            panelRt.anchorMin = panelRt.anchorMax = panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.anchoredPosition = Vector2.zero;
            panelRt.sizeDelta = new Vector2(1040f, 340f);

            var frame = panel.AddComponent<Image>();
            frame.sprite = uiSprite;
            frame.type = Image.Type.Sliced;
            frame.color = Ink;          // 深墨蓝描边底
            frame.raycastTarget = false;

            var innerGo = new GameObject("Inner", typeof(RectTransform));
            innerGo.transform.SetParent(panel.transform, false);
            var innerRt = innerGo.GetComponent<RectTransform>();
            innerRt.anchorMin = innerRt.anchorMax = innerRt.pivot = new Vector2(0.5f, 0.5f);
            innerRt.anchoredPosition = Vector2.zero;
            innerRt.sizeDelta = new Vector2(1000f, 300f);
            var inner = innerGo.AddComponent<Image>();
            inner.sprite = uiSprite;
            inner.type = Image.Type.Sliced;
            inner.color = Bg;           // 奶油底
            inner.raycastTarget = false;

            var mainText = MakeText(panel.transform, "MainText", "击倒 8 个",
                new Vector2(0f, 45f), new Vector2(960f, 170f), 150, Coral, TextAnchor.MiddleCenter);
            var subText = MakeText(panel.transform, "SubText", "第 1 轮 · 累计 008 分",
                new Vector2(0f, -105f), new Vector2(960f, 95f), 80, Muted, TextAnchor.MiddleCenter);

            panel.SetActive(false);      // 运行时由 BowlingStrikeCam 弹出
            log.Add("banner=ScoreBanner 3.3x1.14m @" + canvasGo.transform.position.ToString("0.##") +
                " hidden by default");
            return panel.transform;
        }

        private static TextMeshProUGUI MakeText(Transform parent, string name, string content,
            Vector2 pos, Vector2 size, int fontSize, Color color, TextAnchor align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var t = go.AddComponent<TextMeshProUGUI>();
            t.font = sdfFont;
            t.text = content;
            t.fontSize = fontSize;
            t.color = color;
            t.fontStyle = FontStyles.Normal;
            t.alignment = align == TextAnchor.MiddleCenter ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            t.richText = false;
            t.raycastTarget = false;
            return t;
        }

        private static Material GetOrCreateMaterial(string path, Color color, float gloss,
            float metallic, Color? emission)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                var shader = Shader.Find("Standard");
                if (shader == null) throw new Exception("Standard shader not found");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", gloss);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", emission.Value);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// 从特写机位渲染一张预览图，还原"击倒后"的真实状态：
        /// 隐藏 8 个瓶、大屏与横幅都显示"击倒 8 个"，
        /// 验证"瓶阵前景 + 计分板背景 + 横幅悬浮"同框构图，渲染后立即还原。
        /// </summary>
        private static void RenderStrikePreview(GameObject root, Camera strikeCam, List<string> log)
        {
            Directory.CreateDirectory(PreviewDir);

            // 临时激活远处计分板与横幅（预览还原现场真实观感）
            Transform uiRoot = FindTransform("BowlingUI");
            Transform far = uiRoot != null ? uiRoot.Find("Canvas_Far") : null;
            bool farWasActive = far != null && far.gameObject.activeSelf;

            Transform scoreTextTrans = uiRoot != null
                ? uiRoot.Find("Canvas_Far/ScorePanel/ScoreCard/ScoreText")
                : null;
            TMP_Text scoreText = scoreTextTrans != null ? scoreTextTrans.GetComponent<TMP_Text>() : null;
            string scoreOriginal = scoreText != null ? scoreText.text : null;
            if (scoreText != null) scoreText.text = "击倒 8 个";

            Transform bannerPanel = root.transform.Find("ScoreBanner/Panel");
            bool bannerWasActive = bannerPanel != null && bannerPanel.gameObject.activeSelf;
            if (bannerPanel != null)
            {
                bannerPanel.gameObject.SetActive(true);
                bannerPanel.localScale = Vector3.one;
            }

            // 隐藏 8 个瓶，让画面与"击倒 8 个"一致
            Transform pinRack = FindTransform("PinRack");
            var hiddenPins = new List<GameObject>();
            if (pinRack != null)
            {
                int hidden = 0;
                foreach (Transform pin in pinRack)
                {
                    if (hidden >= 8) break;
                    if (!pin.gameObject.activeSelf) continue;
                    pin.gameObject.SetActive(false);
                    hiddenPins.Add(pin.gameObject);
                    hidden++;
                }
            }

            try
            {
                const int w = 1600, h = 900;
                var camGo = new GameObject("__StrikePreviewCamera");
                var cam = camGo.AddComponent<Camera>();
                cam.transform.position = strikeCam.transform.position;
                cam.transform.rotation = strikeCam.transform.rotation;
                cam.fieldOfView = strikeCam.fieldOfView;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 120f;

                var rt = new RenderTexture(w, h, 24);
                cam.targetTexture = rt;

                // 场景里所有 Canvas 绑定预览相机（含临时激活的计分板与横幅）
                var canvases = UnityEngine.Object.FindObjectsOfType<Canvas>(true);
                var originalCams = new List<Camera>();
                foreach (var c in canvases)
                {
                    originalCams.Add(c.worldCamera);
                    c.worldCamera = cam;
                }

                try
                {
                    Canvas.ForceUpdateCanvases();
                    Canvas.ForceUpdateCanvases();
                    cam.Render();
                    Canvas.ForceUpdateCanvases();
                    cam.Render();

                    var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                    RenderTexture.active = rt;
                    tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                    tex.Apply();
                    var bytes = tex.EncodeToPNG();
                    var path = Path.Combine(PreviewDir, "unity_strikecam_view.png");
                    File.WriteAllBytes(path, bytes);
                    log.Add("shot=unity_strikecam_view.png bytes=" + bytes.Length);
                    UnityEngine.Object.DestroyImmediate(tex);
                }
                finally
                {
                    RenderTexture.active = null;
                    cam.targetTexture = null;
                    for (int i = 0; i < canvases.Length; i++)
                    {
                        if (canvases[i] != null) canvases[i].worldCamera = originalCams[i];
                    }
                    UnityEngine.Object.DestroyImmediate(rt);
                    UnityEngine.Object.DestroyImmediate(camGo);
                }
            }
            finally
            {
                // 还原现场状态
                foreach (GameObject pin in hiddenPins)
                {
                    if (pin != null) pin.SetActive(true);
                }
                if (scoreText != null && scoreOriginal != null) scoreText.text = scoreOriginal;
                if (far != null) far.gameObject.SetActive(farWasActive);
                if (bannerPanel != null) bannerPanel.gameObject.SetActive(bannerWasActive);
            }
        }

        private static void WriteReport(List<string> log)
        {
            var sb = new StringBuilder();
            foreach (var l in log) sb.AppendLine(l);
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
        }
    }
}
#endif
