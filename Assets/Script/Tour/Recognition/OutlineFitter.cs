using System;
using System.Collections.Generic;
using UnityEngine;

namespace SRTP.Tour.Recognition
{
    /// <summary>拟合结果：Contour 是模板第一条外环经仿射后的快照像素坐标；PixelWidth 是轮廓外接宽（快照像素）。</summary>
    public sealed class OutlineFit
    {
        public string TemplateId;
        public Vector2[] Contour;
        public float Sx, Sy, Dx, Dy;
        public float EdgeSupport, MedianEdgeDistance;
        public float PixelWidth;
        public double ElapsedMs;
    }

    /// <summary>
    /// 边缘对齐（移植 A 包 continuous-deepseek/backend/outline_fit.py，参数不变）：
    /// 灰度 → 3×3 高斯 → Canny(50,130) → 距离变换 → 在 DeepSeek 框内对每个模板搜索缩放与平移，轮廓采样 256 点。
    /// 只用于显示，不参与地标判定。纯 C#、不调用 Unity API，可在后台线程运行（模板轮廓缓存加锁）。
    /// OpenCV 细节照它的定点实现：高斯 [1,2,1]/4（边界反射 101）、Sobel 3×3 + L1 梯度（边界复制）、
    /// 非极大抑制用 tan22.5° 定点比较、8 邻域滞后；距离变换 3×3 倒角 0.955 / 1.3693（DIST_L2, 3）。
    /// </summary>
    public static class OutlineFitter
    {
        const int Low = 50, High = 130;
        const int SampleCount = 256;
        static readonly double[] Sxs = Linspace(.8, 1.1, 7), Sys = Linspace(.75, 1.05, 7), Ds = Linspace(-.08, .08, 9);

        sealed class Shape
        {
            public double[] Ux, Uy;           // 采样点相对外接框中心、按外接框尺寸归一化
            public double X0, X1, Y0, Y1;     // 参考掩码前景外接框
            public bool[][] Bands;            // 左、右、上、下四个方向（|u|≥0.25）
            public bool[] BandAny;
        }

        static readonly Dictionary<string, Shape> Shapes = new Dictionary<string, Shape>();

        public static OutlineFit Fit(byte[] gray, int w, int h, int[] bbox, IList<OutlineTemplate> candidates)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (gray == null || bbox == null || bbox.Length != 4 || candidates == null) return null;
            int left = bbox[0], top = bbox[1], right = bbox[2], bottom = bbox[3];
            if (left >= right || top >= bottom) return null;
            byte[] edges = Canny(Gaussian(gray, w, h), w, h);
            int count = 0;
            foreach (var e in edges) if (e != 0) count++;
            if (count < 40) return null;
            float[] distance = DistanceTransform(edges, w, h);
            double bw = (right - left) * (w - 1) / 1000.0, bh = (bottom - top) * (h - 1) / 1000.0;
            if (bw < 20 || bh < 20) return null;
            double cx = (left + right) * (w - 1) / 2000.0, cy = (top + bottom) * (h - 1) / 2000.0;

