#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

namespace BowlingModule.Editor
{
    /// <summary>
    /// 原地重建霞鹜文楷 SDF 字体（保持 GUID 不变，prefab 引用不失效）。
    /// 采样点 96 / padding 9：48 采样点放大到 220 号会丢笔画细节导致发虚；
    /// 96 采样点精度翻倍，同样字号明显更锐利。图集 2048² 可容纳全部 100+ 字符。
    /// 只改字体资源，不动任何 UI 预制体、场景或左侧记分板。
    /// </summary>
    public static class BowlingSdfFontPrep
    {
        private const string TtfPath = "Assets/Import/Font/LXGWWENKAI-REGULAR.TTF";
        private const string OutPath = "Assets/BowlingModule/UI/Fonts/TMP_LXGWWenKai_Full SDF.asset";

        private const int SamplingPoint = 96;
        private const int AtlasPadding = 9;
        private const int AtlasSize = 2048;

        private const string Glyphs =
            "0123456789/+-·:()「」　 " +
            "保龄球记分本轮击倒累计总请投结算中个每次束游戏再来局返回键停并重置瓶" +
            "共第点亮剩余准备电脑空格松手视角切特写镜头显示隐藏" +
            "开始结束一得分测试玩家选择定进间按秒稳角度";

        private static string ReportPath => Path.Combine(
            Directory.GetParent(Application.dataPath).FullName, "Tools", "bowling_sdf_prep_report.txt");

        [MenuItem("Tools/Bowling/Prepare SDF Chinese Glyphs")]
        public static void Prepare()
        {
            var log = new List<string>();
            try
            {
                var ttf = AssetDatabase.LoadAssetAtPath<Font>(TtfPath);
                if (ttf == null) throw new Exception("源 TTF 未找到: " + TtfPath);

                var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(OutPath);
                if (existing == null) throw new Exception("目标 SDF 字体不存在（需先创建）: " + OutPath);

                // 1) 用更高采样点生成一个内存字体
                var fresh = TMP_FontAsset.CreateFontAsset(
                    ttf, SamplingPoint, AtlasPadding, GlyphRenderMode.SDFAA,
                    AtlasSize, AtlasSize, AtlasPopulationMode.Dynamic, true);
                if (fresh == null) throw new Exception("CreateFontAsset 失败");

                string missing;
                bool ok = fresh.TryAddCharacters(Glyphs, out missing);
                log.Add("tryAdd=" + ok + " missing=" + (string.IsNullOrEmpty(missing) ? "(无)" : missing));

                // 2) 删除旧字体的子资源（atlas 纹理 / 材质），保留主 asset 与 GUID
                var oldSubs = new List<UnityEngine.Object>();
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(OutPath))
                    if (o != null && o != existing) oldSubs.Add(o);
                foreach (var o in oldSubs) AssetDatabase.RemoveObjectFromAsset(o);
                log.Add("removed old sub-assets=" + oldSubs.Count);

                // 3) 把新字体的 atlas/材质挂为现有 asset 的子资源
                foreach (var tex in fresh.atlasTextures)
                    if (tex != null) { tex.name = existing.name + " Atlas"; AssetDatabase.AddObjectToAsset(tex, existing); }
                if (fresh.material != null)
                {
                    fresh.material.name = existing.name + " Material";
                    AssetDatabase.AddObjectToAsset(fresh.material, existing);
                }

                // 4) 拷贝序列化数据到现有 asset（GUID 不变 → prefab 引用不失效）
                EditorUtility.CopySerialized(fresh, existing);
                // SDF 原生轻度加粗：比 fontStyle Bold 清晰，避免细笔画发虚
                if (existing.material != null && existing.material.HasProperty("_WeightNormal"))
                    existing.material.SetFloat("_WeightNormal", 0.35f);
                // CopySerialized 会把主对象名覆盖成子资源名，恢复成与文件名一致，消除警告
                existing.name = Path.GetFileNameWithoutExtension(OutPath);
                foreach (var tex in existing.atlasTextures)
                    if (tex != null) tex.name = existing.name + " Atlas";
                if (existing.material != null) existing.material.name = existing.name + " Material";
                EditorUtility.SetDirty(existing);
                AssetDatabase.SaveAssets();
                UnityEngine.Object.DestroyImmediate(fresh);
                AssetDatabase.Refresh();

                log.Insert(0, "OK=true");
                log.Add("output=" + OutPath);
                log.Add("samplingPoint=" + SamplingPoint + " padding=" + AtlasPadding + " atlas=" + AtlasSize);
                log.Add("glyphCount=" + existing.characterTable.Count);
                Debug.Log("[Bowling] SDF 字体已原地重建：采样点 " + SamplingPoint + "，字形 " + existing.characterTable.Count);
            }
            catch (Exception e)
            {
                log.Insert(0, "OK=false");
                log.Add("ERROR=" + e);
                Debug.LogException(e);
            }
            var sb = new StringBuilder();
            foreach (var l in log) sb.AppendLine(l);
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, sb.ToString(), Encoding.UTF8);
        }
    }
}
#endif
