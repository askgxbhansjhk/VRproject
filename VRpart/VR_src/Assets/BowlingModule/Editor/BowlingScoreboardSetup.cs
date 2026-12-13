#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

namespace BowlingModule.Editor
{
    /// <summary>
    /// 生成球馆左侧 8 轮记分板：每轮两格击倒数 + 一格小计，所有值默认 0。
    /// 只新增一个场景根物体 BowlingScoreboard，不改动已有 UI / 计分接线。
    /// 节点命名即接口：Roll01A/B、Total01..08、RoundHighlight01..08、RoundHeader01..08。
    /// </summary>
    public static class BowlingScoreboardSetup
    {
        private const string UIPath = "Assets/BowlingModule/UI";
        private const string PrefabPath = UIPath + "/pf_bowling_scoreboard.prefab";
        private const string ScenePath = "Assets/BowlingModule/Scenes/BowlingMain.unity";
        private const string InstanceName = "BowlingScoreboard";
        private const string SdfFontPath = "Assets/BowlingModule/UI/Fonts/TMP_LXGWWenKai_Full SDF.asset";
        private const string BallIconPath = UIPath + "/Textures/T_Icon_Play.png";

        private static readonly Color Bg = new Color(1f, 0.965f, 0.898f, 1f);
        private static readonly Color Ink = new Color(0.141f, 0.231f, 0.325f, 1f);
        private static readonly Color Sky = new Color(0.306f, 0.753f, 1f, 1f);
        private static readonly Color Lemon = new Color(1f, 0.82f, 0.4f, 1f);
        private static readonly Color Coral = new Color(1f, 0.42f, 0.42f, 1f);
        private static readonly Color Card = new Color(0.875f, 0.945f, 1f, 1f);
        private static readonly Color Muted = new Color(0.361f, 0.478f, 0.6f, 1f);

        private static TMP_FontAsset sdfFont;
        private static Sprite uiSprite;
        private static Sprite ballIcon;

        private static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;
        private static string ReportPath => Path.Combine(ProjectRoot, "Tools", "bowling_scoreboard_report.txt");
        private static string PreviewDir => Path.Combine(ProjectRoot, "Tools", "preview");

        [MenuItem("Tools/Bowling/Build Left Scoreboard")]
        public static void Build()
        {
            var log = new List<string>();
            log.Add("time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            try
            {
                sdfFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(SdfFontPath);
                if (sdfFont == null) throw new Exception("中文 SDF 字体未找到: " + SdfFontPath);
                uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
                ballIcon = AssetDatabase.LoadAssetAtPath<Sprite>(BallIconPath);
                Directory.CreateDirectory(Path.Combine(ProjectRoot, UIPath));
                Directory.CreateDirectory(PreviewDir);

                var root = new GameObject("pf_bowling_scoreboard");
                try
                {
                    // 挂在左墙前方 0.4m（墙 x=-4），正面朝球道 +X，不嵌入墙体
                    var canvasGo = new GameObject("Canvas_Scoreboard", typeof(RectTransform), typeof(Canvas),
                        typeof(CanvasScaler), typeof(GraphicRaycaster));
                    canvasGo.transform.SetParent(root.transform, false);
                    var rt = canvasGo.GetComponent<RectTransform>();
                    rt.sizeDelta = new Vector2(2000f, 1000f);
                    rt.localScale = Vector3.one * 0.0025f;
                    canvasGo.transform.localPosition = new Vector3(-3.6f, 2.4f, 9f);
                    canvasGo.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);
                    var canvas = canvasGo.GetComponent<Canvas>();
                    canvas.renderMode = RenderMode.WorldSpace;
                    canvas.sortingOrder = 5;
                    var scaler = canvasGo.GetComponent<CanvasScaler>();
                    scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                    scaler.scaleFactor = 1f;

                    BuildBoard(canvasGo.transform, log);

                    var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                    if (prefab == null) throw new Exception("SaveAsPrefabAsset failed: " + PrefabPath);
                    log.Add("prefab=" + PrefabPath);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }

                PlaceAndPreview(log);
                log.Insert(0, "OK=true");
                Debug.Log("[Bowling] left scoreboard built");
            }
            catch (Exception e)
            {
                log.Insert(0, "OK=false");
                log.Add("ERROR=" + e);
                Debug.LogException(e);
            }
            WriteReport(log);
        }

        private static GameObject Rect(Transform parent, string name, Vector2 pos, Vector2 size,
            Color? bg = null, Sprite sprite = null, bool raycast = false)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            if (bg.HasValue || sprite != null)
            {
                var img = go.AddComponent<Image>();
                if (sprite != null) img.sprite = sprite;
                img.color = bg ?? Color.white;
                img.raycastTarget = raycast;
            }
            return go;
        }

        private static void Outline(GameObject go, float weight)
        {
            var o = go.AddComponent<UnityEngine.UI.Outline>();
            o.effectColor = Ink;
            o.effectDistance = new Vector2(weight, -weight);
        }