            OutlineFit best = null;
            double bestCost = double.PositiveInfinity;
            var values = new double[SampleCount];
            var sorted = new double[SampleCount];
            foreach (var template in candidates)
            {
                var shape = ShapeOf(template);
                if (shape == null) continue;
                int n = shape.Ux.Length;
                double localCost = double.PositiveInfinity, localSupport = 0, localMedian = 0;
                double bsx = 0, bsy = 0, bdx = 0, bdy = 0;
                foreach (double sx in Sxs)
                    foreach (double sy in Sys)
                        foreach (double dx in Ds)
                            foreach (double dy in Ds)
                            {
                                int supported = 0, inside = 0;
                                double clipped = 0;
                                for (int i = 0; i < n; i++)
                                {
                                    int px = (int)Math.Round(cx + dx * bw + shape.Ux[i] * sx * bw, MidpointRounding.ToEven);
                                    int py = (int)Math.Round(cy + dy * bh + shape.Uy[i] * sy * bh, MidpointRounding.ToEven);
                                    double v;
                                    if (px >= 0 && px < w && py >= 0 && py < h) { v = distance[py * w + px]; inside++; }
                                    else v = 20.0;
                                    values[i] = v;
                                    if (v <= 3) supported++;
                                    clipped += Math.Min(v, 6.0);
                                }
                                double fraction = supported / (double)n;
                                if (fraction < .65 || inside / (double)n < .8) continue;
                                bool bandsOk = true;
                                for (int b = 0; b < 4 && bandsOk; b++)
                                {
                                    if (!shape.BandAny[b]) continue;
                                    int inBand = 0, supportedInBand = 0;
                                    for (int i = 0; i < n; i++)
                                        if (shape.Bands[b][i]) { inBand++; if (values[i] <= 3) supportedInBand++; }
                                    bandsOk = supportedInBand / (double)inBand >= .35;
                                }
                                if (!bandsOk) continue;
                                double cost = clipped / n + .15 * (Math.Abs(dx) + Math.Abs(dy));
                                if (!(cost < localCost)) continue;
                                Array.Copy(values, sorted, n);
                                Array.Sort(sorted, 0, n);
                                double median = n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) / 2;
                                if (median > 2.5) continue;
                                localCost = cost; localSupport = fraction; localMedian = median;
                                bsx = sx; bsy = sy; bdx = dx; bdy = dy;
                            }
                if (!(localCost < bestCost)) continue;
                bestCost = localCost;
                best = Build(template, shape, bsx, bsy, bdx, bdy, bw, bh, cx, cy);
                best.EdgeSupport = (float)localSupport;
                best.MedianEdgeDistance = (float)localMedian;
            }
            if (best != null) best.ElapsedMs = watch.Elapsed.TotalMilliseconds;
            return best;
        }

        static OutlineFit Build(OutlineTemplate t, Shape shape, double sx, double sy, double dx, double dy, double bw, double bh, double cx, double cy)
        {
            double ax = sx * bw / (shape.X1 - shape.X0), ay = sy * bh / (shape.Y1 - shape.Y0);
            double tx = cx + dx * bw - ax * (shape.X0 + shape.X1) / 2, ty = cy + dy * bh - ay * (shape.Y0 + shape.Y1) / 2;
            var ring = t.Outers[0];
            var contour = new Vector2[ring.Length];
            float minX = float.MaxValue, maxX = float.MinValue;
            for (int i = 0; i < ring.Length; i++)
            {
                double rx = Math.Round(ring[i].x * (t.RefWidth - 1) / 1000.0, MidpointRounding.ToEven);
                double ry = Math.Round(ring[i].y * (t.RefHeight - 1) / 1000.0, MidpointRounding.ToEven);
                contour[i] = new Vector2((float)(ax * rx + tx), (float)(ay * ry + ty));
                minX = Math.Min(minX, contour[i].x); maxX = Math.Max(maxX, contour[i].x);
            }
            return new OutlineFit
            {
                TemplateId = t.Id, Contour = contour, Sx = (float)sx, Sy = (float)sy, Dx = (float)dx, Dy = (float)dy, PixelWidth = maxX - minX,
            };
        }

        static double[] Linspace(double a, double b, int n)
        {
            var r = new double[n];
            for (int i = 0; i < n; i++) r[i] = a + (b - a) * i / (n - 1);
            return r;
        }

        // ---------- 模板轮廓 ----------

        static Shape ShapeOf(OutlineTemplate t)
        {
            lock (Shapes)
            {
                Shape s;
                if (Shapes.TryGetValue(t.Id, out s)) return s;
                s = BuildShape(t);
                Shapes[t.Id] = s;
                return s;
            }
        }

        static Shape BuildShape(OutlineTemplate t)
        {
            int w = t.RefWidth, h = t.RefHeight;
            byte[] mask = OutlineTemplates.Rasterize(t);
            int x0 = int.MaxValue, x1 = int.MinValue, y0 = int.MaxValue, y1 = int.MinValue;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (mask[y * w + x] != 0) { x0 = Math.Min(x0, x); x1 = Math.Max(x1, x); y0 = Math.Min(y0, y); y1 = Math.Max(y1, y); }
            if (x1 <= x0 || y1 <= y0) return null;
            var points = TraceBoundaries(mask, w, h);
            if (points.Count < 3) return null;
            int n = Math.Min(SampleCount, points.Count);
            var s = new Shape { X0 = x0, X1 = x1, Y0 = y0, Y1 = y1, Ux = new double[n], Uy = new double[n], Bands = new bool[4][], BandAny = new bool[4] };
            for (int b = 0; b < 4; b++) s.Bands[b] = new bool[n];
            for (int i = 0; i < n; i++)
            {
                // np.linspace(0, len-1, n, dtype=int)：等距后截断取整
                int k = n == 1 ? 0 : (int)((double)i * (points.Count - 1) / (n - 1));
                var p = points[k];
                s.Ux[i] = (p.x - (x0 + x1) / 2.0) / (x1 - x0);
                s.Uy[i] = (p.y - (y0 + y1) / 2.0) / (y1 - y0);
                s.Bands[0][i] = -s.Ux[i] >= .25; s.Bands[1][i] = s.Ux[i] >= .25;
                s.Bands[2][i] = -s.Uy[i] >= .25; s.Bands[3][i] = s.Uy[i] >= .25;
                for (int b = 0; b < 4; b++) s.BandAny[b] |= s.Bands[b][i];
            }
            return s;
        }

        static readonly int[] Nx = { 1, 1, 0, -1, -1, -1, 0, 1 };
        static readonly int[] Ny = { 0, 1, 1, 1, 0, -1, -1, -1 };

        /// <summary>
        /// 每个 8 连通前景块的外边界（Moore 邻域跟踪，起点为光栅扫描遇到的第一个像素，逆时针），依次拼接。
        /// 对应 cv2.findContours(RETR_LIST, CHAIN_APPROX_NONE) 的外轮廓；模板掩码没有洞，所以不跟踪洞边界。
        /// </summary>
        static List<Vector2Int> TraceBoundaries(byte[] mask, int w, int h)
        {
            var result = new List<Vector2Int>();
            var labeled = new bool[w * h];
            Func<int, int, bool> fg = (x, y) => x >= 0 && x < w && y >= 0 && y < h && mask[y * w + x] != 0;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (mask[y * w + x] == 0 || labeled[y * w + x]) continue;
                    Flood(mask, labeled, w, h, x, y);
                    if (!fg(x - 1, y)) result.AddRange(Trace(fg, x, y));
                }
            return result;
        }

        static List<Vector2Int> Trace(Func<int, int, bool> fg, int sx, int sy)
        {
            var chain = new List<Vector2Int> { new Vector2Int(sx, sy) };
            int x = sx, y = sy, dir = 4;   // 从左边（背景）开始逆时针找（与 OpenCV 外轮廓同向：先沿左边往下）
            int firstDir = -1;
            for (int guard = 0; guard < 4000000; guard++)
            {
                int found = -1;
                for (int k = 1; k <= 8; k++)
                {
                    int d = (dir - k + 8) % 8;
                    if (fg(x + Nx[d], y + Ny[d])) { found = d; break; }
                }
                if (found < 0) break;                       // 孤立像素
                if (x == sx && y == sy)
                {
                    if (firstDir < 0) firstDir = found;
                    else if (found == firstDir) break;      // 回到起点且走向相同：结束（Jacob 停止条件）
                }
                x += Nx[found]; y += Ny[found];
                if (x == sx && y == sy) { dir = (found + 4) % 8; continue; }
                chain.Add(new Vector2Int(x, y));
                dir = (found + 4) % 8;
            }
            return chain;
        }

        static void Flood(byte[] mask, bool[] labeled, int w, int h, int sx, int sy)
        {
            var stack = new Stack<int>();
            stack.Push(sy * w + sx);
            labeled[sy * w + sx] = true;
            while (stack.Count > 0)
            {
                int i = stack.Pop(), x = i % w, y = i / w;
                for (int d = 0; d < 8; d++)
                {
                    int nx = x + Nx[d], ny = y + Ny[d];
                    if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                    int j = ny * w + nx;
                    if (mask[j] == 0 || labeled[j]) continue;
                    labeled[j] = true;
                    stack.Push(j);
                }
            }
        }

        // ---------- 图像处理（OpenCV 定点实现） ----------

        static int Reflect101(int i, int n) { return i < 0 ? -i : i >= n ? 2 * n - 2 - i : i; }

        /// <summary>GaussianBlur(3×3, σ=0)：核 [1,2,1]/4，8 位定点 (Σ+8)>>4，边界反射 101。</summary>
        public static byte[] Gaussian(byte[] src, int w, int h)
        {
            var dst = new byte[w * h];
            for (int y = 0; y < h; y++)
            {
                int ym = Reflect101(y - 1, h) * w, y0 = y * w, yp = Reflect101(y + 1, h) * w;
                for (int x = 0; x < w; x++)
                {
                    int xm = Reflect101(x - 1, w), xp = Reflect101(x + 1, w);
                    int sum = src[ym + xm] + 2 * src[ym + x] + src[ym + xp]
                            + 2 * (src[y0 + xm] + 2 * src[y0 + x] + src[y0 + xp])
                            + src[yp + xm] + 2 * src[yp + x] + src[yp + xp];
                    dst[y0 + x] = (byte)((sum + 8) >> 4);
                }
            }
            return dst;
        }

        /// <summary>Canny(low 50, high 130, Sobel 3×3 边界复制, L1)，输出 0/255。</summary>
        public static byte[] Canny(byte[] src, int w, int h)
        {
            var dxs = new int[w * h];
            var dys = new int[w * h];
            var mag = new int[w * h];
            for (int y = 0; y < h; y++)
            {
                int ym = Math.Max(y - 1, 0) * w, y0 = y * w, yp = Math.Min(y + 1, h - 1) * w;
                for (int x = 0; x < w; x++)
                {
                    int xm = Math.Max(x - 1, 0), xp = Math.Min(x + 1, w - 1);
                    int gx = (src[ym + xp] + 2 * src[y0 + xp] + src[yp + xp]) - (src[ym + xm] + 2 * src[y0 + xm] + src[yp + xm]);
                    int gy = (src[yp + xm] + 2 * src[yp + x] + src[yp + xp]) - (src[ym + xm] + 2 * src[ym + x] + src[ym + xp]);
                    dxs[y0 + x] = gx; dys[y0 + x] = gy;
                    mag[y0 + x] = Math.Abs(gx) + Math.Abs(gy);
                }
            }
            const int Shift = 15;
            const int Tg22 = 13573;   // (int)(tan(22.5°)·2^15 + 0.5)
            // 0 = 不是边缘，1 = 弱边缘候选，2 = 强边缘
            var state = new byte[w * h];
            var stack = new Stack<int>();
            Func<int, int, int> m = (x, y) => x < 0 || x >= w || y < 0 || y >= h ? 0 : mag[y * w + x];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x, mv = mag[i];
                    if (mv <= Low) continue;
                    int xs = dxs[i], ys = dys[i];
                    long ax = Math.Abs(xs), ay = (long)Math.Abs(ys) << Shift;
                    long tg22x = ax * Tg22;
                    bool keep;
                    if (ay < tg22x) keep = mv > m(x - 1, y) && mv >= m(x + 1, y);
                    else
                    {
                        long tg67x = tg22x + (ax << (Shift + 1));
                        if (ay > tg67x) keep = mv > m(x, y - 1) && mv >= m(x, y + 1);
                        else
                        {
                            int s = (xs ^ ys) < 0 ? -1 : 1;
                            keep = mv > m(x - s, y - 1) && mv > m(x + s, y + 1);
                        }
                    }
                    if (!keep) continue;
                    if (mv > High) { state[i] = 2; stack.Push(i); }
                    else state[i] = 1;
                }
            while (stack.Count > 0)
            {
                int i = stack.Pop(), x = i % w, y = i / w;
                for (int d = 0; d < 8; d++)
                {
                    int nx = x + Nx[d], ny = y + Ny[d];
                    if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                    int j = ny * w + nx;
                    if (state[j] != 1) continue;
                    state[j] = 2;
                    stack.Push(j);
                }
            }
            var edges = new byte[w * h];
            for (int i = 0; i < edges.Length; i++) if (state[i] == 2) edges[i] = 255;
            return edges;
        }

        /// <summary>distanceTransform(255-edges, DIST_L2, 3)：到最近边缘像素的 3×3 倒角距离（横竖 0.955、斜 1.3693，16 位定点）。</summary>
        public static float[] DistanceTransform(byte[] edges, int w, int h)
        {
            const int Scale = 1 << 16;
            int hv = (int)Math.Round(0.955 * Scale), diag = (int)Math.Round(1.3693 * Scale);
            const int Far = int.MaxValue / 4;
            var d = new int[w * h];
            for (int i = 0; i < d.Length; i++) d[i] = edges[i] != 0 ? 0 : Far;
            Func<int, int, int> at = (x, y) => x < 0 || x >= w || y < 0 || y >= h ? Far : d[y * w + x];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (d[i] == 0) continue;
                    int v = d[i];
                    v = Math.Min(v, at(x - 1, y) + hv);
                    v = Math.Min(v, at(x - 1, y - 1) + diag);
                    v = Math.Min(v, at(x, y - 1) + hv);
                    v = Math.Min(v, at(x + 1, y - 1) + diag);
                    d[i] = v;
                }
            for (int y = h - 1; y >= 0; y--)
                for (int x = w - 1; x >= 0; x--)
                {
                    int i = y * w + x;
                    if (d[i] == 0) continue;
                    int v = d[i];
                    v = Math.Min(v, at(x + 1, y) + hv);
                    v = Math.Min(v, at(x + 1, y + 1) + diag);
                    v = Math.Min(v, at(x, y + 1) + hv);
                    v = Math.Min(v, at(x - 1, y + 1) + diag);
                    d[i] = v;
                }
            var result = new float[w * h];
            for (int i = 0; i < d.Length; i++) result[i] = d[i] / (float)Scale;
            return result;
        }
    }
}
