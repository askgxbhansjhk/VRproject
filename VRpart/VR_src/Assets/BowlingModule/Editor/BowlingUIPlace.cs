#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.SceneManagement;

namespace BowlingModule.Editor
{
    /// <summary>
    /// 把 UI 预制体挂进 BowlingMain 场景，并渲染三张实际效果预览图。
    /// 只做摆放与截图，不添加任何玩法逻辑。
    /// </summary>
    public static class BowlingUIPlace
    {
        private const string ScenePath = "Assets/BowlingModule/Scenes/BowlingMain.unity";
        private const string PrefabPath = "Assets/BowlingModule/UI/pf_bowling_ui.prefab";
        private const string InstanceName = "BowlingUI";

        private static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;
        private static string ReportPath => Path.Combine(ProjectRoot, "Tools", "bowling_ui_place_report.txt");
        private static string PreviewDir => Path.Combine(ProjectRoot, "Tools", "preview");

        [MenuItem("Tools/Bowling/Place UI In Scene")]
        public static void Place()
        {
            var log = new List<string>();
            log.Add("time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            try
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
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                log.Add("scene=" + ScenePath);
                log.Add("instance=" + InstanceName);

                Directory.CreateDirectory(PreviewDir);
                RenderShot(inst, "unity_hud_start.png", "start", new Vector3(0f, 1.75f, -2f), 85f, log);
                RenderUIOnly(inst, log);
                RenderShot(inst, "unity_hud_scoreboard.png", "score", new Vector3(0f, 1.75f, -2f), 85f, log);
                RenderShot(inst, "unity_hud_scoreboard_close.png", "score", new Vector3(0f, 2.2f, 12f), 60f, log);
                RenderShot(inst, "unity_hud_final.png", "final", new Vector3(0f, 1.75f, -2f), 85f, log);
                // 俯视同框：确认近处开始面板与左侧墙面记分板分离
                RenderShot(inst, "unity_ui_layout_top.png", "start", new Vector3(2.5f, 3f, -4f), 95f, log, Quaternion.Euler(0f, 18f, 0f));
                RenderScoreVariant(inst, "unity_hud_score_result.png", "击倒 10 个", log);
                RenderScoreVariant(inst, "unity_hud_score_settling.png", "结算中…", log);

                SetMode(inst, "start");
                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                log.Add("finalState=StartPanel visible / Canvas_Far hidden");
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

        private static void SetMode(GameObject inst, string mode)
        {
            var far = inst.transform.Find("Canvas_Far");
            var near = inst.transform.Find("Canvas_Near");
            var start = near != null ? near.Find("StartPanel") : null;
            var final = near != null ? near.Find("FinalPanel") : null;
            var startFrame = near != null ? near.Find("StartPanelFrame") : null;
            var finalFrame = near != null ? near.Find("FinalPanelFrame") : null;
            if (far != null) far.gameObject.SetActive(mode == "score");
            if (near != null) near.gameObject.SetActive(mode != "score");
            if (start != null) start.gameObject.SetActive(mode == "start");
            if (startFrame != null) startFrame.gameObject.SetActive(mode == "start");
            if (final != null) final.gameObject.SetActive(mode == "final");
            if (finalFrame != null) finalFrame.gameObject.SetActive(mode == "final");
        }

        /// <summary>
        /// 用 BowlingScore 运行时会写入的文案临时替换 ScoreText，验证最长文案不会溢出。
        /// 渲染后立即还原，只用于预览，不改变场景最终状态。
        /// </summary>
        private static void RenderScoreVariant(GameObject inst, string fileName, string value, List<string> log)
        {
            var node = inst.transform.Find("Canvas_Far/ScorePanel/ScoreCard/ScoreText");
            var text = node != null ? node.GetComponent<TMP_Text>() : null;
            if (text == null) { log.Add("variant.skip=ScoreText not found"); return; }
            string original = text.text;
            text.text = value;
            try
            {
                RenderShot(inst, fileName, "score", new Vector3(0f, 2.2f, 12f), 60f, log);
                log.Add("variant.text=" + value);
            }
            finally
            {
                text.text = original;
            }
        }

        /// <summary>只渲 UI：临时隐藏场景其它根物体，确认面板本身是否完整。</summary>
        private static void RenderUIOnly(GameObject inst, List<string> log)
        {
            SetMode(inst, "start");
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var hidden = new List<GameObject>();
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root == inst || !root.activeSelf) continue;
                root.SetActive(false);
                hidden.Add(root);
            }
            try
            {
                RenderShot(inst, "unity_ui_only_start.png", "start", new Vector3(0f, 1.75f, -2f), 85f, log);
            }
            finally
            {
                foreach (var go in hidden) go.SetActive(true);
            }
        }

        private static void RenderShot(GameObject inst, string fileName, string mode, Vector3 camPos, float fov, List<string> log, Quaternion? rot = null)
        {
            SetMode(inst, mode);
            var canvases = inst.GetComponentsInChildren<Canvas>(true);
            foreach (var c in canvases)
                log.Add("canvas." + c.name + " pos=" + c.transform.position + " active=" + c.gameObject.activeInHierarchy);

            var camGo = new GameObject("__BowlingPreviewCamera");
            var cam = camGo.AddComponent<Camera>();
            cam.transform.position = camPos;
            cam.transform.rotation = rot ?? Quaternion.identity;
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 120f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.05f, 0.07f, 0.09f, 1f);

            const int w = 1600, h = 900;
            var rt = new RenderTexture(w, h, 24);
            cam.targetTexture = rt;
            foreach (var c in canvases) c.worldCamera = cam;
            // 预热：SetMode 刚切换过 active，Canvas 需重建两帧才能出现在渲染里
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
            var path = Path.Combine(PreviewDir, fileName);
            File.WriteAllBytes(path, bytes);
            log.Add("shot=" + fileName + " bytes=" + bytes.Length);

            RenderTexture.active = null;
            cam.targetTexture = null;
            foreach (var c in canvases) c.worldCamera = null;
            UnityEngine.Object.DestroyImmediate(tex);
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(camGo);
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
