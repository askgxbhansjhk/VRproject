#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace BowlingModule.Editor
{
    /// <summary>
    /// BowlingModule 资源装配：材质 / Tag / 碰撞体 / 刚体 / Prefab。
    /// 只在 Assets/BowlingModule/ 下产出资源；Tag 需要写入 ProjectSettings/TagManager.asset。
    /// 不修改任何场景，不触碰模块外的资源。
    /// </summary>
    public static class BowlingSetup
    {
        private const string Root = "Assets/BowlingModule";
        private const string ModelBall = Root + "/Models/SM_Bowling_Ball.fbx";
        private const string ModelPin = Root + "/Models/SM_Bowling_Pin.fbx";
        private const string TexBall = Root + "/Materials/Textures/T_BowlingBall_Albedo.png";
        private const string TexPin = Root + "/Materials/Textures/T_BowlingPin_Albedo.png";
        private const string MatBallPath = Root + "/Materials/M_BowlingBall.mat";
        private const string MatPinPath = Root + "/Materials/M_BowlingPin.mat";
        private const string PrefabBallPath = Root + "/Prefabs/pf_bowling_ball.prefab";
        private const string PrefabPinPath = Root + "/Prefabs/pf_bowling_pin.prefab";

        private const float BallDiameter = 0.217f;   // 真实保龄球直径
        private const float PinHeight = 0.380f;      // 真实球瓶高度
        private const float BallMass = 6f;
        private const float PinMass = 1.5f;

        private static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;
        private static string ReportPath => Path.Combine(ProjectRoot, "Tools", "bowling_setup_report.txt");

        [MenuItem("Tools/Bowling/Build Prefabs")]
        public static void BuildAll()
        {
            var log = new List<string>();
            log.Add("time=" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            log.Add("unity=" + Application.unityVersion);
            try
            {
                Directory.CreateDirectory(Path.Combine(ProjectRoot, Root, "Materials"));
                Directory.CreateDirectory(Path.Combine(ProjectRoot, Root, "Prefabs"));

                EnsureTag("Ball", log);
                EnsureTag("Pin", log);

                var ballMat = GetOrCreateMaterial(MatBallPath, TexBall, 0.85f, 0.05f, log);
                var pinMat = GetOrCreateMaterial(MatPinPath, TexPin, 0.50f, 0.00f, log);

                log.Add("wood.M_Wood_Lane=" + (AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/M_Wood_Lane.mat") != null ? "present" : "MISSING"));
                log.Add("wood.M_Wood_Dark=" + (AssetDatabase.LoadAssetAtPath<Material>(Root + "/Materials/M_Wood_Dark.mat") != null ? "present" : "MISSING"));

                BuildPrefab(ModelBall, PrefabBallPath, "Ball", BallMass, BallDiameter, true, ballMat, log);
                BuildPrefab(ModelPin, PrefabPinPath, "Pin", PinMass, PinHeight, false, pinMat, log);

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                log.Insert(0, "OK=true");
                log.Add("scene=untouched");
                log.Add("notes=models are CC0 (CC0Tree / Skywolf Game Studios)");
                Debug.Log("[Bowling] prefabs built: " + PrefabBallPath + " , " + PrefabPinPath);
            }
            catch (Exception e)
            {
                log.Insert(0, "OK=false");
                log.Add("ERROR=" + e.GetType().Name + ": " + e.Message);
                Debug.LogException(e);
            }
            WriteReport(log);
        }

        public static bool InputsReady()
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>(ModelBall) != null
                && AssetDatabase.LoadAssetAtPath<GameObject>(ModelPin) != null
                && AssetDatabase.LoadAssetAtPath<Texture2D>(TexBall) != null
                && AssetDatabase.LoadAssetAtPath<Texture2D>(TexPin) != null;
        }

        /// <summary>已有成品时不再自动重建，避免覆盖后续在编辑器里的人工调整。</summary>
        public static bool OutputsExist()
        {
            return File.Exists(Path.Combine(ProjectRoot, PrefabBallPath))
                && File.Exists(Path.Combine(ProjectRoot, PrefabPinPath));
        }

        private static void EnsureTag(string tag, List<string> log)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0)
            {
                log.Add("tag." + tag + "=ERROR TagManager not found");
                return;
            }
            var so = new SerializedObject(assets[0]);
            var tags = so.FindProperty("tags");
            if (tags == null)
            {
                log.Add("tag." + tag + "=ERROR tags property missing");
                return;
            }
            for (int i = 0; i < tags.arraySize; i++)
            {
                if (tags.GetArrayElementAtIndex(i).stringValue == tag)
                {
                    log.Add("tag." + tag + "=existing");
                    return;
                }
            }
            tags.InsertArrayElementAtIndex(tags.arraySize);
            tags.GetArrayElementAtIndex(tags.arraySize - 1).stringValue = tag;
            so.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            log.Add("tag." + tag + "=added to TagManager");
        }

        private static Material GetOrCreateMaterial(string path, string texPath, float gloss, float metallic, List<string> log)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                var shader = Shader.Find("Standard");
                if (shader == null) throw new Exception("Standard shader not found");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
                log.Add("material." + Path.GetFileName(path) + "=created");
            }
            else
            {
                log.Add("material." + Path.GetFileName(path) + "=updated");
            }
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex != null)
            {
                mat.SetTexture("_MainTex", tex);
                mat.SetTextureScale("_MainTex", Vector2.one);
                mat.SetTextureOffset("_MainTex", Vector2.zero);
            }
            else
            {
                log.Add("material." + Path.GetFileName(path) + "=WARN texture missing " + texPath);
            }
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", gloss);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Bounds BoundsOf(GameObject go)
        {
            var renderers = go.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(Vector3.zero, Vector3.one);
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        private static void BuildPrefab(string modelPath, string prefabPath, string tag, float mass,
            float targetSize, bool isBall, Material mat, List<string> log)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            if (model == null) throw new Exception("model not imported: " + modelPath);

            var root = new GameObject(Path.GetFileNameWithoutExtension(prefabPath));
            try
            {
                var child = UnityEngine.Object.Instantiate(model);
                child.name = "Model";
                child.transform.SetParent(root.transform, false);
                child.transform.localPosition = Vector3.zero;
                child.transform.localRotation = Quaternion.identity;
                child.transform.localScale = Vector3.one;

                Bounds b = BoundsOf(child);
                Vector3 originalSize = b.size;
                string rotation = "none";

                // 若瓶子的长轴不在 Y 上，把它立起来（FBX 导出轴向差异）
                if (!isBall && (b.size.z > b.size.y * 1.2f || b.size.x > b.size.y * 1.2f))
                {
                    if (b.size.z >= b.size.x)
                    {
                        child.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                        rotation = "-90 X";
                    }
                    else
                    {
                        child.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                        rotation = "+90 Z";
                    }
                    b = BoundsOf(child);
                }

                float current = isBall ? Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) : b.size.y;
                if (current < 1e-5f) throw new Exception("invalid model bounds for " + modelPath);
                float s = targetSize / current;
                child.transform.localScale = new Vector3(s, s, s);
                b = BoundsOf(child);

                // 把几何中心移到预制体根节点，刚体质心即为视觉中心
                child.transform.localPosition = -b.center;
                b = BoundsOf(child);

                foreach (var r in child.GetComponentsInChildren<Renderer>())
                {
                    var slots = r.sharedMaterials;
                    var assigned = new Material[slots.Length == 0 ? 1 : slots.Length];
                    for (int i = 0; i < assigned.Length; i++) assigned[i] = mat;
                    r.sharedMaterials = assigned;
                }

                try
                {
                    root.tag = tag;
                }
                catch (Exception e)
                {
                    log.Add("tag." + tag + "=ERROR " + e.Message);
                }

                string collider;
                if (isBall)
                {
                    var c = root.AddComponent<SphereCollider>();
                    c.center = b.center;
                    c.radius = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z)) * 0.5f;
                    collider = "SphereCollider radius=" + c.radius.ToString("F4");
                }
                else
                {
                    var c = root.AddComponent<CapsuleCollider>();
                    c.direction = 1; // Y 轴
                    c.center = b.center;
                    c.height = b.size.y;
                    c.radius = Mathf.Min(b.size.x, b.size.z) * 0.5f;
                    collider = "CapsuleCollider height=" + c.height.ToString("F4") + " radius=" + c.radius.ToString("F4") + " direction=Y";
                }

                var rb = root.AddComponent<Rigidbody>();
                rb.mass = mass;
                rb.useGravity = true;
                rb.isKinematic = false;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
                rb.interpolation = RigidbodyInterpolation.Interpolate;

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                if (prefab == null) throw new Exception("SaveAsPrefabAsset failed: " + prefabPath);

                string key = isBall ? "ball" : "pin";
                log.Add(key + ".prefab=" + prefabPath);
                log.Add(key + ".tag=" + root.tag);
                log.Add(key + ".collider=" + collider);
                log.Add(key + ".rigidbody.mass=" + rb.mass.ToString("F1"));
                log.Add(key + ".rigidbody.gravity=" + rb.useGravity + " kinematic=" + rb.isKinematic);
                log.Add(key + ".material=" + mat.name);
                log.Add(key + ".originalSize=(" + originalSize.x.ToString("F4") + "," + originalSize.y.ToString("F4") + "," + originalSize.z.ToString("F4") + ")");
                log.Add(key + ".finalSize=(" + b.size.x.ToString("F4") + "," + b.size.y.ToString("F4") + "," + b.size.z.ToString("F4") + ")");
                log.Add(key + ".rotation=" + rotation + " scale=" + s.ToString("F4"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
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

    /// <summary>Unity 打开项目后自动执行一次；失败会重试，也可用菜单手动重跑。</summary>
    [InitializeOnLoad]
    public static class BowlingAutoBuild
    {
        private const string DoneKey = "BowlingModule.AutoBuild.Done";
        private static double nextTry;

        static BowlingAutoBuild()
        {
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            if (SessionState.GetBool(DoneKey, false))
            {
                EditorApplication.update -= Tick;
                return;
            }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (EditorApplication.timeSinceStartup < nextTry) return;
            nextTry = EditorApplication.timeSinceStartup + 0.5;

            if (!BowlingSetup.InputsReady()) return;
            if (BowlingSetup.OutputsExist())
            {
                SessionState.SetBool(DoneKey, true);
                EditorApplication.update -= Tick;
                return;
            }
            try
            {
                BowlingSetup.BuildAll();
                SessionState.SetBool(DoneKey, true);
                EditorApplication.update -= Tick;
            }
            catch (Exception e)
            {
                Debug.LogError("[Bowling] auto build failed: " + e);
            }
        }
    }
}
#endif
