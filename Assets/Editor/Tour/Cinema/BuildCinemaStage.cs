#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SRTP.Tour.Cinema;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SRTP.Tour.Editor.Cinema
{
    /// <summary>
    /// 程序化高拟真 3D 影院放映厅构建器（v2）：
    /// - R=15 m 微弧形 16:9 IMAX 巨幕（48 段平滑柱面网格）+ 同曲率斜切黑丝绒画框与香槟金饰线；
    /// - 44 段连续正弦曲面丝绒舞台大幕（平滑法线 + 褶皱环境光遮蔽 AO）；
    /// - 两侧黑胡桃木 3D 竖向木格栅吸音柱 + 斜切吸音软包墙板 + 14 边形圆筒上下双头洗墙壁灯；
    /// - 真实 6 级阶梯看台与双侧台阶过道、防滑暗铜压条及嵌入式暖光台阶灯带、深胡桃木弧形舞台；
    /// - 弧形环绕排布的人体工学影院座椅（多段曲面倾仰靠背、真皮头枕、瀑布前沿座垫、带圆形金属杯架的宽扶手、发光排号牌）；
    /// - 多层跌级吸音吊顶、暗藏灯槽、后墙放映窗与头顶柔和丁达尔放映光束（CinemaBeam）。
    /// 所有渲染器关闭阴影投射与接收（符合任务 13 规范），默认停用，打开「影像」时由 MediaPanel 激活。
    /// </summary>
    public static class BuildCinemaStage
    {
        public const string RootFolder = "Assets/Tour/Cinema";
        public const string HallMeshPath = RootFolder + "/CinemaHallMesh.asset";
        public const string ScreenMeshPath = RootFolder + "/CinemaScreenMesh.asset";
        public const string BeamMeshPath = RootFolder + "/CinemaBeamMesh.asset";
        public const string HallMatPath = RootFolder + "/CinemaHall.mat";
        public const string ScreenMatPath = RootFolder + "/CinemaScreen.mat";
        public const string BeamMatPath = RootFolder + "/CinemaBeam.mat";
        public const string HallShaderPath = RootFolder + "/Shaders/CinemaHall.shader";
        public const string ScreenShaderPath = RootFolder + "/Shaders/CinemaScreen.shader";
        public const string BeamShaderPath = RootFolder + "/Shaders/CinemaBeam.shader";
        public const string StageName = "TourCinemaStage";
        const string UndoName = "Build Cinema Stage";

        const int MAT_FABRIC_WALL = 0;
        const int MAT_WALNUT_WOOD = 1;
        const int MAT_VELVET_CURTAIN = 2;
        const int MAT_SEAT_PLUSH = 3;
        const int MAT_SEAT_LEATHER = 4;
        const int MAT_STAGE_FLOOR = 5;
        const int MAT_CARPET = 6;
        const int MAT_METAL_BRASS = 7;

        sealed class HallBuilder
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<Vector3> norms = new List<Vector3>();
            readonly List<Vector2> uvs = new List<Vector2>();
            readonly List<Vector2> uv2s = new List<Vector2>();
            readonly List<Color> cols = new List<Color>();
            readonly List<int> tris = new List<int>();

            public int TriangleCount { get { return tris.Count / 3; } }

            public int AddRawVertex(Vector3 p, Vector3 n, Vector2 uv, int matId, float ao, Color col, float emit = 0f)
            {
                verts.Add(p);
                norms.Add(n.sqrMagnitude > 1e-8f ? n.normalized : Vector3.up);
                uvs.Add(uv);
                uv2s.Add(new Vector2(matId, Mathf.Clamp01(ao)));
                cols.Add(new Color(col.r, col.g, col.b, Mathf.Clamp01(emit)));
                return verts.Count - 1;
            }

            public void AddTri(int a, int b, int c)
            {
                tris.Add(a);
                tris.Add(b);
                tris.Add(c);
            }

            static Vector2 MetricUv(Vector3 p, Vector3 n)
            {
                float ax = Mathf.Abs(n.x), ay = Mathf.Abs(n.y), az = Mathf.Abs(n.z);
                if (ax >= ay && ax >= az) return new Vector2(p.z, p.y);
                if (az >= ay) return new Vector2(p.x, p.y);
                return new Vector2(p.x, p.z);
            }

            public void AddQuad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 outwardHint, int matId, Color col,
                float ao0 = 1f, float ao1 = 1f, float ao2 = 1f, float ao3 = 1f, float emit = 0f)
            {
                Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);
                if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(p2 - p0, p3 - p0);
                if (n.sqrMagnitude < 1e-12f) return;
                bool rev = Vector3.Dot(n, outwardHint) < 0f;
                n = (rev ? -n : n).normalized;

                int i0 = AddRawVertex(p0, n, MetricUv(p0, n), matId, ao0, col, emit);
                int i1 = AddRawVertex(p1, n, MetricUv(p1, n), matId, ao1, col, emit);
                int i2 = AddRawVertex(p2, n, MetricUv(p2, n), matId, ao2, col, emit);
                int i3 = AddRawVertex(p3, n, MetricUv(p3, n), matId, ao3, col, emit);

                if (!rev) { AddTri(i0, i1, i2); AddTri(i0, i2, i3); }
                else { AddTri(i0, i2, i1); AddTri(i0, i3, i2); }
            }

            public void AddBox(Vector3 center, Vector3 size, int matId, Color col, float aoBottom = 0.72f, float aoTop = 1f, float emit = 0f, bool bottom = true, bool back = true)
            {
                AddOrientedBox(Vector3.zero, Quaternion.identity, center, size, matId, col, aoBottom, aoTop, emit, bottom, back);
            }

            public void AddOrientedBox(Vector3 pivot, Quaternion rot, Vector3 localCenter, Vector3 size, int matId, Color col,
                float aoBottom = 0.75f, float aoTop = 1f, float emit = 0f, bool bottom = true, bool back = true)
            {
                Vector3 h = size * 0.5f;
                Vector3 P(float x, float y, float z) => pivot + rot * (localCenter + new Vector3(x, y, z));

                Vector3 p000 = P(-h.x, -h.y, -h.z);
                Vector3 p001 = P(-h.x, -h.y,  h.z);
                Vector3 p010 = P(-h.x,  h.y, -h.z);
                Vector3 p011 = P(-h.x,  h.y,  h.z);
                Vector3 p100 = P( h.x, -h.y, -h.z);
                Vector3 p101 = P( h.x, -h.y,  h.z);
                Vector3 p110 = P( h.x,  h.y, -h.z);
                Vector3 p111 = P( h.x,  h.y,  h.z);

                AddQuad(p000, p010, p110, p100, rot * Vector3.back,    matId, col, aoBottom, aoTop, aoTop, aoBottom, emit);
                if (back) AddQuad(p101, p111, p011, p001, rot * Vector3.forward, matId, col, aoBottom, aoTop, aoTop, aoBottom, emit);
                AddQuad(p001, p011, p010, p000, rot * Vector3.left,    matId, col, aoBottom, aoTop, aoTop, aoBottom, emit);
                AddQuad(p100, p110, p111, p101, rot * Vector3.right,   matId, col, aoBottom, aoTop, aoTop, aoBottom, emit);
                AddQuad(p010, p011, p111, p110, rot * Vector3.up,      matId, col, aoTop, aoTop, aoTop, aoTop, emit);
                if (bottom) AddQuad(p001, p000, p100, p101, rot * Vector3.down, matId, col, aoBottom, aoBottom, aoBottom, aoBottom, emit);
            }

            /// <summary>平滑法线圆柱 / 圆台（壁灯筒身、杯架、头枕圆弧等）。</summary>
            public void AddCylinder(Vector3 baseCenter, Quaternion rot, float radiusBottom, float radiusTop, float height, int segs,
                int matId, Color col, bool capTop = true, bool capBottom = false, float aoBottom = 0.8f, float aoTop = 1f, float emit = 0f, bool inwardNormals = false)
            {
                int ringStart = verts.Count;
                float flip = inwardNormals ? -1f : 1f;
                for (int i = 0; i <= segs; i++)
                {
                    float t = (float)i / segs;
                    float ang = t * Mathf.PI * 2f;
                    float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                    Vector3 radial = rot * new Vector3(cs, 0f, sn);
                    Vector3 pBot = baseCenter + radial * radiusBottom;
                    Vector3 pTop = baseCenter + rot * new Vector3(0f, height, 0f) + radial * radiusTop;
                    AddRawVertex(pBot, radial * flip, new Vector2(t * 2f * Mathf.PI * radiusBottom, 0f), matId, aoBottom, col, emit);
                    AddRawVertex(pTop, radial * flip, new Vector2(t * 2f * Mathf.PI * radiusTop, height), matId, aoTop, col, emit);
                }
                for (int i = 0; i < segs; i++)
                {
                    int b0 = ringStart + i * 2;
                    int t0 = b0 + 1;
                    int b1 = b0 + 2;
                    int t1 = b0 + 3;
                    if (!inwardNormals) { AddTri(b0, t0, t1); AddTri(b0, t1, b1); }
                    else { AddTri(b0, t1, t0); AddTri(b0, b1, t1); }
                }

                if (capTop && radiusTop > 1e-4f)
                {
                    Vector3 topCenter = baseCenter + rot * new Vector3(0f, height, 0f);
                    Vector3 upN = rot * Vector3.up * flip;
                    int cIdx = AddRawVertex(topCenter, upN, Vector2.zero, matId, aoTop, col, emit);
                    int capStart = verts.Count;
                    for (int i = 0; i <= segs; i++)
                    {
                        float ang = (float)i / segs * Mathf.PI * 2f;
                        Vector3 radial = new Vector3(Mathf.Cos(ang) * radiusTop, height, Mathf.Sin(ang) * radiusTop);
                        AddRawVertex(baseCenter + rot * radial, upN, new Vector2(radial.x, radial.z), matId, aoTop, col, emit);
                    }
                    for (int i = 0; i < segs; i++)
                    {
                        if (!inwardNormals) AddTri(cIdx, capStart + i + 1, capStart + i);
                        else AddTri(cIdx, capStart + i, capStart + i + 1);
                    }
                }
                if (capBottom && radiusBottom > 1e-4f)
                {
                    Vector3 downN = rot * Vector3.down * flip;
                    int cIdx = AddRawVertex(baseCenter, downN, Vector2.zero, matId, aoBottom, col, emit);
                    int capStart = verts.Count;
                    for (int i = 0; i <= segs; i++)
                    {
                        float ang = (float)i / segs * Mathf.PI * 2f;
                        Vector3 radial = new Vector3(Mathf.Cos(ang) * radiusBottom, 0f, Mathf.Sin(ang) * radiusBottom);
                        AddRawVertex(baseCenter + rot * radial, downN, new Vector2(radial.x, radial.z), matId, aoBottom, col, emit);
                    }
                    for (int i = 0; i < segs; i++)
                    {
                        if (!inwardNormals) AddTri(cIdx, capStart + i, capStart + i + 1);
                        else AddTri(cIdx, capStart + i + 1, capStart + i);
                    }
                }
            }

            /// <summary>真实中空金属圆环杯架（香槟金镂空圆环上沿 + 内凹深色杯槽，无实心圆片封顶）。</summary>
            public void AddHollowCupholder(Vector3 topCenter, Quaternion rot, float rOuter, float rInner, float lipH, float wellDepth, int segs, Color rimCol, Color wellCol)
            {
                AddCylinder(topCenter - rot * new Vector3(0f, lipH, 0f), rot, rOuter, rOuter, lipH, segs,
                    MAT_METAL_BRASS, rimCol, false, false, 0.85f, 1.0f);

                Vector3 upN = rot * Vector3.up;
                int ringStart = verts.Count;
                for (int i = 0; i <= segs; i++)
                {
                    float ang = (float)i / segs * Mathf.PI * 2f;
                    float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                    Vector3 dir = new Vector3(cs, 0f, sn);
                    AddRawVertex(topCenter + rot * (dir * rInner), upN, new Vector2(cs * rInner, sn * rInner), MAT_METAL_BRASS, 0.88f, rimCol);
                    AddRawVertex(topCenter + rot * (dir * rOuter), upN, new Vector2(cs * rOuter, sn * rOuter), MAT_METAL_BRASS, 1.00f, rimCol);
                }
                for (int i = 0; i < segs; i++)
                {
                    int i0 = ringStart + i * 2, o0 = i0 + 1, i1 = i0 + 2, o1 = i0 + 3;
                    AddTri(i0, i1, o1);
                    AddTri(i0, o1, o0);
                }

                Vector3 wellBottom = topCenter - rot * new Vector3(0f, wellDepth, 0f);
                AddCylinder(wellBottom, rot, rInner, rInner, wellDepth, segs,
                    MAT_SEAT_LEATHER, wellCol, false, true, 0.10f, 0.38f, 0f, true);
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                if (verts.Count > 60000) mesh.indexFormat = IndexFormat.UInt32;
                mesh.SetVertices(verts);
                mesh.SetNormals(norms);
                mesh.SetUVs(0, uvs);
                mesh.SetUVs(1, uv2s);
                mesh.SetColors(cols);
                mesh.SetTriangles(tris, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        // 柱面微弧银幕坐标：u ∈ [0,1] 对应弧长 [-ScreenWidth/2, +ScreenWidth/2]，中心在 (0, ScreenCenterY, ScreenDistance)
        static Vector3 ScreenArcPoint(float arcX, float y, float radiusOffset = 0f)
        {
            float r = CinemaStage.ScreenCurveRadius + radiusOffset;
            float zCenter = CinemaStage.ScreenDistance - CinemaStage.ScreenCurveRadius;
            float alpha = arcX / CinemaStage.ScreenCurveRadius;
            return new Vector3(r * Mathf.Sin(alpha), y, zCenter + r * Mathf.Cos(alpha));
        }

        static Vector3 ScreenArcNormal(float arcX)
        {
            float alpha = arcX / CinemaStage.ScreenCurveRadius;
            return new Vector3(-Mathf.Sin(alpha), 0f, -Mathf.Cos(alpha));
        }

        static Mesh CreateScreenMesh()
        {
            const int cols = 48;
            float hw = CinemaStage.ScreenWidth * 0.5f;
            float hh = CinemaStage.ScreenHeight * 0.5f;
            float cy = CinemaStage.ScreenCenterY;

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            for (int i = 0; i <= cols; i++)
            {
                float u = (float)i / cols;
                float arcX = Mathf.Lerp(-hw, hw, u);
                Vector3 n = ScreenArcNormal(arcX);
                vertices.Add(ScreenArcPoint(arcX, cy - hh));
                vertices.Add(ScreenArcPoint(arcX, cy + hh));
                normals.Add(n);
                normals.Add(n);
                uvs.Add(new Vector2(u, 0f));
                uvs.Add(new Vector2(u, 1f));
            }
            for (int i = 0; i < cols; i++)
            {
                int b0 = i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
                triangles.Add(b0); triangles.Add(t0); triangles.Add(t1);
                triangles.Add(b0); triangles.Add(t1); triangles.Add(b1);
            }

            var mesh = new Mesh { name = "CinemaScreenMesh" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh CreateBeamMesh()
        {
            // 从后墙高机位放映口 (0, 3.36, -4.60) 射向前上方的 48×16 细分平滑体积光束（全程位于银幕上沿仰角之上，正视不遮挡画面）
            const int segs = 48;
            const int rings = 16;
            Vector3 pStart = new Vector3(0f, 3.36f, -4.60f);
            Vector3 pEnd = new Vector3(0f, 2.88f, 3.55f);
            Vector2 rStart = new Vector2(0.085f, 0.065f);
            Vector2 rEnd = new Vector2(1.55f, 0.46f);

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<int>();

            for (int r = 0; r <= rings; r++)
            {
                float v = (float)r / rings;
                Vector3 center = Vector3.Lerp(pStart, pEnd, v);
                Vector2 rad = Vector2.Lerp(rStart, rEnd, v);
                for (int i = 0; i <= segs; i++)
                {
                    float u = (float)i / segs;
                    float ang = u * Mathf.PI * 2f;
                    float cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                    Vector3 n = new Vector3(cs / rEnd.x, sn / rEnd.y, -0.06f).normalized;
                    vertices.Add(center + new Vector3(cs * rad.x, sn * rad.y, 0f));
                    normals.Add(n);
                    uvs.Add(new Vector2(u, v));
                }
            }

            int stride = segs + 1;
            for (int r = 0; r < rings; r++)
            {
                for (int i = 0; i < segs; i++)
                {
                    int b0 = r * stride + i;
                    int b1 = b0 + 1;
                    int t0 = b0 + stride;
                    int t1 = t0 + 1;
                    triangles.Add(b0); triangles.Add(t0); triangles.Add(t1);
                    triangles.Add(b0); triangles.Add(t1); triangles.Add(b1);
                }
            }

            var mesh = new Mesh { name = "CinemaBeamMesh" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        struct TierSpec
        {
            public float zBack, zFront, yFloor, seatZ;
            public bool hasSeats, isViewerRow;
        }

        static Mesh CreateHallMesh()
        {
            var b = new HallBuilder();

            const float halfW = 6.80f;
            const float zBack = -4.75f;
            const float zStageStart = 4.68f;
            const float zFrontWall = 7.45f;
            const float ceilHigh = 4.72f;
            const float ceilSoffit = 4.28f;
            const float stageY = -1.45f;

            // 经 Linear 色彩空间校准的高质感影院材质色板（保证木纹/软包/真皮暗部细节丰富且巨幕黑框深邃）
            var colWallFabric   = new Color32(0x1F, 0x26, 0x35, 255);
            var colWallSeam     = new Color32(0x0D, 0x10, 0x18, 255);
            var colWalnut       = new Color32(0x52, 0x36, 0x25, 255);
            var colWalnutDark   = new Color32(0x2E, 0x1E, 0x15, 255);
            var colStageWood    = new Color32(0x38, 0x26, 0x1B, 255);
            var colCeilAcoustic = new Color32(0x14, 0x19, 0x24, 255);
            var colBaffle       = new Color32(0x21, 0x29, 0x3A, 255);
            var colCarpet       = new Color32(0x1D, 0x18, 0x25, 255);
            var colAisleCarpet  = new Color32(0x2D, 0x1D, 0x2A, 255);
            var colCurtain      = new Color32(0x6A, 0x17, 0x26, 255);
            var colVelvetSeat   = new Color32(0x66, 0x1C, 0x2B, 255);
            var colLeatherDark  = new Color32(0x28, 0x2B, 0x35, 255);
            var colArmPad       = new Color32(0x33, 0x36, 0x42, 255);
            var colBezelVelvet  = new Color32(0x08, 0x09, 0x0D, 255);
            var colDarkBronze   = new Color32(0x48, 0x39, 0x2C, 255);
            var colChampagne    = new Color32(0xD2, 0xA4, 0x52, 255);
            var colWarmBulb     = new Color32(0xFF, 0xE8, 0xC2, 255);

            // 全场封闭深色底板（彻底杜绝任何亚像素接缝漏底色）
            const float yFloorMin = -2.44f;
            b.AddQuad(
                new Vector3(-halfW, yFloorMin, zBack),
                new Vector3( halfW, yFloorMin, zBack),
                new Vector3( halfW, yFloorMin, zFrontWall),
                new Vector3(-halfW, yFloorMin, zFrontWall),
                Vector3.up, MAT_FABRIC_WALL, colBezelVelvet, 0.2f, 0.2f, 0.2f, 0.2f);

            // ---------------- 1. THX 无遮挡视线阶梯看台（前后排均距观众 >2.32 m，绝不穿插 2.0 m 播控台，且完整露出舞台倒影） ----------------
            TierSpec[] tiers =
            {
                new TierSpec { zBack = -4.75f, zFront = -3.52f, yFloor = -0.50f, seatZ = -4.08f, hasSeats = true, isViewerRow = false },
                new TierSpec { zBack = -3.52f, zFront = -2.32f, yFloor = -0.88f, seatZ = -2.88f, hasSeats = true, isViewerRow = false },
                new TierSpec { zBack = -2.32f, zFront =  1.82f, yFloor = -1.28f, seatZ =  0.04f, hasSeats = true, isViewerRow = true  }, // VIP 黄金观影排 + 前后宽敞通道
                new TierSpec { zBack =  1.82f, zFront =  3.30f, yFloor = -1.92f, seatZ =  2.66f, hasSeats = true, isViewerRow = false },
                new TierSpec { zBack =  3.30f, zFront =  4.68f, yFloor = -2.30f, seatZ =  4.04f, hasSeats = true, isViewerRow = false },
            };

            const float aisleInner = 2.82f, aisleOuter = 3.78f;

            for (int t = 0; t < tiers.Length; t++)
            {
                var tr = tiers[t];
                float y = tr.yFloor;
                float zLen = tr.zFront - tr.zBack;
                float zMid = (tr.zBack + tr.zFront) * 0.5f;

                // 中央座位区地毯踏面（与过道严格共面，零 T 型缝隙）
                b.AddQuad(
                    new Vector3(-aisleInner, y, tr.zBack),
                    new Vector3( aisleInner, y, tr.zBack),
                    new Vector3( aisleInner, y, tr.zFront),
                    new Vector3(-aisleInner, y, tr.zFront),
                    Vector3.up, MAT_CARPET, colCarpet, 0.72f, 0.72f, 0.88f, 0.88f);

                // 左右副座位区地毯踏面 + 共面红棕迎宾走道地毯 + 暗古铜金属收边压条
                foreach (float side in new[] { -1f, 1f })
                {
                    float sx0 = side < 0f ? -halfW : aisleOuter;
                    float sx1 = side < 0f ? -aisleOuter : halfW;
                    b.AddQuad(
                        new Vector3(sx0, y, tr.zBack),
                        new Vector3(sx1, y, tr.zBack),
                        new Vector3(sx1, y, tr.zFront),
                        new Vector3(sx0, y, tr.zFront),
                        Vector3.up, MAT_CARPET, colCarpet, 0.65f, 0.82f, 0.82f, 0.65f);

                    float ax0 = side < 0f ? -aisleOuter : aisleInner;
                    float ax1 = side < 0f ? -aisleInner : aisleOuter;
                    b.AddQuad(
                        new Vector3(ax0, y, tr.zBack),
                        new Vector3(ax1, y, tr.zBack),
                        new Vector3(ax1, y, tr.zFront),
                        new Vector3(ax0, y, tr.zFront),
                        Vector3.up, MAT_CARPET, colAisleCarpet, 0.86f, 0.86f, 0.96f, 0.96f);

                    // 实体金属地毯分界收边条（消除折线锯齿并增加精装质感）
                    b.AddBox(new Vector3(side * aisleInner, y + 0.003f, zMid), new Vector3(0.022f, 0.006f, zLen), MAT_METAL_BRASS, colDarkBronze, 0.85f, 1f, 0f, false);
                    b.AddBox(new Vector3(side * aisleOuter, y + 0.003f, zMid), new Vector3(0.022f, 0.006f, zLen), MAT_METAL_BRASS, colDarkBronze, 0.85f, 1f, 0f, false);
                }

                // 阶梯踢面（Riser）与过道防滑金属压条 + 嵌入式台阶暖光灯带
                if (t + 1 < tiers.Length)
                {
                    float yNext = tiers[t + 1].yFloor;
                    b.AddQuad(
                        new Vector3(-halfW, yNext, tr.zFront),
                        new Vector3(-halfW, y,     tr.zFront),
                        new Vector3( halfW, y,     tr.zFront),
                        new Vector3( halfW, yNext, tr.zFront),
                        Vector3.forward, MAT_CARPET, colWallSeam, 0.42f, 0.78f, 0.78f, 0.42f);

                    foreach (float side in new[] { -1f, 1f })
                    {
                        float axMid = side * (aisleInner + aisleOuter) * 0.5f;
                        float aw = aisleOuter - aisleInner;
                        b.AddBox(new Vector3(axMid, y - 0.012f, tr.zFront + 0.015f), new Vector3(aw, 0.024f, 0.038f), MAT_METAL_BRASS, colDarkBronze, 0.8f, 1f, 0f, false);
                        b.AddBox(new Vector3(axMid, y - 0.028f, tr.zFront + 0.012f), new Vector3(aw - 0.08f, 0.014f, 0.018f), MAT_METAL_BRASS, colWarmBulb, 1f, 1f, 0.88f, true);
                    }
                }
            }

            // VIP 横过道后方（z = -2.32 m）豪华真皮吸音矮墙 + 胡桃木压顶扶手（留出两侧台阶通道）
            const float parapetZ = -2.30f;
            b.AddBox(new Vector3(0f, -0.86f, parapetZ), new Vector3(aisleInner * 2f - 0.04f, 0.84f, 0.11f), MAT_SEAT_LEATHER, colLeatherDark, 0.55f, 0.94f, 0f, false);
            b.AddBox(new Vector3(0f, -0.42f, parapetZ), new Vector3(aisleInner * 2f, 0.048f, 0.15f), MAT_WALNUT_WOOD, colWalnut, 0.80f, 1.0f);
            foreach (float side in new[] { -1f, 1f })
            {
                float sw = halfW - aisleOuter - 0.08f;
                float sx = side * (aisleOuter + sw * 0.5f + 0.02f);
                b.AddBox(new Vector3(sx, -0.86f, parapetZ), new Vector3(sw, 0.84f, 0.11f), MAT_SEAT_LEATHER, colLeatherDark, 0.55f, 0.94f, 0f, false);
                b.AddBox(new Vector3(sx, -0.42f, parapetZ), new Vector3(sw + 0.03f, 0.048f, 0.15f), MAT_WALNUT_WOOD, colWalnut, 0.80f, 1.0f);
            }

            // ---------------- 2. 缎面深胡桃木舞台高台（完整显露银幕立体模糊倒影 + 两侧影院低音阵列箱） ----------------
            float yPit = tiers[tiers.Length - 1].yFloor;
            b.AddQuad(
                new Vector3(-halfW, stageY, zStageStart),
                new Vector3( halfW, stageY, zStageStart),
                new Vector3( halfW, stageY, zFrontWall),
                new Vector3(-halfW, stageY, zFrontWall),
                Vector3.up, MAT_STAGE_FLOOR, colStageWood, 0.92f, 0.92f, 0.78f, 0.78f);
            b.AddQuad(
                new Vector3(-halfW, yPit,   zStageStart),
                new Vector3( halfW, yPit,   zStageStart),
                new Vector3( halfW, stageY, zStageStart),
                new Vector3(-halfW, stageY, zStageStart),
                Vector3.back, MAT_WALNUT_WOOD, colWalnutDark, 0.42f, 0.42f, 0.88f, 0.88f);
            b.AddBox(new Vector3(0f, stageY - 0.018f, zStageStart - 0.02f), new Vector3(halfW * 2f - 0.08f, 0.036f, 0.058f), MAT_METAL_BRASS, colChampagne, 0.88f, 1f);
            b.AddBox(new Vector3(0f, stageY - 0.048f, zStageStart - 0.008f), new Vector3(9.2f, 0.014f, 0.018f), MAT_METAL_BRASS, colWarmBulb, 1f, 1f, 0.72f);

            // 舞台左右翼专业影院哑光黑低音音箱组（位于巨幕外侧 x = ±5.35 m，增强真实放映厅临场感）
            foreach (float side in new[] { -1f, 1f })
            {
                Quaternion spkRot = Quaternion.Euler(0f, -side * 16f, 0f);
                Vector3 spkPos = new Vector3(side * 5.38f, stageY, 5.72f);
                b.AddOrientedBox(spkPos, spkRot, new Vector3(0f, 0.46f, 0f), new Vector3(0.68f, 0.92f, 0.46f), MAT_SEAT_LEATHER, colLeatherDark, 0.50f, 0.92f, 0f, false);
                b.AddOrientedBox(spkPos, spkRot, new Vector3(0f, 0.46f, -0.235f), new Vector3(0.60f, 0.82f, 0.02f), MAT_FABRIC_WALL, colBezelVelvet, 0.65f, 0.85f, 0f, false);
                b.AddOrientedBox(spkPos, spkRot, new Vector3(0f, 0.925f, 0f), new Vector3(0.70f, 0.018f, 0.48f), MAT_METAL_BRASS, colDarkBronze, 0.9f, 1f, 0f, false);
            }

            // ---------------- 3. 封闭建筑外壳与多层跌级吸音吊顶 ----------------
            const float soffitInner = 5.58f;
            b.AddQuad(
                new Vector3(-soffitInner, ceilHigh, zBack),
                new Vector3(-soffitInner, ceilHigh, zFrontWall),
                new Vector3( soffitInner, ceilHigh, zFrontWall),
                new Vector3( soffitInner, ceilHigh, zBack),
                Vector3.down, MAT_FABRIC_WALL, colCeilAcoustic, 0.76f, 0.76f, 0.76f, 0.76f);

            foreach (float side in new[] { -1f, 1f })
            {
                float xIn = side * soffitInner, xOut = side * halfW;
                float xMin = Mathf.Min(xIn, xOut), xMax = Mathf.Max(xIn, xOut);
                b.AddQuad(
                    new Vector3(xMin, ceilSoffit, zBack),
                    new Vector3(xMin, ceilSoffit, zFrontWall),
                    new Vector3(xMax, ceilSoffit, zFrontWall),
                    new Vector3(xMax, ceilSoffit, zBack),
                    Vector3.down, MAT_FABRIC_WALL, colBaffle, 0.80f, 0.80f, 0.66f, 0.66f);

                Vector3 inward = side < 0f ? Vector3.right : Vector3.left;
                b.AddQuad(
                    new Vector3(xIn, ceilSoffit, zBack),
                    new Vector3(xIn, ceilHigh,   zBack),
                    new Vector3(xIn, ceilHigh,   zFrontWall),
                    new Vector3(xIn, ceilSoffit, zFrontWall),
                    inward, MAT_FABRIC_WALL, colBaffle, 0.82f, 0.68f, 0.68f, 0.82f);
                b.AddBox(new Vector3(side * (soffitInner + 0.04f), ceilSoffit + 0.06f, 0.65f),
                    new Vector3(0.04f, 0.035f, 10.2f), MAT_METAL_BRASS, colWarmBulb, 1f, 1f, 0.88f);
            }

            // 吊顶横向吸音格栅梁
            foreach (float bz in new[] { -3.5f, -1.5f, 0.5f, 2.5f, 4.5f })
            {
                b.AddBox(new Vector3(0f, ceilHigh - 0.13f, bz), new Vector3(soffitInner * 2f, 0.26f, 0.22f), MAT_FABRIC_WALL, colBaffle, 0.84f, 0.62f);
            }

            // 前后主背景封闭墙与左右底层封闭基底墙
            b.AddQuad(
                new Vector3(-halfW, stageY - 0.1f, zFrontWall),
                new Vector3( halfW, stageY - 0.1f, zFrontWall),
                new Vector3( halfW, ceilHigh,      zFrontWall),
                new Vector3(-halfW, ceilHigh,      zFrontWall),
                Vector3.back, MAT_FABRIC_WALL, colWallSeam, 0.55f, 0.55f, 0.65f, 0.65f);

            b.AddQuad(
                new Vector3(-halfW, tiers[0].yFloor - 0.1f, zBack),
                new Vector3(-halfW, ceilHigh,               zBack),
                new Vector3( halfW, ceilHigh,               zBack),
                new Vector3( halfW, tiers[0].yFloor - 0.1f, zBack),
                Vector3.forward, MAT_FABRIC_WALL, colWallFabric, 0.62f, 0.78f, 0.78f, 0.62f);

            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 inward = side < 0f ? Vector3.right : Vector3.left;
                float wx = side * halfW;
                b.AddQuad(
                    new Vector3(wx, yFloorMin, zBack),
                    new Vector3(wx, yFloorMin, zFrontWall),
                    new Vector3(wx, ceilHigh,  zFrontWall),
                    new Vector3(wx, ceilHigh,  zBack),
                    inward, MAT_FABRIC_WALL, colWallSeam, 0.45f, 0.45f, 0.55f, 0.55f);
            }

            // ---------------- 4. 侧墙精装细节：5 组黑胡桃木 3D 竖向格栅柱 + 分缝吸音软包 + 圆筒双头洗墙壁灯 ----------------
            float[] slatCentersZ = { -3.50f, -1.35f, 0.80f, 2.95f, 5.00f };
            const float slatPanelHalfZ = 0.42f;
            float[] fabricSpans = { -4.68f, -3.95f, -3.05f, -1.80f, -0.90f, 0.35f, 1.25f, 2.50f, 3.40f, 4.55f };

            foreach (float side in new[] { -1f, 1f })
            {
                float inwardSign = side < 0f ? 1f : -1f;
                float wallBaseX = side * (halfW - 0.03f);

                // 下部精装护墙裙板 + 竖向壁柱分缝 + 胡桃木压顶腰线（y = -2.3..+0.10）
                b.AddBox(new Vector3(wallBaseX + inwardSign * 0.03f, -1.12f, 1.35f), new Vector3(0.06f, 2.40f, 12.2f), MAT_FABRIC_WALL, colBaffle, 0.52f, 0.90f);
                b.AddBox(new Vector3(wallBaseX + inwardSign * 0.06f, 0.10f, 1.35f), new Vector3(0.12f, 0.075f, 12.2f), MAT_WALNUT_WOOD, colWalnut, 0.78f, 0.98f);

                // 上下两层分缝吸音软包块（带立体倒角与暗缝层次）
                for (int f = 0; f + 1 < fabricSpans.Length; f += 2)
                {
                    float z0 = fabricSpans[f] + 0.03f, z1 = fabricSpans[f + 1] - 0.03f;
                    float zc = (z0 + z1) * 0.5f, zw = z1 - z0;
                    if (zw <= 0.1f) continue;
                    b.AddBox(new Vector3(wallBaseX + inwardSign * 0.045f, 1.18f, zc), new Vector3(0.075f, 1.96f, zw), MAT_FABRIC_WALL, colWallFabric, 0.75f, 0.95f);
                    b.AddBox(new Vector3(wallBaseX + inwardSign * 0.045f, 3.22f, zc), new Vector3(0.075f, 1.96f, zw), MAT_FABRIC_WALL, colWallFabric, 0.80f, 0.72f);
                }

                // 5 组 3D 黑胡桃木竖向格栅吸音柱 + 下部同轴胡桃木壁柱 + 圆筒上下洗墙壁灯
                foreach (float sz in slatCentersZ)
                {
                    const float colH = 4.08f, colCy = 2.19f;
                    b.AddBox(new Vector3(wallBaseX + inwardSign * 0.055f, -1.08f, sz), new Vector3(0.09f, 2.30f, slatPanelHalfZ * 2f), MAT_WALNUT_WOOD, colWalnutDark, 0.50f, 0.88f);
                    b.AddBox(new Vector3(wallBaseX + inwardSign * 0.035f, colCy, sz), new Vector3(0.05f, colH, slatPanelHalfZ * 2f), MAT_FABRIC_WALL, colWallSeam, 0.35f, 0.35f);
                    b.AddBox(new Vector3(wallBaseX + inwardSign * 0.08f, colCy, sz - slatPanelHalfZ + 0.035f), new Vector3(0.12f, colH, 0.07f), MAT_WALNUT_WOOD, colWalnut, 0.68f, 0.96f);
                    b.AddBox(new Vector3(wallBaseX + inwardSign * 0.08f, colCy, sz + slatPanelHalfZ - 0.035f), new Vector3(0.12f, colH, 0.07f), MAT_WALNUT_WOOD, colWalnut, 0.68f, 0.96f);

                    const int slats = 9;
                    for (int s = 0; s < slats; s++)
                    {
                        float zSlat = Mathf.Lerp(sz - slatPanelHalfZ + 0.11f, sz + slatPanelHalfZ - 0.11f, (float)s / (slats - 1));
                        b.AddBox(new Vector3(wallBaseX + inwardSign * 0.078f, colCy, zSlat), new Vector3(0.078f, colH - 0.06f, 0.035f), MAT_WALNUT_WOOD, colWalnut, 0.62f, 0.95f);
                    }

                    // 设计师款圆筒双头洗墙壁灯（y = 1.68 m，与 CinemaHall.shader 光源坐标严格一致）
                    Vector3 sconceCenter = new Vector3(side * 6.56f, 1.68f, sz);
                    b.AddBox(new Vector3(wallBaseX + inwardSign * 0.13f, 1.68f, sz), new Vector3(0.10f, 0.12f, 0.09f), MAT_METAL_BRASS, colDarkBronze, 0.72f, 0.92f);
                    const float cylH = 0.42f, cylR = 0.056f;
                    Vector3 cylBase = sconceCenter - new Vector3(0f, cylH * 0.5f, 0f);
                    b.AddCylinder(cylBase, Quaternion.identity, cylR, cylR, cylH, 14, MAT_METAL_BRASS, colDarkBronze, false, false, 0.84f, 0.98f);
                    b.AddCylinder(cylBase + new Vector3(0f, cylH - 0.032f, 0f), Quaternion.identity, cylR + 0.005f, cylR + 0.005f, 0.022f, 14, MAT_METAL_BRASS, colChampagne, false, false, 0.95f, 1f);
                    b.AddCylinder(cylBase + new Vector3(0f, 0.010f, 0f),        Quaternion.identity, cylR + 0.005f, cylR + 0.005f, 0.022f, 14, MAT_METAL_BRASS, colChampagne, false, false, 0.95f, 1f);
                    b.AddCylinder(cylBase + new Vector3(0f, cylH - 0.008f, 0f), Quaternion.identity, cylR * 0.84f, cylR * 0.84f, 0.006f, 12, MAT_METAL_BRASS, colWarmBulb, true, false, 1f, 1f, 0.95f);
                    b.AddCylinder(cylBase + new Vector3(0f, 0.002f, 0f),        Quaternion.identity, cylR * 0.84f, cylR * 0.84f, 0.006f, 12, MAT_METAL_BRASS, colWarmBulb, false, true, 1f, 1f, 0.95f);
                }
            }

            // ---------------- 5. 微弧形黑丝绒斜切巨幕画框 + 香槟金外细框 ----------------
            AddCurvedScreenFrame(b, colBezelVelvet, colChampagne);

            // ---------------- 6. 连续正弦平滑法线丝绒舞台大幕与上横幔 ----------------
            AddSmoothVelvetCurtains(b, stageY, ceilHigh, colCurtain);

            // ---------------- 7. 弧形环绕排布的共享宽扶手豪华影院座椅（等弧距 0.68m + 中空金属杯架） ----------------
            const int centerSeats = 7;
            const float seatPitch = 0.68f;
            float[] sideSeatX = { 4.22f, 4.90f };

            for (int t = 0; t < tiers.Length; t++)
            {
                var tr = tiers[t];
                if (!tr.hasSeats) continue;

                const float arcFocusZ = 10.5f;
                float rowRadius = arcFocusZ - tr.seatZ;

                for (int s = 0; s < centerSeats; s++)
                {
                    float arcOffset = (s - 3) * seatPitch;
                    float rad = arcOffset / rowRadius;
                    float deg = rad * Mathf.Rad2Deg;
                    Vector3 pos = new Vector3(rowRadius * Mathf.Sin(rad), tr.yFloor, arcFocusZ - rowRadius * Mathf.Cos(rad));
                    Quaternion rot = Quaternion.Euler(0f, -deg, 0f);
                    bool viewerCenter = tr.isViewerRow && s == 3;
                    bool leftEnd = s == 0, rightEnd = s == centerSeats - 1;
                    AddLuxurySeat(b, pos, rot, colVelvetSeat, colLeatherDark, colArmPad, colChampagne, colWarmBulb,
                        viewerCenter, tr.seatZ > 1.0f ? 0.90f : 1.0f, leftEnd, true, leftEnd, rightEnd);
                }

                // 左右副区双联共享宽扶手座（微向银幕内偏 10°）
                foreach (float side in new[] { -1f, 1f })
                {
                    Quaternion sideRot = Quaternion.Euler(0f, -side * 10f, 0f);
                    Vector3 sideRight = sideRot * Vector3.right;
                    Vector3 basePos = new Vector3(side * sideSeatX[0], tr.yFloor, tr.seatZ);
                    for (int k = 0; k < 2; k++)
                    {
                        float offset = side > 0f ? (k * seatPitch) : (-k * seatPitch);
                        Vector3 pos = basePos + sideRight * offset;
                        bool drawLeft = side > 0f ? (k == 0) : true;
                        bool drawRight = side > 0f ? true : (k == 0);
                        bool aisleSideLeft = side > 0f && k == 0;
                        bool aisleSideRight = side < 0f && k == 0;
                        AddLuxurySeat(b, pos, sideRot, colVelvetSeat, colLeatherDark, colArmPad, colChampagne, colWarmBulb,
                            false, tr.seatZ > 1.0f ? 0.90f : 1.0f, drawLeft, drawRight, aisleSideLeft, aisleSideRight);
                    }
                }
            }

            // ---------------- 8. 后墙高机位专业放映机房窗口与光学投影镜头 ----------------
            Vector3 boothPos = new Vector3(0f, 3.36f, zBack + 0.06f);
            b.AddBox(boothPos, new Vector3(1.76f, 0.64f, 0.12f), MAT_SEAT_LEATHER, colWallSeam, 0.5f, 0.85f);
            b.AddBox(boothPos + new Vector3(0f, 0f, 0.04f), new Vector3(1.56f, 0.46f, 0.06f), MAT_METAL_BRASS, colDarkBronze, 0.45f, 0.70f);
            b.AddCylinder(boothPos + new Vector3(0f, 0f, 0.05f), Quaternion.Euler(90f, 0f, 0f), 0.105f, 0.092f, 0.10f, 18, MAT_METAL_BRASS, colDarkBronze, false, false);
            b.AddCylinder(boothPos + new Vector3(0f, 0f, 0.14f), Quaternion.Euler(90f, 0f, 0f), 0.078f, 0.078f, 0.01f, 18, MAT_METAL_BRASS, colWarmBulb, true, false, 1f, 1f, 0.98f);

            return b.ToMesh("CinemaHallMesh");
        }

        static void AddCurvedScreenFrame(HallBuilder b, Color bezelCol, Color goldCol)
        {
            const int cols = 48;
            float hw = CinemaStage.ScreenWidth * 0.5f;
            float hh = CinemaStage.ScreenHeight * 0.5f;
            float cy = CinemaStage.ScreenCenterY;
            const float border = 0.12f;
            const float trim = 0.020f;

            // 上下弧形斜切黑丝绒边框 + 香槟金外饰线
            for (int i = 0; i < cols; i++)
            {
                float x0 = Mathf.Lerp(-hw - border, hw + border, (float)i / cols);
                float x1 = Mathf.Lerp(-hw - border, hw + border, (float)(i + 1) / cols);
                Vector3 n = ScreenArcNormal((x0 + x1) * 0.5f);

                // 上边框（内沿贴银幕，外沿前凸 0.05 m 斜切聚光）
                Vector3 ti0 = ScreenArcPoint(x0, cy + hh, 0.005f), ti1 = ScreenArcPoint(x1, cy + hh, 0.005f);
                Vector3 to0 = ScreenArcPoint(x0, cy + hh + border, -0.055f), to1 = ScreenArcPoint(x1, cy + hh + border, -0.055f);
                b.AddQuad(ti0, to0, to1, ti1, n + Vector3.down * 0.25f, MAT_FABRIC_WALL, bezelCol, 0.55f, 0.85f, 0.85f, 0.55f);

                // 下边框
                Vector3 bi0 = ScreenArcPoint(x0, cy - hh, 0.005f), bi1 = ScreenArcPoint(x1, cy - hh, 0.005f);
                Vector3 bo0 = ScreenArcPoint(x0, cy - hh - border, -0.055f), bo1 = ScreenArcPoint(x1, cy - hh - border, -0.055f);
                b.AddQuad(bo0, bi0, bi1, bo1, n + Vector3.up * 0.25f, MAT_FABRIC_WALL, bezelCol, 0.85f, 0.55f, 0.55f, 0.85f);

                // 上下香槟金外细线
                Vector3 gt0 = ScreenArcPoint(x0, cy + hh + border + trim, -0.06f), gt1 = ScreenArcPoint(x1, cy + hh + border + trim, -0.06f);
                b.AddQuad(to0, gt0, gt1, to1, n, MAT_METAL_BRASS, goldCol, 0.95f, 1f, 1f, 0.95f);
                Vector3 gb0 = ScreenArcPoint(x0, cy - hh - border - trim, -0.06f), gb1 = ScreenArcPoint(x1, cy - hh - border - trim, -0.06f);
                b.AddQuad(gb0, bo0, bo1, gb1, n, MAT_METAL_BRASS, goldCol, 1f, 0.95f, 0.95f, 1f);
            }

            // 左右竖向边框与香槟金外细线
            foreach (float side in new[] { -1f, 1f })
            {
                float xInner = side * hw;
                float xOuter = side * (hw + border);
                float xGold  = side * (hw + border + trim);
                Vector3 n = ScreenArcNormal(xOuter);

                Vector3 iBot = ScreenArcPoint(xInner, cy - hh, 0.005f);
                Vector3 iTop = ScreenArcPoint(xInner, cy + hh, 0.005f);
                Vector3 oBot = ScreenArcPoint(xOuter, cy - hh - border, -0.055f);
                Vector3 oTop = ScreenArcPoint(xOuter, cy + hh + border, -0.055f);
                if (side < 0f) b.AddQuad(oBot, oTop, iTop, iBot, n, MAT_FABRIC_WALL, bezelCol, 0.85f, 0.85f, 0.55f, 0.55f);
                else           b.AddQuad(iBot, iTop, oTop, oBot, n, MAT_FABRIC_WALL, bezelCol, 0.55f, 0.55f, 0.85f, 0.85f);

                Vector3 gBot = ScreenArcPoint(xGold, cy - hh - border - trim, -0.06f);
                Vector3 gTop = ScreenArcPoint(xGold, cy + hh + border + trim, -0.06f);
                if (side < 0f) b.AddQuad(gBot, gTop, oTop, oBot, n, MAT_METAL_BRASS, goldCol, 1f, 1f, 0.95f, 0.95f);
                else           b.AddQuad(oBot, oTop, gTop, gBot, n, MAT_METAL_BRASS, goldCol, 0.95f, 0.95f, 1f, 1f);
            }
        }

        static void AddSmoothVelvetCurtains(HallBuilder b, float yBottom, float yTop, Color curtainCol)
        {
            // 左右连续平滑正弦褶皱丝绒大幕（44 段/侧）
            float xEdgeScreen = CinemaStage.ScreenChordWidth * 0.5f + 0.08f;
            const float xWall = 6.76f;
            const int segs = 44;

            foreach (float side in new[] { -1f, 1f })
            {
                float xStart = side < 0f ? -xWall : xEdgeScreen;
                float xEnd   = side < 0f ? -xEdgeScreen : xWall;
                int baseIdx = -1;

                for (int i = 0; i <= segs; i++)
                {
                    float t = (float)i / segs;
                    float x = Mathf.Lerp(xStart, xEnd, t);
                    // 自然双频窗帘波浪与深度渐变（贴墙端略向前收拢呈舞台景框）
                    float archZ = Mathf.Lerp(6.28f, 6.78f, side < 0f ? t : (1f - t));
                    float wave = Mathf.Sin(t * Mathf.PI * 13f) * 0.095f + Mathf.Sin(t * Mathf.PI * 27f + 0.8f) * 0.022f;
                    float dWaveDx = (Mathf.Cos(t * Mathf.PI * 13f) * 13f * Mathf.PI * 0.095f
                                   + Mathf.Cos(t * Mathf.PI * 27f + 0.8f) * 27f * Mathf.PI * 0.022f) / (xEnd - xStart);
                    float dArchDx = (side < 0f ? 0.50f : -0.50f) / (xEnd - xStart);
                    float slope = dWaveDx + dArchDx;

                    Vector3 normal = new Vector3(slope, 0f, -1f).normalized;
                    float foldAo = Mathf.Lerp(0.36f, 1.0f, Mathf.Clamp01((-wave / 0.115f) * 0.5f + 0.5f));

                    int idx = b.AddRawVertex(new Vector3(x, yBottom, archZ + wave), normal, new Vector2(x, yBottom), MAT_VELVET_CURTAIN, foldAo * 0.78f, curtainCol);
                    b.AddRawVertex(new Vector3(x, yTop,    archZ + wave), normal, new Vector2(x, yTop),    MAT_VELVET_CURTAIN, foldAo * 0.92f, curtainCol);
                    if (i == 0) baseIdx = idx;
                }
                for (int i = 0; i < segs; i++)
                {
                    int b0 = baseIdx + i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
                    b.AddTri(b0, t0, t1);
                    b.AddTri(b0, t1, b1);
                }
            }

            // 银幕上方弧形褶皱横幔（Valence）
            float valBottom = CinemaStage.ScreenCenterY + CinemaStage.ScreenHeight * 0.5f + 0.16f;
            const int vSegs = 64;
            int vBase = -1;
            for (int i = 0; i <= vSegs; i++)
            {
                float t = (float)i / vSegs;
                float arcX = Mathf.Lerp(-CinemaStage.ScreenWidth * 0.54f, CinemaStage.ScreenWidth * 0.54f, t);
                float wave = Mathf.Sin(t * Mathf.PI * 25f) * 0.055f;
                Vector3 pBot = ScreenArcPoint(arcX, valBottom, 0.08f + wave);
                Vector3 pTop = ScreenArcPoint(arcX, yTop,      0.08f + wave);
                Vector3 n = (ScreenArcNormal(arcX) + new Vector3(Mathf.Cos(t * Mathf.PI * 25f) * 0.45f, 0f, 0f)).normalized;
                float ao = Mathf.Lerp(0.42f, 0.96f, (-wave / 0.055f) * 0.5f + 0.5f);
                int idx = b.AddRawVertex(pBot, n, new Vector2(arcX, valBottom), MAT_VELVET_CURTAIN, ao, curtainCol);
                b.AddRawVertex(pTop, n, new Vector2(arcX, yTop), MAT_VELVET_CURTAIN, ao * 0.8f, curtainCol);
                if (i == 0) vBase = idx;
            }
            for (int i = 0; i < vSegs; i++)
            {
                int b0 = vBase + i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
                b.AddTri(b0, t0, t1);
                b.AddTri(b0, t1, b1);
            }
        }

        static void AddLuxurySeat(HallBuilder b, Vector3 floorPos, Quaternion rot, Color velvet, Color leather, Color armCol,
            Color brass, Color warmGlow, bool viewerCenterSeat, float scaleY, bool drawLeftArm, bool drawRightArm, bool aisleBadgeLeft, bool aisleBadgeRight)
        {
            float seatY = 0.41f * scaleY;

            // 1. 共享宽扶手落地侧护板 + 软包扶手 + 前端真实中空香槟金杯架（每侧宽扶手仅 1 个中空杯架）
            for (int armIdx = 0; armIdx < 2; armIdx++)
            {
                bool isLeft = armIdx == 0;
                if (isLeft && !drawLeftArm) continue;
                if (!isLeft && !drawRightArm) continue;

                float sx = isLeft ? -0.340f : 0.340f;
                b.AddOrientedBox(floorPos, rot, new Vector3(sx, 0.27f * scaleY, 0.03f), new Vector3(0.085f, 0.54f * scaleY, 0.46f),
                    MAT_SEAT_LEATHER, leather, 0.38f, 0.90f, 0f, false);

                float armTopY = seatY + 0.185f * scaleY;
                b.AddOrientedBox(floorPos, rot, new Vector3(sx, armTopY, 0.05f), new Vector3(0.118f, 0.058f * scaleY, 0.50f),
                    MAT_SEAT_LEATHER, armCol, 0.76f, 1.0f);

                Vector3 cupTop = floorPos + rot * new Vector3(sx, armTopY + (0.029f * scaleY + 0.006f), 0.235f);
                b.AddHollowCupholder(cupTop, rot, 0.046f, 0.035f, 0.008f, 0.055f, 14, brass, new Color32(0x12, 0x13, 0x18, 255));
            }

            // 过道端发光排号铭牌
            if (aisleBadgeLeft)
                b.AddOrientedBox(floorPos, rot, new Vector3(-0.386f, 0.34f * scaleY, 0.10f), new Vector3(0.008f, 0.045f, 0.085f), MAT_METAL_BRASS, warmGlow, 1f, 1f, 0.72f);
            if (aisleBadgeRight)
                b.AddOrientedBox(floorPos, rot, new Vector3( 0.386f, 0.34f * scaleY, 0.10f), new Vector3(0.008f, 0.045f, 0.085f), MAT_METAL_BRASS, warmGlow, 1f, 1f, 0.72f);

            // 2. 人体工学座垫 + 前沿圆弧瀑布收边（Waterfall Front Roll）
            b.AddOrientedBox(floorPos, rot, new Vector3(0f, seatY, 0.06f), new Vector3(0.56f, 0.13f * scaleY, 0.46f),
                MAT_SEAT_PLUSH, velvet, 0.48f, 0.96f, 0f, false);
            Quaternion rollRot = rot * Quaternion.Euler(0f, 0f, 90f);
            b.AddCylinder(floorPos + rot * new Vector3(0.28f, seatY + 0.005f, 0.29f), rollRot, 0.062f * scaleY, 0.062f * scaleY, 0.56f, 10,
                MAT_SEAT_PLUSH, velvet, false, false, 0.65f, 0.96f);

            if (viewerCenterSeat) return; // 观众自身所坐座位保留左右扶手与杯架，不画靠背免得后仰穿模

            // 4. 倾仰 -13° 分段曲面靠背 + 侧翼包覆垫 + 弧形真皮头枕 + 流线型硬质背壳
            Quaternion reclineRot = rot * Quaternion.Euler(-13f, 0f, 0f);
            Vector3 backPivot = floorPos + rot * new Vector3(0f, seatY + 0.04f * scaleY, -0.14f);

            // 丝绒腰靠与肩靠（2 段柔和折角）
            b.AddOrientedBox(backPivot, reclineRot, new Vector3(0f, 0.17f * scaleY, 0.02f), new Vector3(0.46f, 0.32f * scaleY, 0.10f),
                MAT_SEAT_PLUSH, velvet, 0.62f, 0.95f, 0f, false);
            b.AddOrientedBox(backPivot, reclineRot, new Vector3(0f, 0.41f * scaleY, 0.025f), new Vector3(0.46f, 0.20f * scaleY, 0.095f),
                MAT_SEAT_PLUSH, velvet, 0.88f, 0.98f, 0f, false);

            // 左右真皮侧翼护肩垫（Bolsters）
            foreach (float bx in new[] { -0.255f, 0.255f })
            {
                b.AddOrientedBox(backPivot, reclineRot, new Vector3(bx, 0.30f * scaleY, 0.035f), new Vector3(0.055f, 0.54f * scaleY, 0.115f),
                    MAT_SEAT_LEATHER, armCol, 0.68f, 0.98f, 0f, false);
            }

            // 顶部圆润真皮头枕（带横向圆弧顶面，吃银幕漫反射高光！）
            b.AddOrientedBox(backPivot, reclineRot, new Vector3(0f, 0.585f * scaleY, 0.032f), new Vector3(0.50f, 0.14f * scaleY, 0.11f),
                MAT_SEAT_LEATHER, armCol, 0.85f, 1.0f, 0f, false);
            Quaternion headRollRot = reclineRot * Quaternion.Euler(0f, 0f, 90f);
            b.AddCylinder(backPivot + reclineRot * new Vector3(0.25f, 0.655f * scaleY, 0.032f), headRollRot, 0.052f, 0.052f, 0.50f, 10,
                MAT_SEAT_LEATHER, armCol, true, true, 0.92f, 1.0f);

            // 靠背后侧一体成型深色流线背壳
            b.AddOrientedBox(backPivot, reclineRot, new Vector3(0f, 0.34f * scaleY, -0.038f), new Vector3(0.56f, 0.64f * scaleY, 0.038f),
                MAT_SEAT_LEATHER, leather, 0.58f, 0.96f, 0f, false);
        }

        static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Tour")) AssetDatabase.CreateFolder("Assets", "Tour");
            if (!AssetDatabase.IsValidFolder(RootFolder)) AssetDatabase.CreateFolder("Assets/Tour", "Cinema");
        }

        static Mesh SaveOrUpdateMesh(string path, Mesh fresh)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(fresh, path);
                return fresh;
            }
            existing.Clear();
            existing.indexFormat = fresh.indexFormat;
            existing.vertices = fresh.vertices;
            existing.normals = fresh.normals;
            existing.uv = fresh.uv;
            existing.uv2 = fresh.uv2;
            existing.colors = fresh.colors;
            existing.triangles = fresh.triangles;
            existing.RecalculateBounds();
            Object.DestroyImmediate(fresh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        static Material SaveOrUpdateMaterial(string path, string shaderPath, string fallbackShader)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
            if (shader == null) shader = Shader.Find(fallbackShader);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (shader != null && mat.shader != shader)
            {
                mat.shader = shader;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>生成或更新高质感影厅网格、弧幕、放映光束、材质与场景根对象 TourCinemaStage（默认停用）。</summary>
        public static CinemaStage EnsureStage(Scene scene, Transform canvas, StringBuilder log)
        {
            EnsureFolders();
            var hallMesh = SaveOrUpdateMesh(HallMeshPath, CreateHallMesh());
            var screenMesh = SaveOrUpdateMesh(ScreenMeshPath, CreateScreenMesh());
            var beamMesh = SaveOrUpdateMesh(BeamMeshPath, CreateBeamMesh());

            var hallMat = SaveOrUpdateMaterial(HallMatPath, HallShaderPath, "SRTP/CinemaHall");
            hallMat.SetTexture("_ScreenTex", null);
            hallMat.SetFloat("_ScreenActive", 0f);
            hallMat.SetFloat("_ScreenAspect", CinemaStage.ScreenAspect);
            hallMat.SetFloat("_ContentAspect", CinemaStage.ScreenAspect);
            EditorUtility.SetDirty(hallMat);

            var screenMat = SaveOrUpdateMaterial(ScreenMatPath, ScreenShaderPath, "SRTP/CinemaScreen");
            screenMat.SetTexture("_MainTex", null);
            screenMat.SetFloat("_ScreenAspect", CinemaStage.ScreenAspect);
            screenMat.SetFloat("_ContentAspect", CinemaStage.ScreenAspect);
            screenMat.SetFloat("_Active", 0f);
            EditorUtility.SetDirty(screenMat);

            var beamMat = SaveOrUpdateMaterial(BeamMatPath, BeamShaderPath, "SRTP/CinemaBeam");
            beamMat.SetColor("_BeamColor", new Color(0.88f, 0.91f, 1.0f, 0.058f));
            beamMat.SetFloat("_Intensity", 0f);
            EditorUtility.SetDirty(beamMat);

            AssetDatabase.SaveAssets();

            var rootGo = scene.GetRootGameObjects().FirstOrDefault(g => g.name == StageName);
            if (rootGo == null)
            {
                rootGo = new GameObject(StageName);
                Undo.RegisterCreatedObjectUndo(rootGo, UndoName);
                SceneManager.MoveGameObjectToScene(rootGo, scene);
            }
            Undo.RecordObject(rootGo.transform, UndoName);
            rootGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            rootGo.transform.localScale = Vector3.one;

            var hallRenderer = EnsureMeshChild(rootGo.transform, "CinemaHall", hallMesh, hallMat);
            var screenRenderer = EnsureMeshChild(rootGo.transform, "CinemaScreen", screenMesh, screenMat);
            var beamRenderer = EnsureMeshChild(rootGo.transform, "CinemaProjectorBeam", beamMesh, beamMat);

            var stage = rootGo.GetComponent<CinemaStage>();
            if (stage == null) stage = Undo.AddComponent<CinemaStage>(rootGo);
            Undo.RecordObject(stage, UndoName);
            stage.hallRenderer = hallRenderer;
            stage.screenRenderer = screenRenderer;
            stage.beamRenderer = beamRenderer;

            if (canvas != null)
            {
                var hideNames = new[] { "TopStatusBar", "HintText", "VisitToast", "SearchHint" };
                stage.hideWhileOpen = hideNames
                    .Select(n => canvas.Find(n))
                    .Where(t => t != null)
                    .Select(t => t.gameObject)
                    .ToArray();
            }

            if (rootGo.activeSelf)
            {
                Undo.RecordObject(rootGo, UndoName);
                rootGo.SetActive(false);
            }

            if (log != null)
            {
                log.AppendLine("高质感影院舞台 " + StageName + "：影厅 " + (hallMesh.triangles.Length / 3)
                    + " 三角形，R=15m 弧幕 " + CinemaStage.ScreenWidth.ToString("0.00") + "×" + CinemaStage.ScreenHeight.ToString("0.00")
                    + " m @ " + CinemaStage.ScreenDistance.ToString("0.0") + " m，带放映光束与地板实时倒影。");
            }
            return stage;
        }

        static MeshRenderer EnsureMeshChild(Transform parent, string name, Mesh mesh, Material material)
        {
            var child = parent.Find(name);
            if (child == null)
            {
                var go = new GameObject(name);
                Undo.RegisterCreatedObjectUndo(go, UndoName);
                child = go.transform;
                child.SetParent(parent, false);
            }
            Undo.RecordObject(child, UndoName);
            child.localPosition = Vector3.zero;
            child.localRotation = Quaternion.identity;
            child.localScale = Vector3.one;

            var filter = child.GetComponent<MeshFilter>();
            if (filter == null) filter = Undo.AddComponent<MeshFilter>(child.gameObject);
            Undo.RecordObject(filter, UndoName);
            filter.sharedMesh = mesh;

            var renderer = child.GetComponent<MeshRenderer>();
            if (renderer == null) renderer = Undo.AddComponent<MeshRenderer>(child.gameObject);
            Undo.RecordObject(renderer, UndoName);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            return renderer;
        }
    }
}
#endif
