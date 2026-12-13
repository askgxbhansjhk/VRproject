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
    /// 把队友的计分/重置脚本接进 BowlingMain 场景，并把 UI 上的 ScoreText 连起来。
    ///
    /// 修复的三处断链：
    ///   1. 场景里没有任何物体挂 BowlingScore / BowlingReset → 建一个 BowlingScoreManager；
    ///   2. BowlingScore.scoreText 为空 → 指向 BowlingUI 里的 ScoreText(Text)；
    ///   3. 球上的 BowlingThrowable / BowlingBallTestLauncher.bowlingScore 为空
    ///      → 用 SerializedObject 指到同一个 BowlingScore。
    ///
    /// 只改场景，不改任何 prefab 资产、不改队友脚本；可重复运行（幂等）。
    /// 注意：重建 UI 预制体或重摆 UI 实例后，需要重新执行本菜单。
    /// </summary>
    public static class BowlingUIHook
    {
        private const string ScenePath = "Assets/BowlingModule/Scenes/BowlingMain.unity";
        private const string ManagerName = "BowlingScoreManager";
        private const string UIName = "BowlingUI";

        private static string ReportPath => Path.Combine(
            Directory.GetParent(Application.dataPath).FullName, "Tools", "bowling_ui_hook_report.txt");

        [MenuItem("Tools/Bowling/Diagnose UI Layout (Play Mode)")]
        public static void DiagnoseUI()
        {
            var state = UnityEngine.Object.FindObjectOfType<BowlingUIState>();
            if (state == null) { Debug.LogError("[Bowling] 场景中找不到 BowlingUIState"); return; }
            state.DiagnoseLayout();
        }

        [MenuItem("Tools/Bowling/Reset To Start Screen (Play Mode)")]
        public static void ResetToStart()
        {
            var state = UnityEngine.Object.FindObjectOfType<BowlingUIState>();
            if (state == null) { Debug.LogError("[Bowling] 场景中找不到 BowlingUIState"); return; }
            state.ResetToStart();
        }

        [MenuItem("Tools/Bowling/Hook Score Text & Ball References")]
        public static void Hook()
        {
            var log = new List<string>();
            log.Add("time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            try
            {
                var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

                GameObject ui = null;
                GameObject mgr = null;
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (root.name == UIName) ui = root;
                    if (root.name == ManagerName) mgr = root;
                }
                if (ui == null)
                    throw new Exception("BowlingUI 实例不存在，请先执行 Tools > Bowling > Place UI In Scene");

                var node = ui.transform.Find("Canvas_Far/ScorePanel/ScoreCard/ScoreText");
                var scoreText = node != null ? node.GetComponent<TMP_Text>() : null;
                if (scoreText == null) throw new Exception("ScoreText 的 TMP_Text 组件未找到");

                // BowlingScore 与 BowlingReset 必须在同一物体上（Reset.Awake 用 GetComponent 取 Score）
                if (mgr == null) mgr = new GameObject(ManagerName);
                var score = mgr.GetComponent<BowlingScore>();
                if (score == null) score = mgr.AddComponent<BowlingScore>();
                var reset = mgr.GetComponent<BowlingReset>();
                if (reset == null) reset = mgr.AddComponent<BowlingReset>();

                score.scoreText = scoreText;
                EditorUtility.SetDirty(score);
                log.Add("manager=" + ManagerName + " [BowlingScore + BowlingReset]");
                log.Add("scoreText -> BowlingUI/Canvas_Far/ScorePanel/ScoreCard/ScoreText");

                int wired = 0;
                foreach (var root in scene.GetRootGameObjects())
                    WireBallReferences(root.transform, score, ref wired, log);
                log.Add("ball.bowlingScore wired=" + wired);
                if (wired == 0) log.Add("WARN=场景里没有找到球上的投球脚本，请检查球 prefab 实例");

                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new Exception("SaveScene failed: " + ScenePath);
                log.Add("scene saved=" + ScenePath);
                log.Insert(0, "OK=true");
                Debug.Log("[Bowling] score/ball references hooked");
            }
            catch (Exception e)
            {
                log.Insert(0, "OK=false");
                log.Add("ERROR=" + e);
                Debug.LogException(e);
            }
            WriteReport(log);
        }

        private static void WireBallReferences(Transform t, BowlingScore score, ref int wired, List<string> log)
        {
            var go = t.gameObject;
            foreach (var comp in go.GetComponents<Component>())
            {
                if (comp == null) continue;
                if (comp is BowlingThrowable || comp is BowlingBallTestLauncher)
                {
                    var so = new SerializedObject(comp);
                    var prop = so.FindProperty("bowlingScore");
                    if (prop == null)
                    {
                        log.Add("  MISSING FIELD bowlingScore on " + comp.GetType().Name);
                        continue;
                    }
                    prop.objectReferenceValue = score;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    wired++;
                    log.Add("  wired " + comp.GetType().Name + " on " + go.name);
                }
            }
            foreach (Transform child in t)
                WireBallReferences(child, score, ref wired, log);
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
