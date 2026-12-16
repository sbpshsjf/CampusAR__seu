#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;
using SRTP.Tour.Recognition;
using UnityEditor;
using UnityEngine;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 菜单 SRTP/识别/转换模板（地标识别回归任务 4，2026-10-22）：把 A 包（D:/recognition/seu_pico）的 16 个视角模板
    /// 转成 Assets/Resources/Recognition/templates.json，并把每个地标的 -r1 参考图缩成长边 384、JPEG 80 的 ref_&lt;地标ID&gt;.bytes。
    /// A 包只读。实际宽度与一句话说明来自用户 2026-10-22 核对过的宽度表（OSM 测量 / 估计）。
    /// </summary>
    public static class ConvertRecognitionTemplates
    {
        public const string SourceRoot = "D:/recognition/seu_pico";
        public const string OutputFolder = "Assets/Resources/Recognition";
        public const int RefLongSide = 384, RefQuality = 80;

        public static readonly string[] Landmarks = { "seu_sipailou_gate", "seu_qiangongyuan", "seu_meian", "seu_auditorium" };

        /// <summary>视角 ID → (一句话说明, 实际宽度 m)。宽度表见 实施记录/宽度表_初稿.md。</summary>
        public static readonly Dictionary<string, KeyValuePair<string, float>> Views = new Dictionary<string, KeyValuePair<string, float>>
        {
            { "gate", V("四牌楼大门，正面看四柱三门", 28f) },
            { "qiangongyuan", V("前工院，正面整片立面", 50f) },
            { "qiangongyuan-side", V("前工院，从左前方斜看长立面", 61f) },
            { "qiangongyuan-front", V("前工院，从左前方斜看主楼", 61f) },
            { "meian", V("梅庵，从左前方看整栋平房", 20f) },
            { "meian-front", V("梅庵，正面看匾额和中段", 12f) },
            { "meian-angle", V("梅庵，沿正面斜看", 15f) },
            { "meian-close", V("梅庵，近看匾额下的窗", 6f) },
            { "meian-old-front", V("梅庵，仰看匾额和门廊", 5f) },
            { "auditorium", V("大礼堂，隔着蘑菇喷泉正面看", 33f) },
            { "auditorium-axis", V("大礼堂，从中央大道两排梧桐之间远看", 33f) },
            { "auditorium-autumn", V("大礼堂，秋天隔着水池正面看", 33f) },
            { "auditorium-winter", V("大礼堂，冬天隔着校庆标志正面看", 33f) },
            { "auditorium-pool", V("大礼堂，隔着蓝色水池正面看", 33f) },
            { "auditorium-fountain-people", V("大礼堂，隔着喷泉和人群正面近看", 33f) },
            { "auditorium-fountain-clear", V("大礼堂，隔着喷泉正面近看", 33f) },
        };

        static KeyValuePair<string, float> V(string text, float width) { return new KeyValuePair<string, float>(text, width); }

        [MenuItem("SRTP/识别/转换模板")]
        public static void ConvertMenu() { Debug.Log("[Recognition] " + Convert()); }

        public static string Convert()
        {
            string templateRoot = SourceRoot + "/continuous-deepseek/templates";
            string apiRefs = SourceRoot + "/api_backend/references";
            var catalog = JObject.Parse(File.ReadAllText(templateRoot + "/catalog.json"));
            var list = new List<OutlineTemplates.TemplateData>();
            foreach (var nameToken in (JArray)catalog["templates"])
            {
                string name = (string)nameToken;
                string id = name.Substring(0, name.Length - 5);
                var spec = JObject.Parse(File.ReadAllText(templateRoot + "/" + name));
                string scope = (string)spec["reference_scope"] ?? "api";
                string refPath = (scope == "module" ? templateRoot + "/references/" : apiRefs + "/") + (string)spec["reference"];
                Vector2Int size = ImageSize(refPath);
                Vector2Int thumb = Thumbnail(size.x, size.y, 640, 480);
                if (!Views.ContainsKey(id)) throw new InvalidOperationException("宽度表里没有视角 " + id);
                var parts = new List<OutlineTemplates.PartData>();
                foreach (JObject part in (JArray)spec["parts"])
                {
                    var holes = new List<OutlineTemplates.RingData>();
                    if (part["holes"] != null)
                        foreach (var h in (JArray)part["holes"]) holes.Add(new OutlineTemplates.RingData { points = Flat(h) });
                    parts.Add(new OutlineTemplates.PartData { outer = Flat(part["outer"]), holes = holes.ToArray() });
                }
                list.Add(new OutlineTemplates.TemplateData
                {
                    id = id, landmarkId = (string)spec["landmark_id"], description = Views[id].Key,
                    refWidth = thumb.x, refHeight = thumb.y, realWidthMeters = Views[id].Value, parts = parts.ToArray(),
                });
            }
            Directory.CreateDirectory(OutputFolder);
            string json = JsonUtility.ToJson(new OutlineTemplates.FileData { schemaVersion = 1, templates = list.ToArray() }, true).Replace("\r\n", "\n") + "\n";
            File.WriteAllText(OutputFolder + "/templates.json", json, new UTF8Encoding(false));
            var sizes = new StringBuilder();
            foreach (var landmark in Landmarks)
            {
                byte[] bytes = ReferenceJpeg(apiRefs + "/" + landmark + "-r1.jpg");
                File.WriteAllBytes(OutputFolder + "/ref_" + landmark + ".bytes", bytes);
                sizes.Append(landmark).Append('=').Append(bytes.Length).Append(' ');
            }
            AssetDatabase.Refresh();
            OutlineTemplates.Reload();
            return "转换了 " + list.Count + " 个模板；参考图字节 " + sizes;
        }

        static int[] Flat(JToken ring)
        {
            var points = (JArray)ring;
            var flat = new int[points.Count * 2];
            for (int i = 0; i < points.Count; i++)
            {
                flat[2 * i] = (int)points[i][0];
                flat[2 * i + 1] = (int)points[i][1];
            }
            return flat;
        }

        static Vector2Int ImageSize(string path)
        {
            var t = new Texture2D(2, 2);
            try
            {
                if (!t.LoadImage(File.ReadAllBytes(path))) throw new InvalidOperationException("读不了图片 " + path);
                return new Vector2Int(t.width, t.height);
            }
            finally { UnityEngine.Object.DestroyImmediate(t); }
        }

        static byte[] ReferenceJpeg(string path)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!t.LoadImage(File.ReadAllBytes(path))) throw new InvalidOperationException("读不了图片 " + path);
                return FrameSnapshot.FromTexture(t, RefLongSide).EncodeJpeg(RefQuality);
            }
            finally { UnityEngine.Object.DestroyImmediate(t); }
        }

        /// <summary>与 Pillow Image.thumbnail(size) 相同的目标尺寸（不放大；按最接近原宽高比取整）。</summary>
        public static Vector2Int Thumbnail(int width, int height, int maxW, int maxH)
        {
            int x = maxW, y = maxH;
            if (x >= width && y >= height) return new Vector2Int(width, height);
            double aspect = width / (double)height;
            if (x / (double)y >= aspect)
            {
                double v = y * aspect;
                int lo = (int)Math.Floor(v), hi = (int)Math.Ceiling(v);
                x = Math.Max(Math.Abs(aspect - lo / (double)y) <= Math.Abs(aspect - hi / (double)y) ? lo : hi, 1);
            }
            else
            {
                double v = x / aspect;
                int lo = (int)Math.Floor(v), hi = (int)Math.Ceiling(v);
                Func<int, double> key = n => n == 0 ? 0 : Math.Abs(aspect - x / (double)n);
                y = Math.Max(key(lo) <= key(hi) ? lo : hi, 1);
            }
            return new Vector2Int(x, y);
        }
    }
}
#endif
