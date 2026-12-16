using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SRTP.Tour.Editor.Exhibits
{
    /// <summary>
    /// 地标互动展品（2026-10-19）的网格累加器：顶点、法线、UV、顶点色和三角形。
    /// 三角形按 Unity 的正面规则（顺时针，几何法线 = Cross(b - a, c - a) 指向观看者）。
    /// </summary>
    public sealed class MeshBuilder
    {
        readonly List<Vector3> positions = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int> triangles = new List<int>();

        public int TriangleCount { get { return triangles.Count / 3; } }
        public int VertexCount { get { return positions.Count; } }

        public int AddVertex(Vector3 position, Vector3 normal, Vector2 uv)
        {
            positions.Add(position);
            normals.Add(normal.sqrMagnitude > 0f ? normal.normalized : Vector3.up);
            uvs.Add(uv);
            colors.Add(Color.white);
            return positions.Count - 1;
        }

        /// <summary>按给定顺序加一个三角形（不检查朝向）。</summary>
        public void AddTriangle(int a, int b, int c)
        {
            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        /// <summary>加一个三角形；几何法线与 outward 相反时交换顺序。几乎退化（面积≈0）的三角形丢掉。</summary>
        public void AddTriangleOutward(int a, int b, int c, Vector3 outward)
        {
            var n = Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]);
            if (n.sqrMagnitude < 1e-16f) return;
            if (Vector3.Dot(n, outward) < 0f) AddTriangle(a, c, b);
            else AddTriangle(a, b, c);
        }

        /// <summary>平面 UV：按法线的主轴投影，单位米；从正面看 u 向右、v 向上。</summary>
        public static Vector2 PlanarUv(Vector3 p, Vector3 n)
        {
            float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
            if (ax >= ay && ax >= az) return new Vector2(n.x > 0f ? -p.z : p.z, p.y);
            if (az >= ay) return new Vector2(n.z < 0f ? p.x : -p.x, p.y);
            return new Vector2(p.x, n.y > 0f ? p.z : -p.z);
        }

        /// <summary>
        /// 一个平面凸多边形（点按环形顺序给出），平面法线（硬边）、平面 UV；
        /// 点的环向与 outwardHint 相反时自动翻转，扇形三角化。
        /// </summary>
        public void AddFlatPolygon(IList<Vector3> points, Vector3 outwardHint)
        {
            if (points.Count < 3) return;
            var normal = Vector3.zero; // Newell 法
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 a = points[i], b = points[(i + 1) % points.Count];
                normal.x += (a.y - b.y) * (a.z + b.z);
                normal.y += (a.z - b.z) * (a.x + b.x);
                normal.z += (a.x - b.x) * (a.y + b.y);
            }
            if (normal.sqrMagnitude < 1e-16f) return;
            // Newell 法给出右手法线；Unity 的正面法线 Cross(b - a, c - a) 与它同向（见类说明），所以只按 hint 决定是否反转。
            bool reverse = Vector3.Dot(normal, outwardHint) < 0f;
            normal = (reverse ? -normal : normal).normalized;
            int start = positions.Count;
            for (int k = 0; k < points.Count; k++)
            {
                var p = points[reverse ? points.Count - 1 - k : k];
                AddVertex(p, normal, PlanarUv(p, normal));
            }
            for (int k = 1; k + 1 < points.Count; k++) AddTriangle(start, start + k, start + k + 1);
        }

        /// <summary>一个硬边三角形（自带 3 个顶点），按 outward 定朝向。</summary>
        public void AddFlatTriangle(Vector3 a, Vector3 b, Vector3 c, Vector3 outward)
        {
            AddFlatPolygon(new[] { a, b, c }, outward);
        }

        /// <summary>把 other 变换后并进来（法线用逆转置矩阵）。</summary>
        public MeshBuilder Add(MeshBuilder other, Matrix4x4 matrix)
        {
            var normalMatrix = matrix.inverse.transpose;
            bool flip = matrix.determinant < 0f;
            int offset = positions.Count;
            for (int i = 0; i < other.positions.Count; i++)
            {
                positions.Add(matrix.MultiplyPoint3x4(other.positions[i]));
                var n = normalMatrix.MultiplyVector(other.normals[i]);
                normals.Add(n.sqrMagnitude > 0f ? n.normalized : Vector3.up);
                uvs.Add(other.uvs[i]);
                colors.Add(other.colors[i]);
            }
            for (int i = 0; i < other.triangles.Count; i += 3)
            {
                if (flip) AddTriangle(offset + other.triangles[i], offset + other.triangles[i + 2], offset + other.triangles[i + 1]);
                else AddTriangle(offset + other.triangles[i], offset + other.triangles[i + 1], offset + other.triangles[i + 2]);
            }
            return this;
        }

        public MeshBuilder Add(MeshBuilder other)
        {
            return Add(other, Matrix4x4.identity);
        }

        /// <summary>所有顶点色乘上 color（留给自写着色器的遮蔽；Standard 不读顶点色）。</summary>
        public MeshBuilder Tint(Color color)
        {
            for (int i = 0; i < colors.Count; i++) colors[i] = colors[i] * color;
            return this;
        }

        /// <summary>把 0..1 的 UV 映射到图集里的 rect（文字图集的格子）。</summary>
        public MeshBuilder RemapUv(Rect rect)
        {
            for (int i = 0; i < uvs.Count; i++) uvs[i] = rect.min + Vector2.Scale(uvs[i], rect.size);
            return this;
        }

        /// <summary>UV 整体缩放（贴图按米平铺时用）。</summary>
        public MeshBuilder ScaleUv(Vector2 scale)
        {
            for (int i = 0; i < uvs.Count; i++) uvs[i] = Vector2.Scale(uvs[i], scale);
            return this;
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (positions.Count > 65535) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>
    /// 展品的几何生成（2026-10-19）。单位米，Y 向上，正面朝 −Z。
    /// 约定：立着的基本体（Box、Cylinder、Lathe、FlutedPillar、WindowGrid）的原点在底面中心（y 从 0 起）；
    /// Extrude 沿 Z 居中；Moulding 沿 X 居中；Quad 居中、朝 −Z。
    /// </summary>
    public static class ExhibitMeshKit
    {
        /// <summary>方块（bevel &gt; 0 时 45° 倒角：6 个面 + 12 条倒角 + 8 个角三角）。</summary>
        public static MeshBuilder Box(Vector3 size, float bevel)
        {
            var b = new MeshBuilder();
            float hx = size.x / 2f, hy = size.y / 2f, hz = size.z / 2f;
            float e = Mathf.Clamp(bevel, 0f, Mathf.Min(hx, Mathf.Min(hy, hz)) * 0.95f);
            var lift = new Vector3(0f, hy, 0f);
            Func<Vector3, Vector3> up = p => p + lift;
            // 每个角在三个面上的点（倒角为 0 时三点重合）。
            Func<float, float, float, Vector3> px = (sx, sy, sz) => up(new Vector3(sx * hx, sy * (hy - e), sz * (hz - e)));
            Func<float, float, float, Vector3> py = (sx, sy, sz) => up(new Vector3(sx * (hx - e), sy * hy, sz * (hz - e)));
            Func<float, float, float, Vector3> pz = (sx, sy, sz) => up(new Vector3(sx * (hx - e), sy * (hy - e), sz * hz));
            Action<Vector3[]> poly = pts =>
            {
                var c = Vector3.zero;
                foreach (var p in pts) c += p;
                b.AddFlatPolygon(pts, c / pts.Length - lift);
            };
            float[] s = { -1f, 1f };
            foreach (float k in s)
            {
                poly(new[] { px(k, -1, -1), px(k, -1, 1), px(k, 1, 1), px(k, 1, -1) });
                poly(new[] { py(-1, k, -1), py(-1, k, 1), py(1, k, 1), py(1, k, -1) });
                poly(new[] { pz(-1, -1, k), pz(-1, 1, k), pz(1, 1, k), pz(1, -1, k) });
            }
            if (e <= 0f) return b;
            foreach (float m in s)
                foreach (float n in s)
                {
                    poly(new[] { py(-1, m, n), py(1, m, n), pz(1, m, n), pz(-1, m, n) }); // 沿 X 的棱
                    poly(new[] { px(m, -1, n), px(m, 1, n), pz(m, 1, n), pz(m, -1, n) }); // 沿 Y 的棱
                    poly(new[] { px(m, n, -1), px(m, n, 1), py(m, n, 1), py(m, n, -1) }); // 沿 Z 的棱
                }
            foreach (float sx in s)
                foreach (float sy in s)
                    foreach (float sz in s)
                        poly(new[] { px(sx, sy, sz), py(sx, sy, sz), pz(sx, sy, sz) });
            return b;
        }

        /// <summary>竖直圆柱，侧面平滑法线；caps 时上下用扇形封口。</summary>
        public static MeshBuilder Cylinder(float radius, float height, int sides, bool caps)
        {
            var b = new MeshBuilder();
            sides = Mathf.Max(3, sides);
            var bottom = new int[sides + 1];
            var top = new int[sides + 1];
            for (int i = 0; i <= sides; i++)
            {
                float a = 2f * Mathf.PI * i / sides;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float u = a * radius;
                bottom[i] = b.AddVertex(dir * radius, dir, new Vector2(u, 0f));
                top[i] = b.AddVertex(dir * radius + Vector3.up * height, dir, new Vector2(u, height));
            }
            for (int i = 0; i < sides; i++)
            {
                float a = 2f * Mathf.PI * (i + 0.5f) / sides;
                var outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                b.AddTriangleOutward(bottom[i], bottom[i + 1], top[i + 1], outward);
                b.AddTriangleOutward(bottom[i], top[i + 1], top[i], outward);
            }
            if (!caps) return b;
            foreach (float y in new[] { 0f, height })
            {
                var n = y > 0f ? Vector3.up : Vector3.down;
                int center = b.AddVertex(new Vector3(0f, y, 0f), n, Vector2.zero);
                var ring = new int[sides];
                for (int i = 0; i < sides; i++)
                {
                    float a = 2f * Mathf.PI * i / sides;
                    var p = new Vector3(radius * Mathf.Cos(a), y, radius * Mathf.Sin(a));
                    ring[i] = b.AddVertex(p, n, new Vector2(p.x, p.z));
                }
                for (int i = 0; i < sides; i++) b.AddTriangleOutward(center, ring[i], ring[(i + 1) % sides], n);
            }
            return b;
        }

        /// <summary>
        /// 旋转体：profile 是 (半径, 高度) 点列，从下往上走、外表面在行进方向右侧（例如穹顶从 (r,0) 到 (0,h)）。
        /// 平滑法线；半径为 0 的点（极点）法线竖直。
        /// </summary>
        public static MeshBuilder Lathe(Vector2[] profile, int sides)
        {
            var b = new MeshBuilder();
            sides = Mathf.Max(3, sides);
            int count = profile.Length;
            var profileNormals = new Vector2[count];
            for (int j = 0; j < count; j++)
            {
                var sum = Vector2.zero;
                if (j > 0) { var d = profile[j] - profile[j - 1]; sum += new Vector2(d.y, -d.x).normalized; }
                if (j + 1 < count) { var d = profile[j + 1] - profile[j]; sum += new Vector2(d.y, -d.x).normalized; }
                profileNormals[j] = sum.sqrMagnitude > 0f ? sum.normalized : Vector2.up;
            }
            var lengths = new float[count];
            for (int j = 1; j < count; j++) lengths[j] = lengths[j - 1] + (profile[j] - profile[j - 1]).magnitude;
            var index = new int[count, sides + 1];
            for (int j = 0; j < count; j++)
                for (int i = 0; i <= sides; i++)
                {
                    float a = 2f * Mathf.PI * i / sides;
                    float c = Mathf.Cos(a), s = Mathf.Sin(a);
                    var p = new Vector3(profile[j].x * c, profile[j].y, profile[j].x * s);
                    var n = profile[j].x < 1e-6f
                        ? new Vector3(0f, Mathf.Sign(profileNormals[j].y == 0f ? 1f : profileNormals[j].y), 0f)
                        : new Vector3(profileNormals[j].x * c, profileNormals[j].y, profileNormals[j].x * s);
                    index[j, i] = b.AddVertex(p, n, new Vector2((float)i / sides, lengths[j]));
                }
            for (int j = 0; j + 1 < count; j++)
                for (int i = 0; i < sides; i++)
                {
                    float a = 2f * Mathf.PI * (i + 0.5f) / sides;
                    var mid = (profileNormals[j] + profileNormals[j + 1]).normalized;
                    var outward = new Vector3(mid.x * Mathf.Cos(a), mid.y, mid.x * Mathf.Sin(a));
                    b.AddTriangleOutward(index[j, i], index[j, i + 1], index[j + 1, i + 1], outward);
                    b.AddTriangleOutward(index[j, i], index[j + 1, i + 1], index[j + 1, i], outward);
                }
            return b;
        }

        /// <summary>方柱，每个侧面 flutesPerFace 条竖槽（面分成 2f+1 段，奇数段内凹 0.06w）。</summary>
        public static MeshBuilder FlutedPillar(float width, float height, int flutesPerFace)
        {
            float h = width / 2f;
            int segments = 2 * Mathf.Max(0, flutesPerFace) + 1;
            float step = width / segments, depth = width * 0.06f;
            var outline = new List<Vector2>();
            // 逆时针（从上往下看 x 右、z 上）：底边 → 右边 → 顶边 → 左边；每条边内的凹槽向内偏。
            Vector2[] corners = { new Vector2(-h, -h), new Vector2(h, -h), new Vector2(h, h), new Vector2(-h, h) };
            for (int side = 0; side < 4; side++)
            {
                var from = corners[side];
                var to = corners[(side + 1) % 4];
                var along = (to - from) / width;
                var inward = new Vector2(-along.y, along.x);
                for (int k = 0; k < segments; k++)
                {
                    var a = from + along * (k * step);
                    var c = from + along * ((k + 1) * step);
                    var offset = k % 2 == 1 ? inward * depth : Vector2.zero;
                    outline.Add(a + offset);
                    outline.Add(c + offset);
                }
            }
            // 去掉相邻重复点（每段的终点就是下一段的起点）。
            var clean = new List<Vector2>();
            foreach (var p in outline)
                if (clean.Count == 0 || (clean[clean.Count - 1] - p).sqrMagnitude > 1e-14f) clean.Add(p);
            if (clean.Count > 1 && (clean[0] - clean[clean.Count - 1]).sqrMagnitude <= 1e-14f) clean.RemoveAt(clean.Count - 1);
            outline = clean;
            return Prism(outline.ToArray(), height, 1);
        }

        /// <summary>XY 平面上的简单多边形（凸凹都行），沿 Z 挤出 depth，居中于 z = 0。</summary>
        public static MeshBuilder Extrude(Vector2[] outline, float depth)
        {
            return Prism(outline, depth, 2);
        }

        /// <summary>俯视轮廓（点是 (x, z)）向上挤出 height，底面在 y = 0（古琴琴面这类扁平异形件）。</summary>
        public static MeshBuilder ExtrudeUp(Vector2[] outlineXZ, float height)
        {
            return Prism(outlineXZ, height, 1);
        }

        /// <summary>线脚：profile 是截面 (z, y) 点列，沿 X 拉伸 length，居中于 x = 0。</summary>
        public static MeshBuilder Moulding(Vector2[] profile, float length)
        {
            return Prism(profile, length, 0);
        }

        /// <summary>窗格框：cols × rows 个格子（每格 cell 大小），框条宽和厚都是 frame；x 居中、y 从 0 起、z 居中。</summary>
        public static MeshBuilder WindowGrid(Vector2 cell, int cols, int rows, float frame)
        {
            var b = new MeshBuilder();
            float width = cols * cell.x + (cols + 1) * frame;
            float height = rows * cell.y + (rows + 1) * frame;
            var vertical = Box(new Vector3(frame, height, frame), 0f);
            for (int i = 0; i <= cols; i++)
                b.Add(vertical, Matrix4x4.Translate(new Vector3(-width / 2f + frame / 2f + i * (cell.x + frame), 0f, 0f)));
            var horizontal = Box(new Vector3(width - 2f * frame, frame, frame * 0.98f), 0f);
            for (int j = 0; j <= rows; j++)
                b.Add(horizontal, Matrix4x4.Translate(new Vector3(0f, j * (cell.y + frame), 0f)));
            return b;
        }

        /// <summary>居中、朝 −Z 的矩形面片，UV 0..1（从正面看 u 向右）。贴文字用。</summary>
        public static MeshBuilder Quad(Vector2 size)
        {
            var b = new MeshBuilder();
            float hx = size.x / 2f, hy = size.y / 2f;
            var n = Vector3.back;
            int a = b.AddVertex(new Vector3(-hx, -hy, 0f), n, new Vector2(0f, 0f));
            int c = b.AddVertex(new Vector3(-hx, hy, 0f), n, new Vector2(0f, 1f));
            int d = b.AddVertex(new Vector3(hx, hy, 0f), n, new Vector2(1f, 1f));
            int e = b.AddVertex(new Vector3(hx, -hy, 0f), n, new Vector2(1f, 0f));
            b.AddTriangle(a, c, d);
            b.AddTriangle(a, d, e);
            return b;
        }

        // ------------------------------------------------------------ 内部：棱柱和耳切三角化

        /// <summary>2D 点 (a, b) 加拉伸参数 t 映射到 3D。axis 0：沿 X（t, b, a）；1：沿 Y（a, t, b）；2：沿 Z（a, b, t）。</summary>
        static Vector3 Map(Vector2 p, float t, int axis)
        {
            switch (axis)
            {
                case 0: return new Vector3(t, p.y, p.x);
                case 1: return new Vector3(p.x, t, p.y);
                default: return new Vector3(p.x, p.y, t);
            }
        }

        static MeshBuilder Prism(Vector2[] outline, float length, int axis)
        {
            var b = new MeshBuilder();
            int n = outline.Length;
            if (n < 3) return b;
            float t0 = axis == 1 ? 0f : -length / 2f, t1 = t0 + length;
            float area = SignedArea(outline);
            var axisDir = Map(Vector2.zero, 1f, axis);
            for (int i = 0; i < n; i++)
            {
                var p = outline[i];
                var q = outline[(i + 1) % n];
                var d = q - p;
                if (d.sqrMagnitude < 1e-14f) continue;
                var out2 = area > 0f ? new Vector2(d.y, -d.x) : new Vector2(-d.y, d.x);
                var outward = Map(out2, 0f, axis);
                b.AddFlatPolygon(new[] { Map(p, t0, axis), Map(q, t0, axis), Map(q, t1, axis), Map(p, t1, axis) }, outward);
            }
            var tris = Triangulate(outline);
            for (int k = 0; k < tris.Count; k += 3)
            {
                Vector2 a = outline[tris[k]], c = outline[tris[k + 1]], e = outline[tris[k + 2]];
                b.AddFlatTriangle(Map(a, t0, axis), Map(c, t0, axis), Map(e, t0, axis), -axisDir);
                b.AddFlatTriangle(Map(a, t1, axis), Map(c, t1, axis), Map(e, t1, axis), axisDir);
            }
            return b;
        }

        static float SignedArea(IList<Vector2> pts)
        {
            float area = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector2 a = pts[i], c = pts[(i + 1) % pts.Count];
                area += a.x * c.y - c.x * a.y;
            }
            return area / 2f;
        }

        static float Cross(Vector2 o, Vector2 a, Vector2 c)
        {
            return (a.x - o.x) * (c.y - o.y) - (a.y - o.y) * (c.x - o.x);
        }

        static bool Inside(Vector2 p, Vector2 a, Vector2 c, Vector2 e)
        {
            float d1 = Cross(a, c, p), d2 = Cross(c, e, p), d3 = Cross(e, a, p);
            return d1 >= -1e-12f && d2 >= -1e-12f && d3 >= -1e-12f; // 逆时针三角形内部或边上
        }

        /// <summary>耳切三角化简单多边形，返回原下标三元组（逆时针顺序）。</summary>
        public static List<int> Triangulate(IList<Vector2> pts)
        {
            var result = new List<int>();
            var idx = new List<int>();
            for (int i = 0; i < pts.Count; i++)
            {
                // 共线的中间点不参与端面三角化（侧面照样用它们）。
                Vector2 prev = pts[(i + pts.Count - 1) % pts.Count], next = pts[(i + 1) % pts.Count];
                if (Mathf.Abs(Cross(prev, pts[i], next)) > 1e-12f) idx.Add(i);
            }
            if (SignedArea(pts) < 0f) idx.Reverse();
            int guard = 0;
            while (idx.Count > 3 && guard++ < 10000)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                    Vector2 a = pts[ia], c = pts[ib], e = pts[ic];
                    float turn = Cross(a, c, e);
                    if (Mathf.Abs(turn) <= 1e-12f) { idx.RemoveAt(i); clipped = true; break; } // 切耳后变成共线的点：直接去掉
                    if (turn < 0f) continue; // 凹角
                    bool ear = true;
                    foreach (int j in idx)
                    {
                        if (j == ia || j == ib || j == ic) continue;
                        var q = pts[j];
                        if ((q - a).sqrMagnitude < 1e-16f || (q - c).sqrMagnitude < 1e-16f || (q - e).sqrMagnitude < 1e-16f) continue;
                        if (Inside(q, a, c, e)) { ear = false; break; }
                    }
                    if (!ear) continue;
                    result.Add(ia); result.Add(ib); result.Add(ic);
                    idx.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) break; // 退化输入：剩下的不再三角化
            }
            if (idx.Count == 3) { result.Add(idx[0]); result.Add(idx[1]); result.Add(idx[2]); }
            return result;
        }
    }
}