        private static TextMeshProUGUI Label(Transform parent, string name, string content, Vector2 pos, Vector2 size,
            int fontSize, Color color, TextAnchor align = TextAnchor.MiddleCenter)
        {
            var go = Rect(parent, name, pos, size);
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

        private static void BuildBoard(Transform canvas, List<string> log)
        {
            var frame = Rect(canvas, "PanelFrame", Vector2.zero, new Vector2(2080f, 1080f), Ink);
            var panel = Rect(canvas, "ScoreboardPanel", Vector2.zero, new Vector2(2000f, 1000f), Bg);

            // 标题
            if (ballIcon != null)
                Rect(panel.transform, "BallIcon", new Vector2(-820f, 400f), new Vector2(80f, 80f), Color.white, ballIcon);
            Label(panel.transform, "TitleText", "记分板", new Vector2(-520f, 400f), new Vector2(700f, 100f), 60, Ink);

            // 高亮层先建（在底层），每轮一块，默认只有第 1 轮亮
            var highlight = Rect(panel.transform, "HighlightRow", Vector2.zero, new Vector2(2000f, 1000f));
            for (int i = 0; i < 8; i++)
            {
                float x = -660f + i * 190f;
                var h = Rect(highlight.transform, "RoundHighlight" + (i + 1).ToString("00"),
                    new Vector2(x, -10f), new Vector2(200f, 400f), new Color(1f, 0.82f, 0.4f, 0.28f));
                h.SetActive(i == 0);
            }

            // 表头（深墨蓝底）
            var header = Rect(panel.transform, "HeaderRow", new Vector2(0f, 270f), new Vector2(1880f, 88f), Ink);
            Label(header.transform, "RoundLabel", "轮次", new Vector2(-880f, 0f), new Vector2(200f, 80f), 40, Color.white);
            for (int i = 0; i < 8; i++)
                Label(header.transform, "RoundHeader" + (i + 1).ToString("00"), (i + 1).ToString(),
                    new Vector2(-660f + i * 190f, 0f), new Vector2(170f, 80f), 44, Lemon);

            // 每次击倒：每轮 A/B 两格
            var rollRow = Rect(panel.transform, "RollRow", new Vector2(0f, 90f), new Vector2(2000f, 150f));
            Label(rollRow.transform, "RollsLabel", "每次击倒", new Vector2(-870f, 0f), new Vector2(230f, 110f), 44, Ink);
            for (int i = 0; i < 8; i++)
            {
                float x = -660f + i * 190f;
                foreach (var suffix in new[] { "A", "B" })
                {
                    float dx = suffix == "A" ? -46f : 46f;
                    var cell = Rect(rollRow.transform, "Roll" + (i + 1).ToString("00") + suffix,
                        new Vector2(x + dx, 0f), new Vector2(88f, 110f), Color.white, uiSprite);
                    Label(cell.transform, "Value", "0", Vector2.zero, new Vector2(80f, 100f), 44, Muted);
                }
            }

            // 每轮击倒：每轮一格
            var totalRow = Rect(panel.transform, "TotalRow", new Vector2(0f, -120f), new Vector2(2000f, 130f));
            Label(totalRow.transform, "TotalsLabel", "每轮击倒", new Vector2(-870f, 0f), new Vector2(230f, 100f), 44, Ink);
            for (int i = 0; i < 8; i++)
            {
                float x = -660f + i * 190f;
                var cell = Rect(totalRow.transform, "Total" + (i + 1).ToString("00"),
                    new Vector2(x, 0f), new Vector2(180f, 100f), Card, uiSprite);
                Label(cell.transform, "Value", "0", Vector2.zero, new Vector2(170f, 95f), 54, Sky);
            }

            // 底部糖果条
            Rect(panel.transform, "CandyStripe", new Vector2(0f, -420f), new Vector2(1900f, 14f), Lemon);
            for (int i = 0; i < 5; i++)
                Rect(panel.transform, "CandyDot" + (i + 1), new Vector2(-700f + i * 350f, -420f),
                    new Vector2(24f, 24f), Coral, uiSprite);

            log.Add("board=8 rounds / 16 roll cells / 8 total cells / 8 highlights, all default 0");
            log.Add("names=RoundHeader01..08 / Roll01A|B..Roll08A|B / Total01..08 / RoundHighlight01..08");
        }

        private static void PlaceAndPreview(List<string> log)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) throw new Exception("prefab missing: " + PrefabPath);

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == InstanceName)
                {
                    UnityEngine.Object.DestroyImmediate(root);
                    break;
                }
            }
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            inst.name = InstanceName;
            // 用户手动把计分板实例前移了 z=-4.96；重建时必须写回，否则位置被归零
            inst.transform.localPosition = new Vector3(0f, 0f, -4.96f);
            EditorSceneManager.MarkSceneDirty(scene);

            var camGo = new GameObject("__ScoreboardPreviewCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.transform.position = new Vector3(1.5f, 2.4f, 6f);
            cam.transform.rotation = Quaternion.Euler(0f, -60f, 0f);
            cam.fieldOfView = 58f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 120f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.07f, 0.09f, 1f);

            const int w = 1600, h = 900;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            cam.Render();
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            var bytes = tex.EncodeToPNG();
            var path = Path.Combine(PreviewDir, "unity_scoreboard_left.png");
            File.WriteAllBytes(path, bytes);
            log.Add("shot=unity_scoreboard_left.png bytes=" + bytes.Length);
            RenderTexture.active = null;
            cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(camGo);

            EditorSceneManager.SaveScene(scene);
            log.Add("scene=" + ScenePath + " | instance=" + InstanceName);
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
