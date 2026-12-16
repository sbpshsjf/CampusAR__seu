using System.Collections.Generic;
using SRTP.Tour.Exhibits;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SRTP.Tour.Editor.Exhibits
{
    public static partial class BuildExhibits
    {
        // ================================================================ 梅庵「松风琴韵」

        // 布局（米）：底座 0.80×0.44；后部梅庵中心 (-0.04, z 0.11)，左侧六朝松 x -0.30，右侧诗牌 x 0.27，前部琴案中心 z -0.12。照图册 mei_3。
        public const float HouseX = -0.04f, HouseZ = 0.11f, QinZ = -0.12f, TableTop = 0.044f;
        public const float QinLength = 0.46f, QinThick = 0.012f, StringLength = 0.413f; // 岳山 x 0.195 到龙龈 x -0.218
        public static readonly Vector3 PoemPose = new Vector3(0.27f, 0.006f, -0.01f);

        /// <summary>古琴俯视轮廓：琴头（+X）宽 0.078，向琴尾（−X）收到 0.058，头部和腰部各有一对小缺口（项、腰）。</summary>
        static Vector2[] QinOutline()
        {
            float[] xs = { 0.23f, 0.205f, 0.2f, 0.185f, 0.175f, 0.15f, -0.08f, -0.09f, -0.11f, -0.12f, -0.23f };
            float[] ws = { 0.072f, 0.078f, 0.068f, 0.068f, 0.078f, 0.076f, 0.064f, 0.056f, 0.056f, 0.062f, 0.058f };
            var pts = new List<Vector2>();
            for (int i = 0; i < xs.Length; i++) pts.Add(new Vector2(xs[i], -ws[i] / 2f));
            for (int i = xs.Length - 1; i >= 0; i--) pts.Add(new Vector2(xs[i], ws[i] / 2f));
            pts.Reverse(); // 逆时针（x 右、z 上）
            return pts.ToArray();
        }

        static GameObject BuildMeian()
        {
            Scene scene;
            var ctx = Begin("Meian", out scene);
            var atlas = Tex("meian_text_atlas.png", false, true);
            var stoneTex = Tex("stone.png", true, false);
            var navy = Mat(ctx, "navy", Hex("#0F1E33"), 0f, 0.35f);
            var gold = Mat(ctx, "gold", Hex("#C9A44A"), 0.8f, 0.55f);
            var trim = Mat(ctx, "trim", Hex("#C9C6BC"), 0f, 0.2f, stoneTex);
            var wall = Mat(ctx, "wall", Hex("#D7A16A"), 0f, 0.12f, stoneTex);
            var glass = Mat(ctx, "glass", Hex("#35494E"), 0.22f, 0.72f);
            var wood = Mat(ctx, "wood", Color.white, 0f, 0.42f, Tex("wood.png", true, false));
            var lacquer = Mat(ctx, "lacquer", Hex("#37241F"), 0.1f, 0.69f);
            var paper = Mat(ctx, "paper", Color.white, 0f, 0.12f, Tex("paper.png", true, false));
            var pine = Mat(ctx, "pine", Hex("#497445"), 0f, 0.22f, stoneTex);
            var glyph = Glowable(Cutout(Mat(ctx, "text", Color.white, 0f, 0.25f, atlas), 0.4f), atlas);
            const float y0 = 0.006f;
            var stoneUv = new Vector2(1f / 0.12f, 1f / 0.12f);
            var woodUv = new Vector2(1f / 0.22f, 1f / 0.22f);

            var baseNode = Node(ctx, "Base", null, Vector3.zero);
            var bb = new Batch();
            Plinth(ctx, bb, new Vector2(0.80f, 0.44f), navy, gold);
            bb.Add(trim, ExhibitMeshKit.Box(new Vector3(0.75f, 0.006f, 0.40f), 0.002f).ScaleUv(new Vector2(1f / 0.18f, 1f / 0.18f)), Vector3.zero);
            // 错缝铺砖，砖缝和边石在俯看及转动时为建筑提供尺度参照。
            var brick = ExhibitMeshKit.Box(new Vector3(0.025f, 0.0023f, 0.0125f), 0f).ScaleUv(stoneUv);
            for (int row = 0; row < 7; row++)
            {
                float z = -0.054f + row * 0.0138f;
                for (int col = 0; col < 19; col++)
                {
                    float x = -0.246f + col * 0.027f + (row % 2) * 0.0135f;
                    bb.Add(wall, brick, new Vector3(x, y0, z));
                }
            }
            bb.Add(trim, ExhibitMeshKit.Box(new Vector3(0.54f, 0.004f, 0.009f), 0.001f).ScaleUv(stoneUv), new Vector3(0.003f, y0, -0.065f));
            bb.Add(trim, ExhibitMeshKit.Lathe(new[] { new Vector2(0.053f, 0f), new Vector2(0.052f, 0.011f),
                new Vector2(0.0465f, 0.012f), new Vector2(0.045f, 0.005f) }, 28).ScaleUv(stoneUv), new Vector3(-0.33f, y0, 0.074f));
            bb.Add(wood, ExhibitMeshKit.Cylinder(0.046f, 0.006f, 28, true).ScaleUv(woodUv), new Vector3(-0.33f, y0, 0.074f));
            bb.Emit(ctx, baseNode.transform);

            // ---- 以图册 mei_3 为参照：平直压顶、右侧突出的一跨、浅灰窗台和深色分格窗。
            var house = Node(ctx, "House", null, Vector3.zero);
            var hb = new Batch();
            const float houseD = 0.143f, wallH = 0.127f, bayWidth = 0.094f, bayDepth = 0.161f;
            var main = new Vector3(HouseX - 0.052f, y0, HouseZ);
            var bay = new Vector3(HouseX + 0.155f, y0, HouseZ - 0.011f);
            MeianWing(hb, main, 0.326f, houseD, wallH, wall, trim, stoneUv);
            MeianWing(hb, bay, bayWidth, bayDepth, wallH + 0.008f, wall, trim, stoneUv);
            float front = main.z - houseD / 2f;
            float bayFront = bay.z - bayDepth / 2f;
            MeianWindow(hb, new Vector3(HouseX - 0.139f, y0 + 0.028f, front), 0.064f, 0.067f, 0f, trim, glass, wood, stoneUv, woodUv);
            MeianWindow(hb, new Vector3(HouseX - 0.043f, y0 + 0.028f, front), 0.084f, 0.067f, 0f, trim, glass, wood, stoneUv, woodUv);
            MeianWindow(hb, new Vector3(HouseX + 0.056f, y0 + 0.028f, front), 0.046f, 0.067f, 0f, trim, glass, wood, stoneUv, woodUv);
            MeianWindow(hb, new Vector3(bay.x, y0 + 0.028f, bayFront), 0.058f, 0.068f, 0f, trim, glass, wood, stoneUv, woodUv);
            MeianWindow(hb, new Vector3(bay.x + bayWidth / 2f, y0 + 0.027f, bay.z + 0.026f), 0.054f, 0.063f, -90f, trim, glass, wood, stoneUv, woodUv);
            MeianWindow(hb, new Vector3(main.x - 0.163f, y0 + 0.028f, main.z + 0.011f), 0.052f, 0.067f, 90f, trim, glass, wood, stoneUv, woodUv);
            foreach (float x in new[] { main.x - 0.154f, bay.x - 0.041f, bay.x + 0.041f })
            {
                float z = x < main.x ? front : bayFront;
                for (int i = 0; i < 7; i++)
                    hb.Add(trim, ExhibitMeshKit.Box(new Vector3(i % 2 == 0 ? 0.014f : 0.009f, 0.014f, 0.004f), 0.0007f).ScaleUv(stoneUv),
                        new Vector3(x, y0 + 0.012f + i * 0.015f, z - 0.0007f));
            }
            for (int i = 0; i < 3; i++)
            {
                float inset = i * 0.007f;
                hb.Add(trim, ExhibitMeshKit.Box(new Vector3(0.100f - inset * 2f, 0.003f, 0.026f - inset), 0.0008f).ScaleUv(stoneUv),
                    new Vector3(bay.x, y0 + i * 0.003f, bayFront - 0.011f + inset * 0.5f));
            }
            hb.Emit(ctx, house.transform);
            var plaque = Part(ctx, "Plaque", house.transform, ExhibitMeshKit.Box(new Vector3(0.093f, 0.037f, 0.006f), 0.0015f), lacquer,
                new Vector3(HouseX - 0.043f, y0 + 0.092f, front - 0.007f));
            plaque.transform.localRotation = Quaternion.Euler(10f, 0f, 0f);
            var face = Part(ctx, "PlaqueFace", plaque.transform, ExhibitMeshKit.Quad(new Vector2(0.089f, 0.032f))
                .RemapUv(new Rect(Cell(0, 3).xMin, Cell(0, 3).yMin, Cell(1, 3).xMax - Cell(0, 3).xMin, Cell(0, 3).height)),
                glyph, new Vector3(0f, 0.019f, -0.0031f));
            face.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // ---- 松树的根、曲干、分枝和针叶簇。可动的树梢与枝条共享 Canopy 支点。
            var pineNode = Node(ctx, "Pine", null, new Vector3(-0.33f, y0 + 0.006f, 0.074f));
            MeianPine(ctx, pineNode.transform, wood, pine, woodUv);

            // ---- 琴案和古琴：琴面、岳山、龙龈、十三徽、七弦（一弦在远侧 +Z，最粗）
            var table = Node(ctx, "Table", null, Vector3.zero);
            var db = new Batch();
            db.Add(wood, ExhibitMeshKit.Box(new Vector3(0.52f, 0.012f, 0.12f), 0.003f).ScaleUv(woodUv), new Vector3(0f, TableTop - 0.012f, QinZ));
            db.Add(lacquer, ExhibitMeshKit.Box(new Vector3(0.510f, 0.003f, 0.111f), 0.001f), new Vector3(0f, TableTop - 0.013f, QinZ));
            db.Add(wood, ExhibitMeshKit.Box(new Vector3(0.475f, 0.013f, 0.017f), 0.002f).ScaleUv(woodUv), new Vector3(0f, TableTop - 0.024f, QinZ + 0.040f));
            db.Add(wood, ExhibitMeshKit.Extrude(new[] { new Vector2(-0.237f, 0.009f), new Vector2(-0.208f, 0.011f),
                new Vector2(-0.180f, 0.021f), new Vector2(0.180f, 0.021f), new Vector2(0.208f, 0.011f), new Vector2(0.237f, 0.009f),
                new Vector2(0.237f, 0.028f), new Vector2(-0.237f, 0.028f) }, 0.012f).ScaleUv(woodUv), new Vector3(0f, y0, QinZ - 0.044f));
            foreach (float sx in new[] { -1f, 1f })
            {
                foreach (float sz in new[] { -1f, 1f })
                    db.Add(wood, ExhibitMeshKit.Box(new Vector3(0.015f, TableTop - 0.012f - y0, 0.017f), 0.002f).ScaleUv(woodUv),
                        new Vector3(sx * 0.23f, y0, QinZ + sz * 0.044f));
                db.Add(wood, ExhibitMeshKit.Box(new Vector3(0.026f, 0.005f, 0.104f), 0.0015f).ScaleUv(woodUv), new Vector3(sx * 0.23f, y0, QinZ));
            }
            db.Emit(ctx, table.transform);

            var qin = Node(ctx, "Qin", null, new Vector3(0f, TableTop, QinZ));
            var qb = new Batch();
            var outline = QinOutline();
            qb.Add(wood, ExhibitMeshKit.ExtrudeUp(outline, 0.004f).ScaleUv(woodUv), Vector3.zero);
            qb.Add(lacquer, ExhibitMeshKit.ExtrudeUp(outline, QinThick - 0.004f), 0.004f * Vector3.up);
            qb.Add(lacquer, MeianSoundboard(outline), Vector3.zero);
            qb.Add(wood, ExhibitMeshKit.Box(new Vector3(0.006f, 0.0053f, 0.070f), 0.0012f).ScaleUv(woodUv), new Vector3(0.195f, QinThick + 0.0004f, 0f));
            qb.Add(wood, ExhibitMeshKit.Box(new Vector3(0.004f, 0.004f, 0.052f), 0.001f).ScaleUv(woodUv), new Vector3(-0.218f, QinThick + 0.0004f, 0f));
            for (int i = 0; i < 7; i++)
                qb.Add(gold, ExhibitMeshKit.Cylinder(0.00125f, 0.0008f, 8, true), new Vector3(0.213f, QinThick + 0.0032f, 0.027f - i * 0.009f));
            float[] hui = { 1f / 8, 1f / 6, 1f / 5, 1f / 4, 1f / 3, 2f / 5, 1f / 2, 3f / 5, 2f / 3, 3f / 4, 4f / 5, 5f / 6, 7f / 8 };
            foreach (float f in hui)
                qb.Add(gold, ExhibitMeshKit.Cylinder(0.00165f, 0.0007f, 10, true), new Vector3(0.195f - f * StringLength, QinThick + 0.0013f, -0.031f));
            qb.Emit(ctx, qin.transform);
            var strings = Node(ctx, "Strings", qin.transform, Vector3.zero);
            for (int i = 0; i < 7; i++)
            {
                float z = 0.027f - i * 0.009f;
                float r = 0.0011f - i * 0.00006f;
                var s = Part(ctx, "String" + i, strings.transform, ExhibitMeshKit.Cylinder(r, StringLength, 6, false), paper,
                    new Vector3(0.195f - StringLength / 2f, QinThick + 0.006f, z));
                s.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
                s.transform.localPosition += new Vector3(StringLength / 2f, 0f, 0f); // 圆柱沿 Y 生成，转到沿 −X；原点放在弦的一端（岳山）
                s.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // ---- 诗牌：木框宣纸，两竖行，右行先读；十个字初始隐藏，弹一下亮一个
            var poem = Node(ctx, "Poem", null, PoemPose);
            var pb = new Batch();
            pb.Add(lacquer, ExhibitMeshKit.Box(new Vector3(0.121f, 0.219f, 0.008f), 0.0015f), new Vector3(0f, 0.033f, 0f));
            pb.Add(paper, ExhibitMeshKit.Quad(new Vector2(0.103f, 0.201f)).ScaleUv(new Vector2(0.5f, 0.9f)), new Vector3(0f, 0.142f, -0.0042f));
            foreach (float side in new[] { -1f, 1f })
            {
                pb.Add(wood, ExhibitMeshKit.Box(new Vector3(0.010f, 0.234f, 0.014f), 0.002f).ScaleUv(woodUv), new Vector3(side * 0.058f, 0.026f, 0.002f));
                pb.Add(wood, ExhibitMeshKit.Box(new Vector3(0.021f, 0.008f, 0.060f), 0.002f).ScaleUv(woodUv), new Vector3(side * 0.049f, 0f, 0.009f));
                pb.Add(wood, ExhibitMeshKit.Box(new Vector3(0.022f, 0.020f, 0.016f), 0.002f).ScaleUv(woodUv), new Vector3(side * 0.049f, 0.008f, 0.005f));
                pb.Add(gold, ExhibitMeshKit.Box(new Vector3(0.0012f, 0.203f, 0.001f), 0f), new Vector3(side * 0.052f, 0.0405f, -0.0041f));
            }
            foreach (float y in new[] { 0.029f, 0.251f })
                pb.Add(wood, ExhibitMeshKit.Box(new Vector3(0.137f, 0.010f, 0.015f), 0.002f).ScaleUv(woodUv), new Vector3(0f, y, 0f));
            pb.Emit(ctx, poem.transform);
            for (int i = 0; i < 10; i++)
            {
                float gx = i < 5 ? 0.026f : -0.026f;
                float gy = 0.222f - (i % 5) * 0.039f;
                var g = Part(ctx, "Glyph" + i, poem.transform, ExhibitMeshKit.Quad(new Vector2(0.036f, 0.036f)).RemapUv(Cell(i % 4, i / 4)), glyph, new Vector3(gx, gy, -0.0048f));
                g.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                g.SetActive(false);
            }

            Node(ctx, "FxAnchor", null, new Vector3(0f, TableTop + 0.03f, QinZ));

            // ---- 玩法（任务 8）
            var ex = ctx.Root.AddComponent<MeianQinExhibit>();
            ex.locationId = "seu_mei_01";
            for (int i = 0; i < 7; i++)
            {
                ex.strings[i] = Find(ctx, "Qin/Strings/String" + i);
                ex.notes[i] = Clip("qin_" + (i + 1));
            }
            for (int i = 0; i < MeianQinExhibit.Glyphs; i++) ex.glyphs[i] = Find(ctx, "Poem/Glyph" + i).gameObject;
            ex.canopy = Find(ctx, "Pine/Canopy");
            ex.needlesFx = Fx(ctx, "NeedlesFx", pineNode.transform, new Vector3(0.03f, 0.16f, 0f), Quaternion.identity, FxMaterial(true), new Color(0.4f, 0.55f, 0.27f),
                0.005f, 0.04f, 2.4f, 30, 0f, 0.06f, ParticleSystemShapeType.Sphere, 0.05f, 0f);
            ex.completeFx = GoldFx(ctx, PoemPose + new Vector3(0f, 0.15f, -0.02f));
            return Finish(ctx, scene);
        }

        static void MeianWing(Batch batch, Vector3 origin, float width, float depth, float height, Material wall, Material trim, Vector2 uv)
        {
            batch.Add(wall, ExhibitMeshKit.Box(new Vector3(width, height, depth), 0.0013f).ScaleUv(uv), origin);
            batch.Add(trim, ExhibitMeshKit.Box(new Vector3(width + 0.006f, 0.013f, depth + 0.006f), 0.0014f).ScaleUv(uv), origin);
            batch.Add(trim, ExhibitMeshKit.Box(new Vector3(width + 0.006f, 0.005f, depth + 0.007f), 0.001f).ScaleUv(uv),
                origin + Vector3.up * 0.101f);

            var profile = new[]
            {
                new Vector2(0.000f, 0.000f), new Vector2(-0.003f, 0.000f), new Vector2(-0.003f, 0.003f),
                new Vector2(-0.008f, 0.005f), new Vector2(-0.011f, 0.009f), new Vector2(-0.013f, 0.009f),
                new Vector2(-0.013f, 0.013f), new Vector2(0.000f, 0.013f),
            };
            var corners = new[]
            {
                new Vector3(0f, height - 0.007f, -depth / 2f), new Vector3(-width / 2f, height - 0.007f, 0f),
                new Vector3(0f, height - 0.007f, depth / 2f), new Vector3(width / 2f, height - 0.007f, 0f),
            };
            for (int side = 0; side < corners.Length; side++)
            {
                var moulding = ExhibitMeshKit.Moulding(profile, (side % 2 == 0 ? width : depth) + 0.022f).ScaleUv(uv);
                batch.Add(trim, moulding, Matrix4x4.TRS(origin + corners[side], Quaternion.Euler(0f, side * 90f, 0f), Vector3.one));
            }
            batch.Add(trim, ExhibitMeshKit.Box(new Vector3(width + 0.002f, 0.005f, depth + 0.002f), 0.0007f).ScaleUv(uv),
                origin + Vector3.up * (height + 0.006f));
            for (int side = 0; side < corners.Length; side++)
            {
                var cap = origin + corners[side] + Vector3.up * 0.018f;
                var rotation = Quaternion.Euler(0f, side * 90f, 0f);
                float span = (side % 2 == 0 ? width : depth) + 0.007f;
                batch.Add(wall, ExhibitMeshKit.Box(new Vector3(span, 0.012f, 0.006f), 0f).ScaleUv(uv),
                    Matrix4x4.TRS(cap, rotation, Vector3.one));
                batch.Add(trim, ExhibitMeshKit.Box(new Vector3(span + 0.003f, 0.0035f, 0.009f), 0.0007f).ScaleUv(uv),
                    Matrix4x4.TRS(cap + Vector3.up * 0.012f, rotation, Vector3.one));
            }
        }

        static void MeianWindow(Batch batch, Vector3 origin, float width, float height, float yaw,
            Material trim, Material glass, Material wood, Vector2 stoneUv, Vector2 woodUv)
        {
            var basis = Matrix4x4.TRS(origin, Quaternion.Euler(0f, yaw, 0f), Vector3.one);
            batch.Add(trim, ExhibitMeshKit.Box(new Vector3(width + 0.009f, 0.006f, 0.014f), 0.001f).ScaleUv(stoneUv),
                basis * Matrix4x4.Translate(new Vector3(0f, -0.005f, -0.003f)));
            batch.Add(wood, ExhibitMeshKit.Box(new Vector3(width, height, 0.004f), 0.0008f).ScaleUv(woodUv),
                basis * Matrix4x4.Translate(new Vector3(0f, 0f, -0.0027f)));
            batch.Add(glass, ExhibitMeshKit.Quad(new Vector2(width - 0.005f, height - 0.006f)),
                basis * Matrix4x4.Translate(new Vector3(0f, height * 0.5f, -0.0048f)));
            float front = -0.0056f;
            float transomY = height - 0.020f;
            batch.Add(wood, ExhibitMeshKit.Box(new Vector3(width, 0.003f, 0.003f), 0f).ScaleUv(woodUv),
                basis * Matrix4x4.Translate(new Vector3(0f, transomY, front)));
            for (int i = -1; i <= 1; i++)
                batch.Add(wood, ExhibitMeshKit.Box(new Vector3(0.0021f, transomY, 0.0027f), 0f).ScaleUv(woodUv),
                    basis * Matrix4x4.Translate(new Vector3(i * width * 0.24f, 0f, front)));
            for (int i = -2; i <= 2; i++)
                batch.Add(wood, ExhibitMeshKit.Box(new Vector3(0.0012f, 0.017f, 0.0018f), 0f).ScaleUv(woodUv),
                    basis * Matrix4x4.Translate(new Vector3(i * width / 6f, transomY + 0.002f, front)));
        }

        static MeshBuilder MeianSoundboard(Vector2[] outline)
        {
            var board = new MeshBuilder();
            var indices = new int[outline.Length / 2, 5];
            int last = outline.Length - 1;
            for (int row = 0; row < indices.GetLength(0); row++)
            {
                Vector2 left = outline[last - row], right = outline[row];
                for (int col = 0; col < 5; col++)
                {
                    float t = col / 4f;
                    var point = Vector2.Lerp(left, right, t);
                    float arch = 4f * t * (1f - t) * 0.0036f;
                    var normal = new Vector3(0f, 1f, (t - 0.5f) * 0.34f).normalized;
                    indices[row, col] = board.AddVertex(new Vector3(point.x, QinThick + arch, point.y), normal, new Vector2(t, row * 0.1f));
                }
            }
            for (int row = 0; row < indices.GetLength(0) - 1; row++)
                for (int col = 0; col < 4; col++)
                {
                    int a = indices[row, col], b = indices[row, col + 1], c = indices[row + 1, col + 1], d = indices[row + 1, col];
                    board.AddTriangleOutward(a, b, c, Vector3.up);
                    board.AddTriangleOutward(a, c, d, Vector3.up);
                }
            return board;
        }

        static void MeianPine(Ctx ctx, Transform root, Material wood, Material pine, Vector2 woodUv)
        {
            var trunk = new Batch();
            var fork = new Vector3(0.004f, 0.106f, 0.005f);
            trunk.Add(wood, MeianBranch(new[] { Vector3.zero, new Vector3(-0.005f, 0.042f, 0.001f),
                new Vector3(0.009f, 0.081f, -0.002f), fork }, 0.016f, 0.008f, 10).ScaleUv(woodUv), Vector3.zero);
            for (int i = 0; i < 6; i++)
            {
                var direction = Quaternion.Euler(0f, i * 61f, 0f) * Vector3.right;
                var rootEnd = direction * (0.030f + i % 3 * 0.003f);
                trunk.Add(wood, MeianBranch(new[] { 0.017f * Vector3.up, rootEnd * 0.52f + Vector3.up * 0.004f, rootEnd },
                    0.006f, 0.001f, 6).ScaleUv(woodUv), Vector3.zero);
            }
            trunk.Emit(ctx, root);

            var canopy = Node(ctx, "Canopy", root, fork);
            var branches = new Batch();
            var crown = new[] { new Vector3(0f, -0.011f, 0f), new Vector3(0.005f, 0.035f, 0.004f),
                new Vector3(0.020f, 0.076f, 0.003f), new Vector3(0.013f, 0.131f, -0.008f) };
            branches.Add(wood, MeianBranch(crown, 0.009f, 0.002f, 9).ScaleUv(woodUv), Vector3.zero);
            var tips = new[]
            {
                new Vector3(-0.044f, 0.027f, 0.013f), new Vector3(0.077f, 0.048f, -0.009f),
                new Vector3(0.033f, 0.068f, 0.059f), new Vector3(-0.028f, 0.087f, -0.042f),
                new Vector3(0.061f, 0.098f, 0.015f), new Vector3(-0.011f, 0.118f, 0.031f),
                new Vector3(0.013f, 0.133f, -0.010f),
            };
            for (int i = 0; i < tips.Length; i++)
            {
                var tip = tips[i];
                var start = crown[Mathf.Min(2, i / 2)];
                var bend = Vector3.Lerp(start, tip, 0.58f) + new Vector3(0f, -0.007f, 0.004f);
                branches.Add(wood, MeianBranch(new[] { start, bend, tip }, 0.0058f - i * 0.0005f, 0.0012f, 7).ScaleUv(woodUv), Vector3.zero);
                var side = new Vector3(tip.z, 0f, -tip.x).normalized;
                for (int j = -1; j <= 1; j++)
                {
                    var pad = Vector3.Lerp(bend, tip, 0.55f + j * 0.14f) + side * j * 0.020f;
                    pad.y += 0.007f + 0.004f * (j + 1);
                    branches.Add(wood, MeianBranch(new[] { bend, pad }, 0.0018f, 0.0005f, 5), Vector3.zero);
                    var padScale = new Vector3(0.026f - i * 0.00145f, 0.013f - i * 0.00055f, 0.019f - i * 0.0009f);
                    branches.Add(pine, MeianNeedlePad(i * 3 + j + 1),
                        Matrix4x4.TRS(pad, Quaternion.Euler(0f, i * 49f + j * 32f, j * -8f), padScale));
                }
            }
            branches.Emit(ctx, canopy.transform);
        }

        static MeshBuilder MeianBranch(Vector3[] points, float fromRadius, float toRadius, int sides)
        {
            var branch = new MeshBuilder();
            var indices = new int[points.Length, sides];
            for (int i = 0; i < points.Length; i++)
            {
                var axis = (points[Mathf.Min(i + 1, points.Length - 1)] - points[Mathf.Max(i - 1, 0)]).normalized;
                var right = Vector3.Cross(axis, Vector3.forward).normalized;
                var up = Vector3.Cross(axis, right);
                float radius = Mathf.Lerp(fromRadius, toRadius, i / (float)(points.Length - 1));
                for (int s = 0; s < sides; s++)
                {
                    float angle = Mathf.PI * 2f * s / sides;
                    var normal = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                    float bark = 1f + 0.065f * Mathf.Sin(s * 2.4f + i * 0.65f);
                    indices[i, s] = branch.AddVertex(points[i] + normal * radius * bark,
                        normal, new Vector2(s * 0.012f, i * 0.031f));
                }
            }
            for (int i = 0; i < points.Length - 1; i++)
                for (int s = 0; s < sides; s++)
                {
                    int next = (s + 1) % sides;
                    branch.AddTriangle(indices[i, s], indices[i, next], indices[i + 1, s]);
                    branch.AddTriangle(indices[i, next], indices[i + 1, next], indices[i + 1, s]);
                }
            return branch;
        }

        static MeshBuilder MeianNeedlePad(int seed)
        {
            var foliage = new MeshBuilder();
            const int sides = 18;
            var outer = new int[sides];
            var upper = new int[sides];
            int crown = foliage.AddVertex(new Vector3(0f, 0.95f, 0f), Vector3.up, new Vector2(0.5f, 0.5f));
            int baseIndex = foliage.AddVertex(new Vector3(0f, -0.47f, 0f), Vector3.down, new Vector2(0.5f, 0.5f));
            for (int i = 0; i < sides; i++)
            {
                float angle = i * 2f * Mathf.PI / sides;
                var radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float variation = Mathf.Sin(i * 4.41f + seed * 1.83f);
                float edge = (i % 2 == 0 ? 1.06f : 0.69f) + variation * 0.17f;
                outer[i] = foliage.AddVertex(radial * edge + new Vector3(0f, variation * 0.24f, 0f),
                    (radial + Vector3.up * 0.12f).normalized, new Vector2(radial.x, radial.z) * 0.5f + Vector2.one * 0.5f);
                upper[i] = foliage.AddVertex(radial * (0.44f + variation * 0.09f) + new Vector3(0f, 0.69f + variation * 0.20f, 0f),
                    (radial * 0.55f + Vector3.up).normalized, new Vector2(radial.x, radial.z) * 0.25f + Vector2.one * 0.5f);
            }
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                foliage.AddTriangle(upper[i], crown, upper[next]);
                foliage.AddTriangle(outer[i], upper[i], upper[next]);
                foliage.AddTriangle(outer[i], upper[next], outer[next]);
                foliage.AddTriangle(outer[i], outer[next], baseIndex);
            }
            return foliage;
        }
    }
}
