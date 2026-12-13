#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

namespace BowlingModule.Editor
{
    /// <summary>
    /// 按「卡通休闲记分卡」视觉稿生成保龄球 VR UI 预制体：远处记分台 + 近处交互面板。
    /// 只做 UI 结构，不含任何玩法/判定脚本；按钮 OnClick 留空由其他脚本接管。
    /// </summary>
    public static class BowlingUISetup
    {
        private const string UIPath = "Assets/BowlingModule/UI";
        private const string PrefabPath = UIPath + "/pf_bowling_ui.prefab";
        private const string FontPath = "Assets/Import/Font/LXGWWENKAI-REGULAR.TTF";
        private const string SdfFontPath = "Assets/BowlingModule/UI/Fonts/TMP_LXGWWenKai_Full SDF.asset";
        private const string IconPath = UIPath + "/Textures/T_Icon_Play.png";
        private const string PinIconPath = UIPath + "/Textures/T_Icon_Pin.png";

        private static TMP_FontAsset sdfFont;
        private static Sprite uiSprite;
        private static Sprite ballIcon;
        private static Sprite pinIcon;

        private static readonly Color Bg = new Color(1f, 0.965f, 0.898f, 1f);          // 奶油底
        private static readonly Color Surface = new Color(1f, 1f, 1f, 1f);
        private static readonly Color Card = new Color(0.875f, 0.945f, 1f, 1f);        // 浅蓝卡
        private static readonly Color Txt = new Color(0.141f, 0.231f, 0.325f, 1f);     // 深墨蓝文字
        private static readonly Color Muted = new Color(0.361f, 0.478f, 0.6f, 1f);
        private static readonly Color Accent = new Color(1f, 0.42f, 0.42f, 1f);        // 珊瑚红大数字
        private static readonly Color Ink = new Color(0.141f, 0.231f, 0.325f, 1f);     // 粗描边
        private static readonly Color Danger = new Color(1f, 0.42f, 0.42f, 1f);
        private static readonly Color DotOff = new Color(0.91f, 0.937f, 0.969f, 1f);
        private static readonly Color Sky = new Color(0.306f, 0.753f, 1f, 1f);         // 天蓝
        private static readonly Color Lemon = new Color(1f, 0.82f, 0.4f, 1f);         // 柠檬黄
        private static readonly Color Coral = new Color(1f, 0.42f, 0.42f, 1f);         // 珊瑚红

        private static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;
        private static string ReportPath => Path.Combine(ProjectRoot, "Tools", "bowling_ui_report.txt");

