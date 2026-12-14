#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Modules.Editor
{
    /// <summary>
    /// 主场景（模块选择）程序化构建：
    ///   - 清新健康风环境：浅木地板 / 暖白墙 / 窗光条 / 绿植 / 暖色灯光，适合"宅家青年、久坐人群"；
    ///   - 中央悬浮模块面板：白玻璃 + 清新绿点缀 + 柔和阴影 + 悬浮呼吸动画；
    ///   - 模块下再分场景入口：体验模块 → 保龄球；学习模块 → 太极（敬请期待）；
    ///   - 程序化生成圆角/阴影贴图，保存面板预制体，Build Settings 置顶，并渲染多角度预览图。
    /// 只产出 Assets/Modules/ 下的资源，不移动/不改动任何现有模块资产。
    /// </summary>
    public static class MainMenuBuilder
    {
        private const string Root = "Assets/Modules";
        private const string ScenePath = Root + "/Scenes/MainMenu.unity";
        private const string PrefabPath = Root + "/Prefabs/pf_main_menu_panel.prefab";
        private const string FontPath = "Assets/BowlingModule/UI/Fonts/TMP_LXGWWenKai_Full SDF.asset";
        private const string RoundedPath = Root + "/UI/Textures/T_UI_RoundedPanel.png";
        private const string ShadowPath = Root + "/UI/Textures/T_UI_SoftShadow.png";

        // 清新健康风配色
        private static readonly Color Ink = new Color(0.16f, 0.24f, 0.22f, 1f);         // 深墨绿文字
        private static readonly Color Muted = new Color(0.45f, 0.55f, 0.51f, 1f);       // 灰绿辅助字
        private static readonly Color Accent = new Color(0.30f, 0.69f, 0.53f, 1f);      // 清新绿
        private static readonly Color Mint = new Color(0.93f, 0.97f, 0.95f, 1f);        // 浅薄荷卡底
        private static readonly Color Glass = new Color(1f, 1f, 1f, 0.97f);             // 白玻璃面板
        private static readonly Color Disabled = new Color(0.84f, 0.85f, 0.83f, 1f);   // 未开放灰
        private static readonly Color DisabledText = new Color(0.55f, 0.55f, 0.52f, 1f);
        private static readonly Color Divider = new Color(0.82f, 0.87f, 0.84f, 1f);

        private static TMP_FontAsset uiFont;
        private static Sprite roundedSprite;
        private static Sprite shadowSprite;

        private static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;
        private static string ReportPath => Path.Combine(ProjectRoot, "Tools", "main_menu_report.txt");
        private static string PreviewDir => Path.Combine(ProjectRoot, "Tools", "preview");

        [MenuItem("Tools/Modules/Build Main Menu Scene")]
        public static void Build()
        {
            var log = new List<string>();
            log.Add("time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            try
            {
                uiFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
                if (uiFont == null) throw new Exception("TMP 中文字体未找到: " + FontPath);

                EnsureFolders();
                EnsureTextures(log);
                roundedSprite = AssetDatabase.LoadAssetAtPath<Sprite>(RoundedPath);
                shadowSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ShadowPath);
                if (roundedSprite == null || shadowSprite == null)
                    throw new Exception("圆角/阴影贴图未就绪，请先检查导入设置");

                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                {
                    log.Insert(0, "OK=false");
                    log.Add("abort=用户取消了未保存场景的处理");
                    WriteReport(log);
                    return;
                }

                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

                SetupRenderSettings(log);
                BuildEnvironment(log);
                BuildPanelPrefab(log);
                PlacePanelInScene(scene, log);
                BuildDesktopCamera(log);

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new Exception("SaveScene failed: " + ScenePath);
                log.Add("scene=" + ScenePath);

                RegisterSceneToBuildSettings(log);
                AssetDatabase.SaveAssets();

                RenderPreviews(log);

                log.Insert(0, "OK=true");
                Debug.Log("[MainMenu] built: " + ScenePath);
            }
            catch (Exception e)
            {
                log.Insert(0, "OK=false");
                log.Add("ERROR=" + e);
                Debug.LogException(e);
            }
            WriteReport(log);
        }

        private static void EnsureFolders()
        {
            foreach (var dir in new[]
            {
                Root + "/Scenes", Root + "/Prefabs", Root + "/UI/Textures", Root + "/Materials"
            })
            {
                Directory.CreateDirectory(Path.Combine(ProjectRoot, dir));
            }
        }

        // ———————————————————————— 程序化贴图 ————————————————————————

        private static void EnsureTextures(List<string> log)
        {
            const int size = 256;
            const float radius = 56f;

            var rounded = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var shadow = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = RoundedSdf(x + 0.5f, y + 0.5f, size, radius);
                    rounded.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - d)));
                    float a = Mathf.Pow(Mathf.Clamp01(-d / 46f), 2.2f) * 0.9f;
                    shadow.SetPixel(x, y, new Color(0f, 0f, 0f, a));
                }
            }
            rounded.Apply();
            shadow.Apply();
            File.WriteAllBytes(Path.Combine(ProjectRoot, RoundedPath), rounded.EncodeToPNG());
            File.WriteAllBytes(Path.Combine(ProjectRoot, ShadowPath), shadow.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(rounded);
            UnityEngine.Object.DestroyImmediate(shadow);
            AssetDatabase.ImportAsset(RoundedPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(ShadowPath, ImportAssetOptions.ForceUpdate);

            ConfigureSprite(RoundedPath, new Vector4(64f, 64f, 64f, 64f));
            ConfigureSprite(ShadowPath, new Vector4(80f, 80f, 80f, 80f));
            log.Add("textures=rounded(56px)/softShadow generated");
        }

        /// <summary>圆角矩形有符号距离场：内部为负、边界为 0。</summary>
        private static float RoundedSdf(float x, float y, float size, float radius)
        {
            float half = size * 0.5f;
            float qx = Mathf.Abs(x - half) - (half - radius);
            float qy = Mathf.Abs(y - half) - (half - radius);
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            float inside = Mathf.Min(Mathf.Max(qx, qy), 0f);
            return outside + inside - radius;
        }

        private static void ConfigureSprite(string path, Vector4 border)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) throw new Exception("纹理导入失败: " + path);
            if (imp.textureType != TextureImporterType.Sprite ||
                imp.spriteBorder != border ||
                imp.wrapMode != TextureWrapMode.Clamp)
            {
                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.spriteBorder = border;
                imp.alphaIsTransparency = true;
                imp.mipmapEnabled = false;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
            }
        }

        // ———————————————————————— 环境搭建 ————————————————————————

        private static void SetupRenderSettings(List<string> log)
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.62f, 0.66f, 0.68f);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.fog = false;
            log.Add("ambient=flat (0.62,0.66,0.68)");
        }

        private static void BuildEnvironment(List<string> log)
        {
            var env = new GameObject("Environment");

            var floorMat = CreateMaterial("M_Menu_Floor", new Color(0.89f, 0.84f, 0.76f), 0.35f, 0f, null);
            var wallMat = CreateMaterial("M_Menu_Wall", new Color(0.96f, 0.95f, 0.93f), 0.1f, 0f, null);
            var ceilingMat = CreateMaterial("M_Menu_Ceiling", new Color(0.99f, 0.99f, 0.98f), 0.05f, 0f,
                new Color(1f, 1f, 0.98f) * 0.3f);
            var windowMat = CreateMaterial("M_Menu_Window",
                new Color(0.9f, 0.95f, 1f), 0.6f, 0f, new Color(0.9f, 0.95f, 1f) * 2.2f);
            var leafMat = CreateMaterial("M_Menu_Leaf", new Color(0.36f, 0.62f, 0.42f), 0.15f, 0f, null);
            var potMat = CreateMaterial("M_Menu_Pot", new Color(0.78f, 0.52f, 0.42f), 0.3f, 0f, null);
            var rugMat = CreateMaterial("M_Menu_Rug", new Color(0.94f, 0.91f, 0.84f), 0.05f, 0f, null);
            var rugRingMat = CreateMaterial("M_Menu_RugRing", new Color(0.62f, 0.78f, 0.68f), 0.1f, 0f, null);
            var frameMat = CreateMaterial("M_Menu_Frame", new Color(0.98f, 0.98f, 0.96f), 0.3f, 0f, null);
            var artMat = CreateMaterial("M_Menu_Art", new Color(0.85f, 0.93f, 0.88f), 0.2f, 0f, null);

            // 房间：12 宽 × 3.4 高 × 10 深，中心 (0, ·, 2)
            AddBox(env.transform, "Floor", new Vector3(0f, -0.05f, 2f),
                new Vector3(12f, 0.1f, 10f), floorMat);
            AddBox(env.transform, "Ceiling", new Vector3(0f, 3.45f, 2f),
                new Vector3(12f, 0.1f, 10f), ceilingMat);
            AddBox(env.transform, "WallBack", new Vector3(0f, 1.7f, 7.05f),
                new Vector3(12f, 3.5f, 0.1f), wallMat);
            AddBox(env.transform, "WallFront", new Vector3(0f, 1.7f, -3.05f),
                new Vector3(12f, 3.5f, 0.1f), wallMat);
            AddBox(env.transform, "WallLeft", new Vector3(-6.05f, 1.7f, 2f),
                new Vector3(0.1f, 3.5f, 10f), wallMat);
            AddBox(env.transform, "WallRight", new Vector3(6.05f, 1.7f, 2f),
                new Vector3(0.1f, 3.5f, 10f), wallMat);

            // 窗光条：左右墙嵌入式发光竖条，营造明亮通透感
            for (int i = 0; i < 3; i++)
            {
                AddBox(env.transform, "WindowLightL" + i, new Vector3(-5.97f, 1.9f, -0.6f + i * 2.6f),
                    new Vector3(0.04f, 1.7f, 0.8f), windowMat, false);
                AddBox(env.transform, "WindowLightR" + i, new Vector3(5.97f, 1.9f, -0.6f + i * 2.6f),
                    new Vector3(0.04f, 1.7f, 0.8f), windowMat, false);
            }

            // 圆形地毯：面板正下方（浅色底 + 清新绿细环）
            var rugRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rugRing.name = "RugRing";
            DestroyCollider(rugRing);
            rugRing.transform.SetParent(env.transform, false);
            rugRing.transform.position = new Vector3(0f, 0.002f, 0.2f);
            rugRing.transform.localScale = new Vector3(1.42f, 0.002f, 1.42f);
            rugRing.GetComponent<Renderer>().sharedMaterial = rugRingMat;

            var rug = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            rug.name = "Rug";
            DestroyCollider(rug);
            rug.transform.SetParent(env.transform, false);
            rug.transform.position = new Vector3(0f, 0.004f, 0.2f);
            rug.transform.localScale = new Vector3(1.3f, 0.003f, 1.3f);
            rug.GetComponent<Renderer>().sharedMaterial = rugMat;

            // 后墙装饰画框（左右各一）
            BuildWallArt(env.transform, new Vector3(-3.2f, 1.95f, 6.96f), frameMat, artMat);
            BuildWallArt(env.transform, new Vector3(3.2f, 1.95f, 6.96f), frameMat, artMat);

            // 左右墙边矮凳（浅木座 + 白色软垫）
            BuildBench(env.transform, new Vector3(-5.35f, 0f, 3.4f), 90f, floorMat);
            BuildBench(env.transform, new Vector3(5.35f, 0f, 3.4f), -90f, floorMat);

            // 四角绿植
            BuildPlant(env.transform, new Vector3(-4.6f, 0f, 5.4f), 1.05f, leafMat, potMat);
            BuildPlant(env.transform, new Vector3(4.6f, 0f, 5.4f), 1.15f, leafMat, potMat);
            BuildPlant(env.transform, new Vector3(-4.8f, 0f, -1.4f), 0.9f, leafMat, potMat);
            BuildPlant(env.transform, new Vector3(4.8f, 0f, -1.4f), 1.0f, leafMat, potMat);

            // 灯光：暖色主光 + 环境补光
            var sun = new GameObject("SunLight", typeof(Light)).GetComponent<Light>();
            sun.transform.SetParent(env.transform, false);
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.95f, 0.86f);
            sun.intensity = 1.05f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.75f;
            sun.transform.rotation = Quaternion.Euler(52f, -32f, 0f);

            AddPointLight(env.transform, "WarmFillL", new Vector3(-3.2f, 2.9f, 2.2f),
                new Color(1f, 0.93f, 0.82f), 0.55f, 12f);
            AddPointLight(env.transform, "WarmFillR", new Vector3(3.2f, 2.9f, 2.2f),
                new Color(1f, 0.93f, 0.82f), 0.55f, 12f);
            AddPointLight(env.transform, "CeilingSoft", new Vector3(0f, 3.15f, 0.8f),
                new Color(1f, 0.97f, 0.92f), 0.5f, 9f);

            log.Add("environment=floor/walls/ceiling/window strips/rug/4 plants/sun/3 warm points");
        }

        private static void BuildPlant(Transform parent, Vector3 basePos, float scale,
            Material leafMat, Material potMat)
        {
            var root = new GameObject("Plant");
            root.transform.SetParent(parent, false);
            root.transform.position = basePos;
            root.transform.localScale = Vector3.one * scale;

            var pot = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pot.name = "Pot";
            DestroyCollider(pot);
            pot.transform.SetParent(root.transform, false);
            pot.transform.localPosition = new Vector3(0f, 0.18f, 0f);
            pot.transform.localScale = new Vector3(0.3f, 0.18f, 0.3f);
            pot.GetComponent<Renderer>().sharedMaterial = potMat;

            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            trunk.name = "Trunk";
            DestroyCollider(trunk);
            trunk.transform.SetParent(root.transform, false);
            trunk.transform.localPosition = new Vector3(0f, 0.48f, 0f);
            trunk.transform.localScale = new Vector3(0.05f, 0.3f, 0.05f);
            trunk.GetComponent<Renderer>().sharedMaterial = potMat;

            // 树冠：多球堆叠成团
            var crown = new[]
            {
                new Vector3(0f, 0.86f, 0f), new Vector3(0.17f, 0.76f, 0.1f),
                new Vector3(-0.16f, 0.78f, -0.08f), new Vector3(0.03f, 0.68f, 0.19f),
                new Vector3(-0.02f, 0.7f, -0.2f)
            };
            for (int i = 0; i < crown.Length; i++)
            {
                var leaf = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                leaf.name = "Crown" + (i + 1);
                DestroyCollider(leaf);
                leaf.transform.SetParent(root.transform, false);
                leaf.transform.localPosition = crown[i];
                float s = i == 0 ? 0.42f : 0.3f;
                leaf.transform.localScale = new Vector3(s, s * 0.85f, s);
                leaf.GetComponent<Renderer>().sharedMaterial = leafMat;
            }
        }

        /// <summary>后墙装饰画框：白色框 + 浅薄荷内板 + 圆形绿点。</summary>
        private static void BuildWallArt(Transform parent, Vector3 position,
            Material frameMat, Material artMat)
        {
            var root = new GameObject("WallArt");
            root.transform.SetParent(parent, false);
            root.transform.position = position;

            AddBox(root.transform, "Frame", Vector3.zero, new Vector3(1.1f, 0.8f, 0.05f),
                frameMat, false);
            AddBox(root.transform, "Canvas", new Vector3(0f, 0f, -0.03f), new Vector3(0.94f, 0.64f, 0.02f),
                artMat, false);

            var dot = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            dot.name = "Dot";
            DestroyCollider(dot);
            dot.transform.SetParent(root.transform, false);
            dot.transform.localPosition = new Vector3(0.18f, 0.1f, -0.05f);
            dot.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            dot.transform.localScale = new Vector3(0.26f, 0.008f, 0.26f);
            dot.GetComponent<Renderer>().sharedMaterial = frameMat;
        }

        /// <summary>墙边矮凳：浅木座 + 两条腿 + 白色软垫。</summary>
        private static void BuildBench(Transform parent, Vector3 position, float yaw,
            Material woodMat)
        {
            var root = new GameObject("Bench");
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

            AddBox(root.transform, "Seat", new Vector3(0f, 0.38f, 0f),
                new Vector3(0.45f, 0.1f, 1.6f), woodMat);
            AddBox(root.transform, "LegA", new Vector3(0f, 0.17f, -0.65f),
                new Vector3(0.4f, 0.34f, 0.1f), woodMat);
            AddBox(root.transform, "LegB", new Vector3(0f, 0.17f, 0.65f),
                new Vector3(0.4f, 0.34f, 0.1f), woodMat);

            var cushion = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cushion.name = "Cushion";
            DestroyCollider(cushion);
            cushion.transform.SetParent(root.transform, false);
            cushion.transform.localPosition = new Vector3(0f, 0.46f, 0f);
            cushion.transform.localScale = new Vector3(0.42f, 0.06f, 1.5f);
            cushion.GetComponent<Renderer>().sharedMaterial =
                CreateMaterial("M_Menu_Cushion", new Color(0.97f, 0.97f, 0.95f), 0.1f, 0f, null);
        }

        // ———————————————————————— 悬浮面板预制体 ————————————————————————

        private static void BuildPanelPrefab(List<string> log)
        {
            var root = new GameObject("pf_main_menu_panel");
            try
            {
                var canvasGo = new GameObject("Canvas_Menu",
                    typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvasGo.transform.SetParent(root.transform, false);
                var rt = canvasGo.GetComponent<RectTransform>();
                rt.sizeDelta = new Vector2(1400f, 1000f);
                rt.localScale = Vector3.one * 0.0012f;
                var canvas = canvasGo.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.WorldSpace;
                var scaler = canvasGo.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.scaleFactor = 1f;
                canvasGo.AddComponent<FloatingPanel>();

                // 柔和阴影 + 白玻璃面板
                AddImage(canvasGo.transform, "Shadow", new Vector2(1560f, 1160f),
                    new Color(0.1f, 0.18f, 0.15f, 0.25f), shadowSprite, true);
                AddImage(canvasGo.transform, "GlassPanel", new Vector2(1400f, 1000f),
                    Glass, roundedSprite, true);

                // 顶部清新绿细条
                AddImage(canvasGo.transform, "AccentBar", new Vector2(1320f, 10f),
                    Accent, roundedSprite, true, new Vector2(0f, 482f));

                // 底部操作提示（两页共用）
                var hint = Label(canvasGo.transform, "HintText", "指向卡片并扣动扳机 · 或鼠标点击",
                    new Vector2(0f, -430f), new Vector2(1200f, 64f), 48, Muted, TextAlignmentOptions.Center);

                // —— 欢迎页：欢迎文字 + 两个模块入口
                var welcomePage = MakePage(canvasGo.transform, "Page_Welcome");
                Label(welcomePage.transform, "Title", "健康生活馆",
                    new Vector2(0f, 345f), new Vector2(1300f, 120f), 112, Ink, TextAlignmentOptions.Center);
                Label(welcomePage.transform, "WelcomeLine", "欢迎回来！今天也要动起来哦",
                    new Vector2(0f, 238f), new Vector2(1300f, 64f), 52, Muted, TextAlignmentOptions.Center);
                Label(welcomePage.transform, "CtaLine", "选择下方模块，开始今天的小运动",
                    new Vector2(0f, 162f), new Vector2(1300f, 54f), 46, Muted, TextAlignmentOptions.Center);
                var experienceCard = BuildModuleCardButton(welcomePage.transform,
                    new Vector2(-320f, -85f), "体验模块", "沉浸式运动体验", Accent);
                var learningCard = BuildModuleCardButton(welcomePage.transform,
                    new Vector2(320f, -85f), "学习模块", "舒缓身心课程",
                    new Color(0.36f, 0.62f, 0.78f));

                // —— 体验模块页：保龄球 + 两个预留位
                var experiencePage = MakePage(canvasGo.transform, "Page_Module_Experience");
                var expBack = BuildModulePageHeader(experiencePage.transform, "体验模块", "沉浸式运动体验");
                var expBowling = BuildSceneCardButton(experiencePage.transform,
                    new Vector2(-450f, -60f), "保龄球", "投球击瓶 · 沉浸式运动", true);
                var expSlotA = BuildPlaceholderCard(experiencePage.transform, new Vector2(0f, -60f), "SlotA");
                var expSlotB = BuildPlaceholderCard(experiencePage.transform, new Vector2(450f, -60f), "SlotB");

                // —— 学习模块页：太极（暂不可用）+ 两个预留位
                var learningPage = MakePage(canvasGo.transform, "Page_Module_Learning");
                var learnBack = BuildModulePageHeader(learningPage.transform, "学习模块", "舒缓身心课程");
                var learnTaiChi = BuildSceneCardButton(learningPage.transform,
                    new Vector2(-450f, -60f), "太极", "舒缓筋骨 · 专注呼吸", false);
                var learnSlotA = BuildPlaceholderCard(learningPage.transform, new Vector2(0f, -60f), "SlotA");
                var learnSlotB = BuildPlaceholderCard(learningPage.transform, new Vector2(450f, -60f), "SlotB");

                // 默认只显示欢迎页
                learningPage.SetActive(false);
                experiencePage.SetActive(false);

                // 控制器 + 模块数据 / 页面引用接线
                var controller = root.AddComponent<MainMenuController>();
                var so = new SerializedObject(controller);
                so.FindProperty("hintText").objectReferenceValue = hint;
                so.FindProperty("welcomePage").objectReferenceValue = welcomePage;
                var pageProps = so.FindProperty("modulePages");
                pageProps.arraySize = 2;
                pageProps.GetArrayElementAtIndex(0).objectReferenceValue = experiencePage;
                pageProps.GetArrayElementAtIndex(1).objectReferenceValue = learningPage;
                var modules = so.FindProperty("modules");
                modules.arraySize = 2;
                FillModule(modules.GetArrayElementAtIndex(0), "体验模块", "沉浸式运动体验",
                    ("保龄球", "BowlingMain", "投球击瓶 · 沉浸式运动", true));
                FillModule(modules.GetArrayElementAtIndex(1), "学习模块", "舒缓身心课程",
                    ("太极", "TaiChi", "舒缓筋骨 · 专注呼吸", false));
                so.ApplyModifiedPropertiesWithoutUndo();

                // 按钮接线
                WireIntButton(experienceCard, controller.SelectModule, 0, log);
                WireIntButton(learningCard, controller.SelectModule, 1, log);
                WireVoidButton(expBack, controller.ShowWelcomePage, log);
                WireVoidButton(learnBack, controller.ShowWelcomePage, log);
                WireSceneButton(expBowling, controller, "BowlingMain", log);
                WireSceneButton(learnTaiChi, controller, "TaiChi", log);
                WireVoidButton(expSlotA, controller.ShowComingSoon, log);
                WireVoidButton(expSlotB, controller.ShowComingSoon, log);
                WireVoidButton(learnSlotA, controller.ShowComingSoon, log);
                WireVoidButton(learnSlotB, controller.ShowComingSoon, log);
                log.Add("pages=Welcome/Module_Experience/Module_Learning 共 3 页");

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out bool success);
                if (!success || prefab == null) throw new Exception("SaveAsPrefabAsset failed: " + PrefabPath);
                log.Add("prefab=" + PrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        /// <summary>创建一页：全尺寸 RectTransform + CanvasGroup（供翻页淡入淡出）。</summary>
        private static GameObject MakePage(Transform parent, string name)
        {
            var page = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup));
            page.transform.SetParent(parent, false);
            var rt = page.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(1400f, 1000f);
            return page;
        }

        /// <summary>欢迎页模块卡：整卡可点，带"点击进入"。</summary>
        private static Button BuildModuleCardButton(Transform page, Vector2 pos,
            string title, string subtitle, Color accent)
        {
            var card = AddImage(page, "Card_" + title, new Vector2(600f, 430f), Mint,
                roundedSprite, true, pos);
            card.GetComponent<Image>().raycastTarget = true;
            var button = card.AddComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(1.04f, 1.04f, 1.04f, 1f);
            colors.pressedColor = new Color(0.92f, 0.92f, 0.92f, 1f);
            button.colors = colors;

            AddImage(card.transform, "Dot", new Vector2(36f, 36f), accent,
                roundedSprite, true, new Vector2(-240f, 155f));
            Label(card.transform, "Title", title,
                new Vector2(-10f, 155f), new Vector2(420f, 76f), 60, Ink, TextAlignmentOptions.Left);
            Label(card.transform, "Subtitle", subtitle,
                new Vector2(0f, 55f), new Vector2(540f, 64f), 48, Muted, TextAlignmentOptions.Center);
            Label(card.transform, "Enter", "点击进入",
                new Vector2(0f, -125f), new Vector2(540f, 64f), 46, accent, TextAlignmentOptions.Center);
            return button;
        }

        /// <summary>模块页头部：返回按钮 + 模块标题/副标题 + 分隔线；返回返回按钮供接线。</summary>
        private static Button BuildModulePageHeader(Transform page, string title, string subtitle)
        {
            // 返回按钮靠左上角，标题居中，避免两者重叠
            var back = BuildSmallButton(page, "BackButton", "返回",
                new Vector2(-580f, 400f), new Vector2(180f, 80f));
            back.GetComponentInChildren<TMP_Text>().fontSize = 48f;
            Label(page, "ModuleTitle", title,
                new Vector2(0f, 400f), new Vector2(900f, 88f), 76, Ink, TextAlignmentOptions.Center);
            Label(page, "ModuleSubtitle", subtitle,
                new Vector2(0f, 298f), new Vector2(1250f, 62f), 50, Muted, TextAlignmentOptions.Center);
            AddImage(page, "Divider", new Vector2(1240f, 3f), Divider, null, false, new Vector2(0f, 245f));
            return back;
        }

        /// <summary>场景卡：可用=绿色点缀+点击进入；不可用=灰点缀+敬请期待。</summary>
        private static Button BuildSceneCardButton(Transform page, Vector2 pos,
            string title, string subtitle, bool available)
        {
            var card = AddImage(page, "Scene_" + title, new Vector2(420f, 460f), Mint,
                roundedSprite, true, pos);
            card.GetComponent<Image>().raycastTarget = true;
            var button = card.AddComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(1.04f, 1.04f, 1.04f, 1f);
            colors.pressedColor = new Color(0.92f, 0.92f, 0.92f, 1f);
            button.colors = colors;

            AddImage(card.transform, "Dot", new Vector2(30f, 30f),
                available ? Accent : Disabled, roundedSprite, true, new Vector2(0f, 165f));
            Label(card.transform, "Title", title,
                new Vector2(0f, 90f), new Vector2(380f, 80f), 66, Ink, TextAlignmentOptions.Center);
            Label(card.transform, "Subtitle", subtitle,
                new Vector2(0f, 18f), new Vector2(400f, 54f), 38, Muted, TextAlignmentOptions.Center);
            Label(card.transform, "Tag", available ? "点击进入" : "敬请期待",
                new Vector2(0f, -125f), new Vector2(380f, 60f), 46,
                available ? Accent : Muted, TextAlignmentOptions.Center);
            return button;
        }

        /// <summary>预留位：只做样式不填文字，点击给"敬请期待"提示。</summary>
        private static Button BuildPlaceholderCard(Transform page, Vector2 pos, string slotName)
        {
            var card = AddImage(page, "SceneSlot_" + slotName, new Vector2(420f, 460f),
                new Color(0.955f, 0.965f, 0.955f, 1f), roundedSprite, true, pos);
            card.GetComponent<Image>().raycastTarget = true;
            var button = card.AddComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(1.02f, 1.02f, 1.02f, 1f);
            colors.pressedColor = new Color(0.93f, 0.93f, 0.93f, 1f);
            button.colors = colors;
            return button;
        }

        private static Button BuildSmallButton(Transform parent, string name, string text,
            Vector2 pos, Vector2 size)
        {
            // 浅薄荷底：白面板上的小按钮需要一点底色才看得出是按钮
            var go = AddImage(parent, name, size, new Color(0.90f, 0.95f, 0.93f, 1f),
                roundedSprite, true, pos);
            go.GetComponent<Image>().raycastTarget = true;
            var button = go.AddComponent<Button>();
            var colors = button.colors;
            colors.highlightedColor = new Color(1.03f, 1.03f, 1.03f, 1f);
            colors.pressedColor = new Color(0.9f, 0.9f, 0.9f, 1f);
            button.colors = colors;
            Label(go.transform, "Label", text, Vector2.zero, size, 42, Ink, TextAlignmentOptions.Center);
            return button;
        }

        private static void WireIntButton(Button button, UnityEngine.Events.UnityAction<int> action,
            int value, List<string> log)
        {
            while (button.onClick.GetPersistentEventCount() > 0)
                UnityEventTools.RemovePersistentListener(button.onClick, 0);
            UnityEventTools.AddIntPersistentListener(button.onClick, action, value);
            log.Add("wired=" + button.name + " -> int(" + value + ")");
        }

        private static void WireVoidButton(Button button, UnityEngine.Events.UnityAction action,
            List<string> log)
        {
            while (button.onClick.GetPersistentEventCount() > 0)
                UnityEventTools.RemovePersistentListener(button.onClick, 0);
            UnityEventTools.AddPersistentListener(button.onClick, action);
            log.Add("wired=" + button.name + " -> method");
        }

        private static void WireSceneButton(Button button, MainMenuController controller,
            string sceneName, List<string> log)
        {
            while (button.onClick.GetPersistentEventCount() > 0)
                UnityEventTools.RemovePersistentListener(button.onClick, 0);
            UnityEventTools.AddStringPersistentListener(button.onClick,
                controller.EnterSceneByName, sceneName);
            log.Add("wired=" + button.name + " -> EnterSceneByName(" + sceneName + ")");
        }

        private static void FillModule(SerializedProperty moduleProp, string title,
            string subtitle, params (string name, string scene, string desc, bool available)[] scenes)
        {
            moduleProp.FindPropertyRelative("moduleTitle").stringValue = title;
            moduleProp.FindPropertyRelative("subtitle").stringValue = subtitle;
            var scenesProp = moduleProp.FindPropertyRelative("scenes");
            scenesProp.arraySize = scenes.Length;
            for (int i = 0; i < scenes.Length; i++)
            {
                var entry = scenesProp.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("displayName").stringValue = scenes[i].name;
                entry.FindPropertyRelative("sceneName").stringValue = scenes[i].scene;
                entry.FindPropertyRelative("description").stringValue = scenes[i].desc;
                entry.FindPropertyRelative("available").boolValue = scenes[i].available;
            }
        }

        private static void PlacePanelInScene(Scene scene, List<string> log)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) throw new Exception("prefab missing: " + PrefabPath);

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            instance.name = "MainMenuPanel";
            instance.transform.position = new Vector3(0f, 1.5f, 0f);
            instance.transform.rotation = Quaternion.identity;
            log.Add("instance=MainMenuPanel @(0,1.5,0)");
        }

        private static void BuildDesktopCamera(List<string> log)
        {
            var camGo = new GameObject("MainCamera", typeof(Camera), typeof(AudioListener),
                typeof(MainMenuCameraGuard));
            camGo.transform.position = new Vector3(0f, 1.6f, -2.6f);
            camGo.transform.rotation = Quaternion.identity;
            var cam = camGo.GetComponent<Camera>();
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 60f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.86f, 0.9f, 0.92f, 1f);
            log.Add("camera=MainCamera @(0,1.6,-2.6) fov=60 (VR 下自动让位)");
        }

        private static void RegisterSceneToBuildSettings(List<string> log)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            int index = scenes.FindIndex(s => s.path == ScenePath);
            if (index >= 0)
            {
                scenes.RemoveAt(index);
            }
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            log.Add("buildSettings=" + ScenePath + " @ index 0");
        }

        // ———————————————————————— 预览渲染 ————————————————————————

        private static void RenderPreviews(List<string> log)
        {
            Directory.CreateDirectory(PreviewDir);
            RenderShot("unity_main_menu_wide.png", new Vector3(0f, 1.6f, -2.6f),
                Quaternion.identity, 60f, log);
            RenderShot("unity_main_menu_panel.png", new Vector3(0f, 1.45f, -1.6f),
                Quaternion.identity, 55f, log);
            RenderShot("unity_main_menu_vr_eye.png", new Vector3(0f, 1.6f, -1.6f),
                Quaternion.identity, 90f, log);
        }

        private static void RenderShot(string fileName, Vector3 camPos, Quaternion camRot,
            float fov, List<string> log)
        {
            const int w = 1600, h = 900;
            var camGo = new GameObject("__MainMenuPreviewCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.transform.position = camPos;
            cam.transform.rotation = camRot;
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 60f;

            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;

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
                File.WriteAllBytes(Path.Combine(PreviewDir, fileName), bytes);
                log.Add("shot=" + fileName + " bytes=" + bytes.Length);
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

        // ———————————————————————— 通用工具 ————————————————————————

        private static GameObject AddBox(Transform parent, string name, Vector3 position,
            Vector3 scale, Material mat, bool keepCollider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            if (!keepCollider) DestroyCollider(go);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        private static void DestroyCollider(GameObject go)
        {
            var collider = go.GetComponent<Collider>();
            if (collider != null) UnityEngine.Object.DestroyImmediate(collider);
        }

        private static void AddPointLight(Transform parent, string name, Vector3 position,
            Color color, float intensity, float range)
        {
            var go = new GameObject(name, typeof(Light));
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            var light = go.GetComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.Soft;
        }

        private static Material CreateMaterial(string name, Color color, float gloss,
            float metallic, Color? emission)
        {
            string path = Root + "/Materials/" + name + ".mat";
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

        private static GameObject AddImage(Transform parent, string name, Vector2 size,
            Color color, Sprite sprite, bool sliced, Vector2? pos = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos ?? Vector2.zero;
            rt.sizeDelta = size;
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            if (sliced && sprite != null) img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            return go;
        }

        private static TextMeshProUGUI Label(Transform parent, string name, string content,
            Vector2 pos, Vector2 size, int fontSize, Color color, TextAlignmentOptions align)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            var t = go.AddComponent<TextMeshProUGUI>();
            t.font = uiFont;
            t.text = content;
            t.fontSize = fontSize;
            t.color = color;
            t.fontStyle = FontStyles.Bold;
            t.alignment = align;
            t.enableWordWrapping = false;
            // 用 Overflow 而不是 Truncate：TMP 在"行高 > 矩形高度"时会整行截断成 0 顶点
            t.overflowMode = TextOverflowModes.Overflow;
            t.richText = false;
            t.raycastTarget = false;
            return t;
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
