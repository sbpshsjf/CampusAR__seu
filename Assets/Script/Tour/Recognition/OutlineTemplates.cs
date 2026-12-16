using System;
using System.Collections.Generic;
using UnityEngine;

namespace SRTP.Tour.Recognition
{
    /// <summary>
    /// 一个视角的描边模板（由 A 包 templates/*.json 转换，见 SRTP/识别/转换模板）。
    /// 多边形是 0–1000 归一化坐标（左上原点），对应 RefWidth×RefHeight 的参考图（A 包按 thumbnail(640,480) 缩小后的尺寸）。
    /// RealWidthMeters 是轮廓左右两端对应的实际宽度（估距离用）。
    /// </summary>
    public sealed class OutlineTemplate
    {
        public string Id;
        public string LandmarkId;
        public string Description;
        public int RefWidth, RefHeight;
        public float RealWidthMeters;
        public List<Vector2[]> Outers = new List<Vector2[]>();
        public List<Vector2[]> Holes = new List<Vector2[]>();
        /// <summary>Holes[i] 属于第 HoleParts[i] 个外环（光栅化按部件：先填外环再扣本部件的洞）。</summary>
        public List<int> HoleParts = new List<int>();
    }

    /// <summary>读 Resources/Recognition/templates.json；纯数据部分（Parse、Rasterize）不调用 Unity API，可在后台线程用。</summary>
    public static class OutlineTemplates
    {
        public const string ResourcePath = "Recognition/templates";

        [Serializable] public sealed class RingData { public int[] points; }
        [Serializable] public sealed class PartData { public int[] outer; public RingData[] holes; }
        [Serializable] public sealed class TemplateData
        {
            public string id, landmarkId, description;
            public int refWidth, refHeight;
            public float realWidthMeters;
            public PartData[] parts;
        }
        [Serializable] public sealed class FileData { public int schemaVersion; public TemplateData[] templates; }

        static List<OutlineTemplate> all;

        public static IList<OutlineTemplate> All
        {
            get
            {
                if (all == null)
                {
                    var asset = Resources.Load<TextAsset>(ResourcePath);
                    all = asset != null ? Parse(asset.text) : new List<OutlineTemplate>();
                    if (asset == null) Debug.LogWarning("[Recognition] Resources/" + ResourcePath + ".json missing");
                }
                return all;
            }
        }

        public static IList<OutlineTemplate> Of(string landmarkId)
        {
            var list = new List<OutlineTemplate>();
            foreach (var t in All) if (t.LandmarkId == landmarkId) list.Add(t);
            return list;
        }

        public static OutlineTemplate Find(string id)
        {
            foreach (var t in All) if (t.Id == id) return t;
            return null;
        }

        /// <summary>测试和转换工具用：丢掉缓存，下次 All 重新读。</summary>
        public static void Reload() { all = null; }

        public static List<OutlineTemplate> Parse(string json)
        {
            var data = JsonUtility.FromJson<FileData>(json);
            var list = new List<OutlineTemplate>();
            if (data == null || data.templates == null) return list;
            foreach (var d in data.templates)
            {
                var t = new OutlineTemplate
                {
                    Id = d.id, LandmarkId = d.landmarkId, Description = d.description,
                    RefWidth = d.refWidth, RefHeight = d.refHeight, RealWidthMeters = d.realWidthMeters,
                };
                if (d.parts != null)
                    foreach (var p in d.parts)
                    {
                        t.Outers.Add(Ring(p.outer));
                        if (p.holes != null)
                            foreach (var h in p.holes) { t.Holes.Add(Ring(h.points)); t.HoleParts.Add(t.Outers.Count - 1); }
                    }
                list.Add(t);
            }
            return list;
        }

        static Vector2[] Ring(int[] flat)
        {
            var ring = new Vector2[flat == null ? 0 : flat.Length / 2];
            for (int i = 0; i < ring.Length; i++) ring[i] = new Vector2(flat[2 * i], flat[2 * i + 1]);
            return ring;
        }

        /// <summary>
        /// 参考尺寸下的掩码（行优先、左上原点，0/255），与 A 包 geometry.rasterize 相同：
        /// 顶点取整 round(x*(w-1)/1000)，每个部件先填外环再扣洞，部件之间取并集；填充算法照搬 Pillow（FillPolygon）。
        /// </summary>
        public static byte[] Rasterize(OutlineTemplate t)
        {
            int w = t.RefWidth, h = t.RefHeight;
            var result = new byte[w * h];
            var layer = new byte[w * h];
            for (int part = 0; part < t.Outers.Count; part++)
            {
                Array.Clear(layer, 0, layer.Length);
                FillPolygon(layer, w, h, Pixels(t.Outers[part], w, h), 255);
                for (int i = 0; i < t.Holes.Count; i++)
                    if (t.HoleParts[i] == part) FillPolygon(layer, w, h, Pixels(t.Holes[i], w, h), 0);
                for (int i = 0; i < layer.Length; i++) result[i] |= layer[i];
            }
            return result;
        }

        static Vector2Int[] Pixels(Vector2[] ring, int w, int h)
        {
            var px = new Vector2Int[ring.Length];
            for (int i = 0; i < ring.Length; i++)
                px[i] = new Vector2Int(RoundHalfEven(ring[i].x * (w - 1) / 1000.0), RoundHalfEven(ring[i].y * (h - 1) / 1000.0));
            return px;
        }

        /// <summary>Python round()：.5 取偶。</summary>
        static int RoundHalfEven(double v) { return (int)Math.Round(v, MidpointRounding.ToEven); }