        /// <summary>
        /// 编辑器已打开时用：一次完成 重建预制体 → 重摆场景 → 重接计分引用 → 装配击倒特写。
        /// 顺序不能变，Place 会删掉重建 UI 实例，之后必须补 Hook；
        /// 特写装配按实测墙面/瓶位重建机位，放在最后不影响前面的接线。
        /// </summary>
        [MenuItem("Tools/Bowling/Rebuild All (Build+Place+Hook)")]
        public static void RebuildAll()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogError("[Bowling] 请先退出 Play 模式再重建");
                return;
            }
            Build();
            BowlingUIPlace.Place();
            BowlingUIHook.Hook();
            BowlingStrikeCamSetup.Setup();
            Debug.Log("[Bowling] Rebuild All 完成");
        }

        [MenuItem("Tools/Bowling/Build UI Prefab")]
        public static void Build()
        {
            var log = new List<string>();
            log.Add("time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            log.Add("unity=" + Application.unityVersion);
            try
            {
                Directory.CreateDirectory(Path.Combine(ProjectRoot, UIPath));
                sdfFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(SdfFontPath);
                if (sdfFont == null) throw new Exception("中文 SDF 字体未找到: " + SdfFontPath);
                uiSprite = null; // 不用内建 UISprite：团结引擎下 fileID 10905 渲染不稳定，Image 无 sprite 时画纯色矩形
                EnsureSpriteIcons();
                ballIcon = AssetDatabase.LoadAssetAtPath<Sprite>(IconPath);
                pinIcon = AssetDatabase.LoadAssetAtPath<Sprite>(PinIconPath);
                log.Add("font=SDF " + SdfFontPath);
                log.Add("font.loaded=" + AssetDatabase.GetAssetPath(sdfFont) + " | name=" + sdfFont.name);
                log.Add("icons=" + (ballIcon != null ? "ball " : "") + (pinIcon != null ? "pin" : ""));

                var root = new GameObject("pf_bowling_ui");
                root.AddComponent<BowlingUIState>();
                try
                {
                    var far = MakeCanvas(root.transform, "Canvas_Far", new Vector3(0f, 2.2f, 17.5f), new Vector2(2400f, 900f), 0.0028f);
                    BuildScoreBoard(far.transform, log);
                    var near = MakeCanvas(root.transform, "Canvas_Near", new Vector3(1.05f, 1.95f, 0.9f), new Vector2(1200f, 900f), 0.0032f);
                    BuildStartPanel(near.transform, log);
                    BuildFinalPanel(near.transform, log);

                    near.gameObject.SetActive(true);
                    far.gameObject.SetActive(false);
                    near.transform.Find("FinalPanel").gameObject.SetActive(false);
                    near.transform.Find("FinalPanelFrame").gameObject.SetActive(false);

                    var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                    if (prefab == null) throw new Exception("SaveAsPrefabAsset failed: " + PrefabPath);
                    log.Add("prefab=" + PrefabPath);
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(root);
                }
                AssetDatabase.SaveAssets();
                log.Add("style=卡通休闲记分卡：奶油底 / 深墨蓝粗描边 / 天蓝·柠檬黄·珊瑚红");
                log.Add("names=ScoreText / TotalScoreText / FinalScoreText / PinsText / RoundText / ResetHint / StartGameButton / BackButton / BackButtonFinal / RestartButton");
                log.Add("note=近处开始页固定 8 轮两球、无轮数选择；无 Outline 重影，改纯色底板边框；ScoreText 由 BowlingScore 写入三态：请投球 → 结算中… → 击倒 N 个（砸底板/15 秒未碰瓶计 0）");
                log.Add("note3=返回按钮 BackButton / BackButtonFinal 的 OnClick 留空，不挂场景切换脚本");
                log.Add("note4=记分板左侧 pf_bowling_scoreboard 由独立脚本 BowlingScoreboardSetup 生成");
                log.Add("note2=已按用户截图删除 6 处规则/说明小字；字号整体放大；Canvas_Far scale 0.0028 / Canvas_Near scale 保持 0.0022（字号不缩小）；位置右移到 x=1.3 y=1.95，与左侧墙面记分板（-3.6,2.4,9）在视野里分开");
                log.Insert(0, "OK=true");
            }
            catch (Exception e)
            {
                log.Insert(0, "OK=false");
                log.Add("ERROR=" + e);
                Debug.LogException(e);
            }
            WriteReport(log);
        }

        private static void EnsureSpriteIcons()
        {
            foreach (var path in new[] { IconPath, PinIconPath })
            {
                var imp = AssetImporter.GetAtPath(path) as TextureImporter;
                if (imp == null) throw new Exception("图标未导入: " + path);
                if (imp.textureType != TextureImporterType.Sprite)
                {
                    imp.textureType = TextureImporterType.Sprite;
                    imp.spriteImportMode = SpriteImportMode.Single;
                    imp.alphaIsTransparency = true;
                    imp.mipmapEnabled = false;
                    imp.SaveAndReimport();
                }
            }
        }

        private static Canvas MakeCanvas(Transform parent, string name, Vector3 pos, Vector2 size, float scale = 0.001f)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = size;
            rt.localScale = Vector3.one * scale;
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.identity;
            var c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.WorldSpace;
            var s = go.GetComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            s.scaleFactor = 1f;
            return c;
        }

        private static GameObject Rect(Transform parent, string name, Vector2 pos, Vector2 size, Color? bg = null, Sprite sprite = null)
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
                img.raycastTarget = false;
            }
            return go;
        }

        private static GameObject AddFrame(Transform parent, string name, Vector2 size, Color color, float pad)
        {
            return Rect(parent, name, Vector2.zero, size + new Vector2(pad, pad), color);
        }

        private static TextMeshProUGUI Label(Transform parent, string name, string content, Vector2 pos, Vector2 size,
            int fontSize, Color color, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var go = Rect(parent, name, pos, size);
            var t = go.AddComponent<TextMeshProUGUI>();
            t.font = sdfFont;
            t.text = content;
            t.fontSize = fontSize;
            t.color = color;
            t.fontStyle = FontStyles.Normal;
            t.alignment = ToTmpAlign(align);
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            t.richText = false;
            t.raycastTarget = false;
            return t;
        }

        private static TextAlignmentOptions ToTmpAlign(TextAnchor a)
        {
            switch (a)
            {
                case TextAnchor.MiddleLeft: return TextAlignmentOptions.MidlineLeft;
                case TextAnchor.MiddleCenter: return TextAlignmentOptions.Center;
                case TextAnchor.MiddleRight: return TextAlignmentOptions.MidlineRight;
                case TextAnchor.UpperLeft: return TextAlignmentOptions.TopLeft;
                case TextAnchor.UpperCenter: return TextAlignmentOptions.Top;
                case TextAnchor.UpperRight: return TextAlignmentOptions.TopRight;
                case TextAnchor.LowerLeft: return TextAlignmentOptions.BottomLeft;
                case TextAnchor.LowerCenter: return TextAlignmentOptions.Bottom;
                case TextAnchor.LowerRight: return TextAlignmentOptions.BottomRight;
                default: return TextAlignmentOptions.MidlineLeft;
            }
        }

        private static GameObject Panel(Transform parent, string name, Vector2 size)
        {
            AddFrame(parent, name + "Frame", size, Ink, 24f);
            var p = Rect(parent, name, Vector2.zero, size, Bg, uiSprite);
            var img = p.GetComponent<Image>();
            if (img.sprite != null) img.type = Image.Type.Sliced;
            return p;
        }

        private static GameObject CardFrame(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
        {
            AddFrame(parent, name + "Frame", size, Ink, 14f).GetComponent<RectTransform>().anchoredPosition = pos;
            var c = Rect(parent, name, pos, size, color, uiSprite);
            var img = c.GetComponent<Image>();
            if (img.sprite != null) img.type = Image.Type.Sliced;
            return c;
        }

        private static Button MakeButton(Transform parent, string name, string text, Vector2 pos, Vector2 size,
            Color fill, Color labelColor)
        {
            AddFrame(parent, name + "Frame", size, Ink, 10f).GetComponent<RectTransform>().anchoredPosition = pos;
            var go = Rect(parent, name, pos, size, fill, uiSprite);
            var img = go.GetComponent<Image>();
            if (img.sprite != null) img.type = Image.Type.Sliced;
            img.raycastTarget = true;
            var btn = go.AddComponent<Button>();
            var colors = btn.colors;
            colors.highlightedColor = new Color(1.08f, 1.08f, 1.08f, 1f);
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            btn.colors = colors;
            Label(go.transform, "Label", text, Vector2.zero, size, 60, labelColor, TextAnchor.MiddleCenter);
            return btn;
        }

        private static void WireRoundButton(Button btn, int rounds, List<string> log)
        {
            var state = btn.transform.root.GetComponent<BowlingUIState>();
            if (state == null) throw new Exception("BowlingUIState missing on UI root");
            while (btn.onClick.GetPersistentEventCount() > 0)
                UnityEventTools.RemovePersistentListener(btn.onClick, 0);
            UnityEventTools.AddIntPersistentListener(btn.onClick, state.SelectRounds, rounds);
            log.Add("start.wired=" + btn.name + " -> SelectRounds(" + rounds + ")");
        }

        private static void WireRestartButton(Button btn, List<string> log)
        {
            var state = btn.transform.root.GetComponent<BowlingUIState>();
            if (state == null) throw new Exception("BowlingUIState missing on UI root");
            while (btn.onClick.GetPersistentEventCount() > 0)
                UnityEventTools.RemovePersistentListener(btn.onClick, 0);
            UnityEventTools.AddPersistentListener(btn.onClick, state.BackToStart);
            log.Add("restart.wired=BackToStart");
        }

        private static void BuildScoreBoard(Transform canvas, List<string> log)
        {
            // 按用户手绘草图下半部分重排：一块大面板 + 三大框（累计总分 / 本次投球 / 本轮击倒）+ 底部键位提示
            var p = Panel(canvas, "ScorePanel", new Vector2(2400f, 900f));
            Label(p.transform, "RoundText", "保龄球记分", new Vector2(-720f, 340f), new Vector2(680f, 96f), 68, Txt);

            // 左：累计总分 sum = x（由总控脚本写 TotalScoreText）
            var tc = CardFrame(p.transform, "TotalCard", new Vector2(-760f, -10f), new Vector2(680f, 490f), Surface);
            Label(tc.transform, "Caption", "累计总分", new Vector2(0f, 185f), new Vector2(580f, 66f), 52, Muted, TextAnchor.MiddleCenter);
            Label(tc.transform, "TotalScoreText", "000", new Vector2(0f, -15f), new Vector2(580f, 210f), 158, Sky, TextAnchor.MiddleCenter);

            // 中：本次投球击倒 x（由 BowlingScore 写 ScoreText 三态）
            var sc = CardFrame(p.transform, "ScoreCard", new Vector2(0f, -10f), new Vector2(780f, 490f), Card);
            Label(sc.transform, "Caption", "本次投球", new Vector2(0f, 185f), new Vector2(680f, 66f), 52, Muted, TextAnchor.MiddleCenter);
            Label(sc.transform, "ScoreText", "请投球", new Vector2(0f, -15f), new Vector2(680f, 230f), 124, Coral, TextAnchor.MiddleCenter);

            // 右：本轮击倒 (x1+x2)/10（由总控脚本写 PinsText）
            var pc = CardFrame(p.transform, "PinsCard", new Vector2(790f, -10f), new Vector2(680f, 490f), Surface);
            Label(pc.transform, "Caption", "本轮击倒", new Vector2(0f, 185f), new Vector2(580f, 66f), 52, Muted, TextAnchor.MiddleCenter);
            Label(pc.transform, "PinsText", "0 / 10", new Vector2(0f, -15f), new Vector2(580f, 210f), 140, Sky, TextAnchor.MiddleCenter);

            // 底部键位提示（草图原文：R / A 键 停止并结算）
            Label(p.transform, "ResetHint", "R / A 键 停止并结算", new Vector2(0f, -365f), new Vector2(1800f, 74f), 52, Txt, TextAnchor.MiddleCenter);

            Rect(p.transform, "CandyStripe", new Vector2(0f, -430f), new Vector2(2280f, 16f), Lemon);
            for (int i = 0; i < 5; i++)
                Rect(p.transform, "CandyDot" + (i + 1), new Vector2(-360f + i * 180f, -430f), new Vector2(22f, 22f), Coral, uiSprite);
            log.Add("far=ScorePanel rebuilt per sketch: 大面板 + 累计总分/本次投球/本轮击倒 三框 + R/A 停止并结算; 删轮次方块与 StatusText");
        }

        private static void BuildStartPanel(Transform canvas, List<string> log)
        {
            var p = Panel(canvas, "StartPanel", new Vector2(1200f, 900f));
            Rect(p.transform, "StartIcon", new Vector2(-420f, 330f), new Vector2(96f, 96f),
                Color.white, ballIcon != null ? ballIcon : uiSprite);
            Label(p.transform, "StartTitle", "开始游戏", new Vector2(-140f, 330f), new Vector2(560f, 125f), 96, Txt);
            if (pinIcon != null)
                Rect(p.transform, "PinDecor", new Vector2(430f, 310f), new Vector2(120f, 160f), Color.white, pinIcon);
            Label(p.transform, "RoundHint", "一局共 8 轮 · 每轮 2 球 · 每轮 10 瓶",
                new Vector2(0f, 210f), new Vector2(1120f, 100f), 64, Muted, TextAnchor.MiddleCenter);
            Label(p.transform, "ControlHint", "空格投球 / R 重置　·　松手投球 / A 重置",
                new Vector2(0f, 110f), new Vector2(1120f, 84f), 54, Muted, TextAnchor.MiddleCenter);
            WireRoundButton(MakeButton(p.transform, "StartGameButton", "开始游戏", new Vector2(0f, -60f), new Vector2(520f, 150f), Coral, Color.white), 8, log);
            MakeButton(p.transform, "BackButton", "返回", new Vector2(0f, -270f), new Vector2(260f, 96f), Surface, Txt);
            log.Add("near=StartPanel redesigned: 固定 8 轮 / StartGameButton / 无轮数选择");
        }

        private static void BuildFinalPanel(Transform canvas, List<string> log)
        {
            var p = Panel(canvas, "FinalPanel", new Vector2(1200f, 900f));
            Label(p.transform, "FinalTitle", "本局结束", new Vector2(-350f, 350f), new Vector2(480f, 100f), 70, Txt);
            if (pinIcon != null)
                Rect(p.transform, "PinDecor", new Vector2(430f, 310f), new Vector2(120f, 160f), Color.white, pinIcon);
            Label(p.transform, "TotalLabel", "本局得分", new Vector2(0f, 250f), new Vector2(520f, 80f), 50, Muted, TextAnchor.MiddleCenter);
            Label(p.transform, "FinalScoreText", "000", new Vector2(0f, 20f), new Vector2(900f, 280f), 220, Coral, TextAnchor.MiddleCenter);
            WireRestartButton(MakeButton(p.transform, "RestartButton", "再来一局", new Vector2(-220f, -300f), new Vector2(400f, 96f), Sky, Color.white), log);
            MakeButton(p.transform, "BackButtonFinal", "返回", new Vector2(380f, -300f), new Vector2(240f, 96f), Surface, Txt);
            log.Add("near=FinalPanel built; 删除每轮小计行，只显示本局得分");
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