        struct Edge { public int X0, Y0, XMin, YMin, XMax, YMax; public float Dx; }

        static Edge MakeEdge(int x0, int y0, int x1, int y1)
        {
            var e = new Edge { X0 = x0, Y0 = y0, XMin = Math.Min(x0, x1), XMax = Math.Max(x0, x1), YMin = Math.Min(y0, y1), YMax = Math.Max(y0, y1) };
            e.Dx = y0 == y1 ? 0f : (float)(x1 - x0) / (y1 - y0);
            return e;
        }

        /// <summary>
        /// 填充多边形，逐行照搬 Pillow 12.3 libImaging/Draw.c 的 ImagingDrawPolygon(fill) + polygon_generic（非 alpha 分支）：
        /// 连续同向水平边合并、水平边直接画线、扫描线交点含「拐角连接」修正、ROUND_UP / ROUND_DOWN 取端点；浮点按 float 逐步取整。
        /// </summary>
        public static void FillPolygon(byte[] mask, int w, int h, Vector2Int[] p, byte value)
        {
            int count = p.Length;
            if (count <= 0) return;
            var edges = new List<Edge>();
            int i;
            for (i = 0; i < count - 1; i++)
            {
                int x0 = p[i].x, y0 = p[i].y, x1 = p[i + 1].x, y1 = p[i + 1].y;
                if (y0 == y1 && i != 0 && y0 == p[i - 1].y)
                {
                    // 紧跟在另一条水平边后面的水平边
                    var last = edges[edges.Count - 1];
                    if (x1 > x0 && x0 > p[i - 1].x) { last.XMax = x1; edges[edges.Count - 1] = last; continue; }
                    if (x1 < x0 && x0 < p[i - 1].x) { last.XMin = x1; edges[edges.Count - 1] = last; continue; }
                }
                edges.Add(MakeEdge(x0, y0, x1, y1));
            }
            if (p[i].x != p[0].x || p[i].y != p[0].y) edges.Add(MakeEdge(p[i].x, p[i].y, p[0].x, p[0].y));

            int ymin = h - 1, ymax = 0;
            var table = new List<Edge>();
            foreach (var e in edges)
            {
                ymin = Math.Min(ymin, e.YMin);
                ymax = Math.Max(ymax, e.YMax);
                if (e.YMin == e.YMax) { HLine(mask, w, h, e.XMin, e.YMin, e.XMax, value); continue; }
                table.Add(e);
            }
            if (ymin < 0) ymin = 0;
            if (ymax > h) ymax = h;
            var xx = new float[table.Count * 2];
            for (; ymin <= ymax; ymin++)
            {
                int j = 0;
                for (i = 0; i < table.Count; i++)
                {
                    var cur = table[i];
                    if (ymin < cur.YMin || ymin > cur.YMax) continue;
                    xx[j++] = XAt(cur, ymin);
                    if (ymin == cur.YMax && ymin < ymax)
                    {
                        xx[j] = xx[j - 1];
                        j++;
                    }
                    else if ((ymin == cur.YMin || ymin == cur.YMax) && cur.Dx != 0f)
                    {
                        // 连接不连续的拐角
                        for (int k = 0; k < i; k++)
                        {
                            var other = table[k];
                            if ((ymin != other.YMin && ymin != other.YMax) || other.Dx == 0f) continue;
                            if (RoundF(xx[j - 1]) != RoundF(XAt(other, ymin))) continue;
                            int offset = ymin == cur.YMax ? -1 : 1;
                            float adjacent = XAt(cur, ymin + offset);
                            if (ymin + offset >= other.YMin && ymin + offset <= other.YMax)
                            {
                                float adjacentOther = XAt(other, ymin + offset);
                                if (xx[j - 1] > adjacent + 1 && xx[j - 1] > adjacentOther + 1)
                                    xx[j - 1] = RoundF(Math.Max(adjacent, adjacentOther)) + 1;
                                else if (xx[j - 1] < adjacent - 1 && xx[j - 1] < adjacentOther - 1)
                                    xx[j - 1] = RoundF(Math.Min(adjacent, adjacentOther)) - 1;
                                break;
                            }
                        }
                    }
                }
                Array.Sort(xx, 0, j);
                for (i = 1; i < j; i += 2) HLine(mask, w, h, RoundUp(xx[i - 1]), ymin, RoundDown(xx[i]), value);
            }
        }

        static float XAt(Edge e, int y)
        {
            float t = (float)(y - e.Y0) * e.Dx;
            return (float)(t + e.X0);
        }

        /// <summary>C 的 roundf：.5 远离 0。</summary>
        static float RoundF(float v) { return (float)Math.Round(v, MidpointRounding.AwayFromZero); }

        static int RoundUp(float f) { return f >= 0f ? (int)Math.Floor((float)(f + 0.5f)) : -(int)Math.Floor((float)(Math.Abs(f) + 0.5f)); }

        static int RoundDown(float f) { return f >= 0f ? (int)Math.Ceiling((float)(f - 0.5f)) : -(int)Math.Ceiling((float)(Math.Abs(f) - 0.5f)); }

        static void HLine(byte[] mask, int w, int h, int x0, int y, int x1, byte value)
        {
            if (y < 0 || y >= h) return;
            if (x0 < 0) x0 = 0; else if (x0 >= w) return;
            if (x1 < 0) return; else if (x1 >= w) x1 = w - 1;
            for (int x = x0; x <= x1; x++) mask[y * w + x] = value;
        }
    }
}
