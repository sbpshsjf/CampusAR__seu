using SRTP.Tour.Exhibits;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace SRTP.Tour.Editor.Exhibits
{
    public static partial class BuildExhibits
    {
        public const float BoardTop = 0.022f, BuildingBase = 0.0235f;
        public const float OldFloorH = 0.048f, TodayFloorH = 0.04f;
        public const int OldFloors = 2, TodayFloors = 5;
        public static readonly float[] QianPiers = { -0.198f, -0.132f, -0.066f, 0f, 0.066f, 0.132f, 0.198f };

        const float QianTodayFront = -0.069f;
        static readonly Vector2 QianStoneUv = Vector2.one / 0.12f;
        static readonly float[] QianSides = { -1f, 1f };

        static GameObject BuildQian()
        {
            Scene scene;
            var ctx = Begin("Qian", out scene);
            var stone = Tex("stone.png", true, false);
            var navy = Mat(ctx, "navy", Hex("#0F1E33"), 0f, 0.35f);
            var gold = Mat(ctx, "gold", Hex("#C9A44A"), 0.8f, 0.55f);
            var trim = Mat(ctx, "trim", Hex("#D7D1C4"), 0f, 0.2f, stone);
            var wood = Mat(ctx, "wood", Color.white, 0f, 0.42f, Tex("wood.png", true, false));
            var linesTex = Tex("qian_blueprint_lines.png", false, true);
            var blueprint = Mat(ctx, "blueprint", Color.white, 0f, 0.15f, Tex("qian_blueprint.png", false, false));
            var lines = Glowable(Cutout(Mat(ctx, "lines", Color.white, 0f, 0.1f, linesTex), 0.3f), linesTex);
            var plaster = Mat(ctx, "plaster", Hex("#F2E7CF"), 0f, 0.18f, stone);
            var concrete = Mat(ctx, "concrete", Hex("#A49F93"), 0f, 0.16f, stone);
            var glass = Mat(ctx, "glass", Hex("#334651"), 0.18f, 0.62f);
            var accent = Mat(ctx, "accent", Color.white, 0f, 0.3f, Tex("qian_palette.png", false, false));

            var lineMesh = BuildQianBoard(ctx, navy, gold, trim, wood, blueprint, lines, glass, accent);
            var old = BuildQianOld(ctx, plaster, trim, glass, concrete);
            var today = BuildQianToday(ctx, concrete, trim, glass, accent);
            Node(ctx, "FxAnchor", null, new Vector3(0f, BoardTop, 0f));

            var ex = ctx.Root.AddComponent<QianBlueprintExhibit>();
            ex.locationId = "seu_qian_01";
            ex.oldRoot = old;
            ex.todayRoot = today;
            ex.oldParts = new[] { Find(ctx, "Old1929/Floor0"), Find(ctx, "Old1929/Floor1"), Find(ctx, "Old1929/Roof") };
            ex.todayParts = new[] { Find(ctx, "Today/Floor0"), Find(ctx, "Today/Floor1"), Find(ctx, "Today/Floor2"), Find(ctx, "Today/Floor3"), Find(ctx, "Today/Floor4"), Find(ctx, "Today/Roof") };
            ex.lines = lineMesh;
            ex.tickClip = Clip("build_tick");
            ex.completeFx = GoldFx(ctx, new Vector3(0f, 0.3f, 0f));
            return Finish(ctx, scene);
        }

        static MeshRenderer BuildQianBoard(Ctx ctx, Material navy, Material gold, Material trim, Material wood,
            Material blueprint, Material lines, Material glass, Material accent)
        {
            var plinth = new Batch();
            Plinth(ctx, plinth, new Vector2(0.80f, 0.44f), navy, gold);
            QianBox(plinth, trim, 0.75f, 0.006f, 0.40f, 0f, 0f, 0f, 0.002f);
            plinth.Emit(ctx, Node(ctx, "Base", null, Vector3.zero).transform);

            const float tableBase = 0.006f;
            var table = Part(ctx, "Table", null,
                ExhibitMeshKit.Box(new Vector3(0.70f, BoardTop - tableBase, 0.38f), 0.0035f).ScaleUv(Vector2.one / 0.26f),
                wood, new Vector3(0f, tableBase, 0f));
            var fixtures = new Batch();
            foreach (float x in QianSides)
                foreach (float z in QianSides)
                {
                    fixtures.Add(gold, ExhibitMeshKit.Cylinder(0.0034f, 0.00075f, 12, true), new Vector3(x * 0.329f, BoardTop - tableBase, z * 0.172f));
                    QianBox(fixtures, glass, 0.005f, 0.00025f, 0.00055f, x * 0.329f, BoardTop - tableBase + 0.00075f, z * 0.172f);
                }
            QianBox(fixtures, trim, 0.6405f, 0.00065f, 0.3205f, 0f, BoardTop - tableBase - 0.00035f, 0f, 0.00022f);
            fixtures.Emit(ctx, table.transform);

            var plan = Part(ctx, "Blueprint", null, ExhibitMeshKit.Quad(new Vector2(0.64f, 0.32f)), blueprint, new Vector3(0f, BoardTop + 0.0004f, 0f));
            plan.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var lineMesh = Part(ctx, "Lines", plan.transform, ExhibitMeshKit.Quad(new Vector2(0.64f, 0.32f)), lines, new Vector3(0f, 0f, -0.0006f))
                .GetComponent<MeshRenderer>();
            lineMesh.shadowCastingMode = ShadowCastingMode.Off;

            var tools = new Batch();
            const float onPaper = BoardTop + 0.0012f;
            foreach (float x in new[] { -0.156f, 0.030f })
            {
                QianBox(tools, glass, 0.029f, 0.0038f, 0.015f, x, onPaper, 0.155f, 0.0011f);
                QianBox(tools, gold, 0.026f, 0.0013f, 0.0078f, x, onPaper + 0.0038f, 0.155f, 0.0005f);
                QianBox(tools, gold, 0.021f, 0.0015f, 0.0026f, x, onPaper + 0.0008f, 0.147f, 0.0005f);
            }

            // 镂空三角板：三段共面拼合，纸上的网格仍能透过中空区域看见。
            var outer = new[] { Vector2.zero, new Vector2(0.084f, 0f), new Vector2(0f, 0.062f) };
            var inner = new[] { new Vector2(0.010f, 0.009f), new Vector2(0.053f, 0.009f), new Vector2(0.010f, 0.041f) };
            var square = Matrix4x4.TRS(new Vector3(-0.285f, onPaper, -0.156f), Quaternion.Euler(0f, -5f, 0f), Vector3.one);
            for (int i = 0; i < outer.Length; i++)
            {
                int next = (i + 1) % outer.Length;
                var panel = ExhibitMeshKit.ExtrudeUp(new[] { outer[i], outer[next], inner[next], inner[i] }, 0.0026f);
                tools.Add(accent, QianSwatch(panel, 7), square);
            }
            for (int i = 0; i <= 12; i++)
            {
                float length = i % 4 == 0 ? 0.0035f : 0.0018f;
                var tick = ExhibitMeshKit.Box(new Vector3(0.00055f, 0.0002f, length), 0f);
                tools.Add(glass, tick, square * Matrix4x4.Translate(new Vector3(0.006f + i * 0.005f, 0.00262f, 0.0017f + length / 2f)));
            }

            var ruler = Matrix4x4.TRS(new Vector3(0.167f, onPaper, -0.142f), Quaternion.Euler(0f, 6f, 0f), Vector3.one);
            tools.Add(accent, QianSwatch(ExhibitMeshKit.Box(new Vector3(0.20f, 0.003f, 0.021f), 0.001f), 6), ruler);
            tools.Add(gold, ExhibitMeshKit.Box(new Vector3(0.196f, 0.001f, 0.0018f), 0.00025f), ruler * Matrix4x4.Translate(new Vector3(0f, 0.003f, -0.008f)));
            for (int i = 0; i <= 30; i++)
            {
                float length = i % 5 == 0 ? 0.0078f : 0.0036f;
                var tick = ExhibitMeshKit.Box(new Vector3(0.00068f, 0.00025f, length), 0f);
                tools.Add(glass, tick, ruler * Matrix4x4.Translate(new Vector3(-0.09f + i * 0.006f, 0.003f, 0.009f - length / 2f)));
            }

            var pencil = Matrix4x4.TRS(new Vector3(-0.084f, onPaper + 0.003f, -0.127f), Quaternion.Euler(0f, -10f, -90f), Vector3.one);
            tools.Add(accent, QianSwatch(ExhibitMeshKit.Cylinder(0.003f, 0.090f, 6, true), 2), pencil);
            tools.Add(accent, QianSwatch(ExhibitMeshKit.Lathe(new[] { new Vector2(0.00302f, 0f), new Vector2(0.0008f, 0.010f) }, 6), 4), pencil * Matrix4x4.Translate(new Vector3(0f, 0.09f, 0f)));
            tools.Add(glass, ExhibitMeshKit.Lathe(new[] { new Vector2(0.00083f, 0f), new Vector2(0f, 0.0028f) }, 6), pencil * Matrix4x4.Translate(new Vector3(0f, 0.1f, 0f)));
            tools.Add(gold, ExhibitMeshKit.Cylinder(0.00315f, 0.006f, 10, true), pencil * Matrix4x4.Translate(new Vector3(0f, -0.006f, 0f)));
            tools.Add(accent, QianSwatch(ExhibitMeshKit.Cylinder(0.0028f, 0.0038f, 10, true), 5), pencil * Matrix4x4.Translate(new Vector3(0f, -0.0098f, 0f)));

            // 分规的铰链、支臂和针尖沿图纸展开，留出建筑模型和蓝图标题的位置。
            var hinge = new Vector3(-0.269f, onPaper + 0.0015f, 0.137f);
            tools.Add(glass, ExhibitMeshKit.Cylinder(0.007f, 0.0032f, 14, true), hinge);
            tools.Add(gold, ExhibitMeshKit.Cylinder(0.0035f, 0.002f, 12, true), hinge + Vector3.up * 0.0032f);
            foreach (var tip in new[] { new Vector3(-0.304f, hinge.y, 0.081f), new Vector3(-0.246f, hinge.y, 0.080f) })
            {
                var armEnd = Vector3.Lerp(hinge, tip, 0.77f);
                QianToolArm(tools, gold, hinge, armEnd, 0.0062f, 0.0027f);
                QianToolArm(tools, glass, armEnd, tip, 0.0024f, 0.0014f);
            }
            tools.Emit(ctx, Node(ctx, "Tools", null, Vector3.zero).transform);
            return lineMesh;
        }

        static void QianToolArm(Batch tools, Material material, Vector3 from, Vector3 to, float width, float height)
        {
            var direction = to - from;
            var center = (from + to) * 0.5f;
            var arm = ExhibitMeshKit.Box(new Vector3(width, height, direction.magnitude), height * 0.3f);
            tools.Add(material, arm, Matrix4x4.TRS(center, Quaternion.LookRotation(direction, Vector3.up), Vector3.one));
        }

        static GameObject BuildQianOld(Ctx ctx, Material plaster, Material trim, Material glass, Material roofStone)
        {
            var building = Node(ctx, "Old1929", null, Vector3.zero);
            for (int floor = 0; floor < OldFloors; floor++)
            {
                var level = Node(ctx, "Floor" + floor, building.transform, new Vector3(0f, BuildingBase + floor * OldFloorH, 0f));
                var mesh = new Batch();
                QianBox(mesh, plaster, 0.557f, 0.0044f, 0.107f, 0f, 0f, 0.001f, 0.0008f);
                QianBox(mesh, trim, 0.559f, 0.0028f, 0.111f, 0f, OldFloorH - 0.0028f, 0.001f, 0.0006f);

                // 旧楼照片的中央高台与两端实墙，把两段开放外廊分开。
                QianBox(mesh, plaster, 0.092f, OldFloorH - 0.003f, 0.116f, 0f, 0.001f, 0f, 0.0013f);
                foreach (float side in QianSides)
                {
                    float end = side * 0.240f;
                    QianBox(mesh, plaster, 0.077f, OldFloorH - 0.003f, 0.113f, end, 0.001f, 0f, 0.0012f);
                    QianBox(mesh, trim, 0.009f, OldFloorH - 0.007f, 0.003f, end + side * 0.029f, 0.0045f, -0.057f);
                    for (int slit = -1; slit <= 1; slit++)
                    {
                        QianSash(mesh, trim, glass, QianFace(end + slit * 0.0105f, 0.019f, -0.0567f), 0.0042f, 0.0165f, 1, false);
                        QianSash(mesh, trim, glass, QianFace(side * 0.279f, 0.012f, slit * 0.031f, -90f * side), 0.013f, 0.0264f, 2, true);
                    }
                    QianSash(mesh, trim, glass, QianFace(end, 0.012f, 0.0568f, 180f), 0.018f, 0.0264f, 2, true);
                    QianBox(mesh, trim, 0.008f, OldFloorH - 0.007f, 0.003f, side * 0.037f, 0.0045f, -0.058f);
                    BuildQianOldGallery(mesh, plaster, trim, glass, side * 0.123f, floor > 0);
                }

                if (floor == 0)
                {
                    QianSash(mesh, trim, glass, QianFace(0f, 0.007f, -0.060f), 0.028f, 0.030f, 2, true);
                    QianBox(mesh, plaster, 0.048f, 0.0048f, 0.007f, 0f, 0.037f, -0.061f, 0.0005f);
                    for (int step = 0; step < 3; step++)
                        QianBox(mesh, trim, 0.066f - step * 0.005f, 0.00235f, 0.024f - step * 0.005f, 0f, step * 0.00235f, -0.065f + step * 0.0022f, 0.00035f);
                }
                else
                {
                    for (int slit = -1; slit <= 1; slit++)
                        QianSash(mesh, trim, glass, QianFace(slit * 0.010f, 0.0115f, -0.0586f), 0.0049f, 0.034f, 1, false);
                }
                QianSash(mesh, trim, glass, QianFace(0f, 0.010f, 0.0584f, 180f), 0.033f, 0.0265f, 3, true);
                mesh.Emit(ctx, level.transform);
                AddShadowProxy(ctx, level.transform, QianOldFloorShadow(floor == 0), plaster);
            }

            var roof = Node(ctx, "Roof", building.transform, new Vector3(0f, BuildingBase + OldFloors * OldFloorH, 0f));
            var cap = new Batch();
            QianBox(cap, trim, 0.565f, 0.004f, 0.116f, 0f, 0f, 0f, 0.0009f);
            QianBox(cap, roofStone, 0.552f, 0.0023f, 0.104f, 0f, 0.004f, 0f, 0.0004f);
            foreach (float side in QianSides)
            {
                float end = side * 0.240f;
                QianBox(cap, plaster, 0.080f, 0.016f, 0.115f, end, 0.004f, 0f, 0.001f);
                QianBox(cap, trim, 0.086f, 0.0028f, 0.121f, end, 0.020f, 0f, 0.00065f);
                foreach (float z in QianSides)
                    QianBox(cap, plaster, 0.158f, 0.0056f, 0.0033f, side * 0.124f, 0.004f, z * 0.053f);
                for (int seam = 0; seam < 5; seam++)
                    QianBox(cap, trim, 0.001f, 0.00045f, 0.099f, side * (0.060f + 0.031f * seam), 0.0063f, 0f);
            }
            QianBox(cap, plaster, 0.094f, 0.044f, 0.118f, 0f, 0.004f, 0f, 0.001f);
            QianBox(cap, trim, 0.099f, 0.0032f, 0.123f, 0f, 0.045f, 0f, 0.00065f);
            cap.Add(plaster, ExhibitMeshKit.Extrude(new[]
            {
                new Vector2(-0.043f, 0f), new Vector2(0.043f, 0f), new Vector2(0.032f, 0.009f), new Vector2(-0.032f, 0.009f),
            }, 0.106f).ScaleUv(QianStoneUv), new Vector3(0f, 0.0482f, 0f));
            QianBox(cap, trim, 0.064f, 0.0022f, 0.110f, 0f, 0.0572f, 0f, 0.0005f);
            for (int slit = -1; slit <= 1; slit++)
                QianSash(cap, trim, glass, QianFace(slit * 0.010f, 0.004f, -0.0592f), 0.0049f, 0.025f, 1, false);
            cap.Emit(ctx, roof.transform);
            var roofShadow = new MeshBuilder();
            QianShadowBox(roofShadow, 0.565f, 0.008f, 0.116f, 0f, 0f, 0f);
            foreach (float side in QianSides)
                QianShadowBox(roofShadow, 0.086f, 0.016f, 0.121f, side * 0.24f, 0.007f, 0f);
            QianShadowBox(roofShadow, 0.094f, 0.045f, 0.118f, 0f, 0.004f, 0f);
            QianShadowBox(roofShadow, 0.075f, 0.010f, 0.110f, 0f, 0.049f, 0f);
            AddShadowProxy(ctx, roof.transform, roofShadow, plaster);
            building.SetActive(false);
            return building;
        }

        static MeshBuilder QianOldFloorShadow(bool ground)
        {
            var proxy = new MeshBuilder();
            QianShadowBox(proxy, 0.557f, 0.0044f, 0.107f, 0f, 0f, 0.001f);
            QianShadowBox(proxy, 0.559f, 0.0028f, 0.111f, 0f, OldFloorH - 0.0028f, 0.001f);
            QianShadowBox(proxy, 0.092f, OldFloorH - 0.003f, 0.116f, 0f, 0.001f, 0f);
            foreach (float side in QianSides)
            {
                float wing = side * 0.123f;
                QianShadowBox(proxy, 0.077f, OldFloorH - 0.003f, 0.113f, side * 0.240f, 0.001f, 0f);
                QianShadowBox(proxy, 0.161f, 0.037f, 0.063f, wing, 0.0044f, 0.0235f);
                for (int column = -1; column <= 1; column++)
                    QianShadowBox(proxy, 0.008f, 0.039f, 0.010f, wing + column * 0.045f, 0.0044f, -0.052f);
                if (!ground)
                    QianShadowBox(proxy, 0.156f, 0.011f, 0.006f, wing, 0.0044f, -0.052f);
            }
            if (ground)
                QianShadowBox(proxy, 0.062f, 0.0055f, 0.022f, 0f, 0f, -0.065f);
            return proxy;
        }

        static void BuildQianOldGallery(Batch mesh, Material plaster, Material trim, Material glass, float wing, bool upper)
        {
            const float corridorZ = -0.052f;
            QianBox(mesh, plaster, 0.161f, 0.037f, 0.063f, wing, 0.0044f, 0.0235f, 0.00075f);
            QianBox(mesh, trim, 0.161f, 0.003f, 0.008f, wing, 0.039f, corridorZ, 0.0006f);
            for (int column = -1; column <= 1; column++)
            {
                float x = wing + column * 0.045f;
                QianBox(mesh, trim, 0.0112f, 0.0038f, 0.013f, x, 0.0044f, corridorZ, 0.0007f);
                QianBox(mesh, plaster, 0.007f, 0.0305f, 0.009f, x, 0.0082f, corridorZ, 0.00065f);
                QianBox(mesh, trim, 0.010f, 0.0034f, 0.011f, x, 0.0387f, corridorZ, 0.0004f);
            }
            for (int room = 0; room < 4; room++)
            {
                float x = wing - 0.0615f + room * 0.041f;
                QianSash(mesh, trim, glass, QianFace(x, 0.009f, -0.0083f), 0.028f, 0.029f, 3, true);
                QianSash(mesh, trim, glass, QianFace(x, 0.010f, 0.0553f, 180f), 0.024f, 0.026f, 2, true);
            }
            if (!upper) return;
            QianBox(mesh, plaster, 0.156f, 0.009f, 0.0053f, wing, 0.0044f, corridorZ, 0.00045f);
            QianBox(mesh, trim, 0.158f, 0.0023f, 0.0082f, wing, 0.0134f, corridorZ, 0.0004f);
            for (int seam = -3; seam <= 3; seam++)
                QianBox(mesh, trim, 0.0014f, 0.008f, 0.001f, wing + seam * 0.018f, 0.005f, corridorZ - 0.0028f);
        }

        static GameObject BuildQianToday(Ctx ctx, Material concrete, Material trim, Material glass, Material accent)
        {
            var building = Node(ctx, "Today", null, Vector3.zero);
            for (int floor = 0; floor < TodayFloors; floor++)
            {
                var level = Node(ctx, "Floor" + floor, building.transform, new Vector3(0f, BuildingBase + floor * TodayFloorH, 0f));
                var mesh = new Batch();
                float galleryWall = floor == 0 ? -0.0292f : -0.0342f;
                const float rearWall = 0.052f;
                QianBox(mesh, concrete, 0.558f, 0.0046f, 0.137f, 0f, 0f, 0.001f, 0.00065f);
                QianBox(mesh, concrete, 0.413f, TodayFloorH - 0.0046f, rearWall - galleryWall, 0f, 0.0046f, (rearWall + galleryWall) / 2f, 0.0006f);
                QianBox(mesh, concrete, 0.409f, 0.0044f, 0.011f, 0f, TodayFloorH - 0.0044f, QianTodayFront + 0.005f);
                foreach (float x in QianPiers)
                {
                    if (floor == 0 && x == 0f) continue;
                    QianBox(mesh, trim, 0.0125f, TodayFloorH, 0.025f, x, 0f, QianTodayFront + 0.0075f, 0.00063f);
                    QianBox(mesh, concrete, 0.0021f, TodayFloorH, 0.010f, x + 0.0072f, 0f, QianTodayFront + 0.0095f);
                }

                for (int bay = 0; bay < QianPiers.Length - 1; bay++)
                {
                    float center = (QianPiers[bay] + QianPiers[bay + 1]) * 0.5f;
                    float lower = floor == 0 ? 0.006f : 0.0174f;
                    float windowH = floor == 0 ? 0.0255f : 0.017f;
                    var front = QianFace(center, lower, floor > 0 ? QianTodayFront + 0.034f : QianTodayFront + 0.039f);
                    QianSash(mesh, trim, glass, front, 0.052f, windowH, 3, false);
                    QianSash(mesh, trim, glass, QianFace(center, 0.012f, 0.0528f, 180f), 0.050f, 0.0215f, 3, false);
                    if (floor == 0) continue;

                    QianBox(mesh, concrete, 0.054f, 0.0105f, 0.011f, center, 0.0053f, QianTodayFront + 0.005f, 0.0007f);
                    QianBox(mesh, trim, 0.054f, 0.0018f, 0.0118f, center, 0.0158f, QianTodayFront + 0.005f, 0.00035f);
                    QianBox(mesh, trim, 0.0013f, 0.0102f, 0.001f, center, 0.0054f, QianTodayFront - 0.0006f);
                    if ((floor + bay * 2) % 4 == 0)
                    {
                        // 图册中的门帘只点染部分窗格，避免把整条退后的走廊画成色带。
                        int color = (floor + bay) % 3;
                        float curtainX = center + (bay % 2 == 0 ? 0.018f : -0.017f);
                        mesh.Add(accent, QianSwatch(ExhibitMeshKit.Quad(new Vector2(0.009f, 0.0112f)), color == 0 ? 0 : color == 1 ? 3 : 7),
                            new Vector3(curtainX, lower + 0.008f, QianTodayFront + 0.0331f));
                    }
                }

                foreach (float side in QianSides)
                {
                    float end = side * 0.240f;
                    QianBox(mesh, concrete, 0.077f, TodayFloorH - 0.0015f, 0.126f, end, 0.0007f, 0.006f, 0.0012f);
                    QianBox(mesh, concrete, 0.010f, TodayFloorH, 0.011f, side * 0.274f, 0f, QianTodayFront + 0.0055f, 0.00055f);
                    QianBox(mesh, trim, 0.0053f, TodayFloorH, 0.007f, side * 0.213f, 0f, QianTodayFront + 0.0038f);
                    if (floor == 0)
                    {
                        QianSash(mesh, trim, glass, QianFace(end, 0.006f, -0.058f), 0.034f, 0.028f, 3, true);
                    }
                    else
                    {
                        // 两端楼梯间的漏空框格渐深，与正面栏板及柱墩形成对比。
                        QianWindowScreen(mesh, concrete, trim, glass, end);
                    }
                    for (int window = -1; window <= 1; window++)
                        QianSash(mesh, trim, glass, QianFace(side * 0.279f, 0.011f, window * 0.037f, -90f * side), 0.025f, 0.0185f, 2, false);
                    QianSash(mesh, trim, glass, QianFace(end, 0.010f, 0.0694f, 180f), 0.041f, 0.022f, 3, true);
                }

                if (floor == 0) BuildQianTodayEntrance(mesh, concrete, trim, glass);
                mesh.Emit(ctx, level.transform);
                AddShadowProxy(ctx, level.transform, QianTodayFloorShadow(floor == 0, galleryWall, rearWall), concrete);
            }

            var roof = Node(ctx, "Roof", building.transform, new Vector3(0f, BuildingBase + TodayFloors * TodayFloorH, 0f));
            var cap = new Batch();
            QianBox(cap, trim, 0.566f, 0.007f, 0.145f, 0f, 0f, 0f, 0.0011f);
            QianBox(cap, concrete, 0.548f, 0.0016f, 0.129f, 0f, 0.007f, 0f, 0.00035f);
            foreach (float side in QianSides)
            {
                QianBox(cap, concrete, 0.557f, 0.006f, 0.0044f, 0f, 0.007f, side * 0.069f);
                QianBox(cap, trim, 0.558f, 0.0013f, 0.0062f, 0f, 0.013f, side * 0.069f, 0.00035f);
                QianBox(cap, concrete, 0.0044f, 0.006f, 0.134f, side * 0.277f, 0.007f, 0f);
                QianBox(cap, trim, 0.0062f, 0.0013f, 0.134f, side * 0.277f, 0.013f, 0f, 0.00035f);
                QianBox(cap, concrete, 0.069f, 0.013f, 0.071f, side * 0.233f, 0.0086f, 0.021f, 0.0008f);
                QianBox(cap, trim, 0.074f, 0.0024f, 0.074f, side * 0.233f, 0.0216f, 0.021f, 0.0006f);
                QianSash(cap, trim, glass, QianFace(side * 0.233f, 0.011f, -0.0151f), 0.042f, 0.0072f, 3, false);
            }
            QianBox(cap, concrete, 0.088f, 0.016f, 0.057f, -0.104f, 0.0086f, 0.021f, 0.0009f);
            QianBox(cap, trim, 0.094f, 0.0025f, 0.063f, -0.104f, 0.0246f, 0.021f, 0.00055f);
            QianSash(cap, trim, glass, QianFace(-0.104f, 0.014f, -0.008f), 0.061f, 0.0078f, 4, false);
            foreach (float x in new[] { 0.012f, 0.065f, 0.119f })
            {
                QianBox(cap, trim, 0.024f, 0.0082f, 0.018f, x, 0.0086f, -0.031f, 0.0009f);
                for (int vent = -2; vent <= 2; vent++)
                    QianBox(cap, glass, 0.0015f, 0.00055f, 0.0108f, x + vent * 0.0032f, 0.0168f, -0.031f);
            }
            cap.Emit(ctx, roof.transform);
            var roofShadow = new MeshBuilder();
            QianShadowBox(roofShadow, 0.566f, 0.0086f, 0.145f, 0f, 0f, 0f);
            foreach (float side in QianSides)
            {
                QianShadowBox(roofShadow, 0.558f, 0.0057f, 0.005f, 0f, 0.0086f, side * 0.069f);
                QianShadowBox(roofShadow, 0.005f, 0.0057f, 0.134f, side * 0.277f, 0.0086f, 0f);
                QianShadowBox(roofShadow, 0.072f, 0.015f, 0.071f, side * 0.233f, 0.0086f, 0.021f);
            }
            QianShadowBox(roofShadow, 0.091f, 0.018f, 0.060f, -0.104f, 0.0086f, 0.021f);
            AddShadowProxy(ctx, roof.transform, roofShadow, concrete);
            building.SetActive(false);
            return building;
        }

        static MeshBuilder QianTodayFloorShadow(bool ground, float galleryWall, float rearWall)
        {
            var proxy = new MeshBuilder();
            QianShadowBox(proxy, 0.558f, 0.0046f, 0.137f, 0f, 0f, 0.001f);
            QianShadowBox(proxy, 0.413f, TodayFloorH - 0.0046f, rearWall - galleryWall, 0f, 0.0046f, (rearWall + galleryWall) / 2f);
            QianShadowBox(proxy, 0.409f, 0.0044f, 0.011f, 0f, TodayFloorH - 0.0044f, QianTodayFront + 0.005f);
            foreach (float side in QianSides)
                QianShadowBox(proxy, 0.077f, TodayFloorH - 0.0015f, 0.137f, side * 0.240f, 0.0007f, 0.0005f);
            foreach (float x in QianPiers)
            {
                if (ground && x == 0f) continue;
                QianShadowBox(proxy, 0.0125f, TodayFloorH, 0.025f, x, 0f, QianTodayFront + 0.0075f);
            }
            if (ground)
                QianShadowBox(proxy, 0.105f, 0.0068f, 0.032f, 0f, 0.0316f, QianTodayFront + 0.004f);
            else
                QianShadowBox(proxy, 0.388f, 0.011f, 0.011f, 0f, 0.0053f, QianTodayFront + 0.005f);
            return proxy;
        }

        static void BuildQianTodayEntrance(Batch mesh, Material concrete, Material trim, Material glass)
        {
            QianBox(mesh, glass, 0.105f, 0.026f, 0.003f, 0f, 0.0045f, QianTodayFront + 0.022f);
            QianSash(mesh, trim, glass, QianFace(0f, 0.006f, QianTodayFront + 0.019f), 0.103f, 0.022f, 4, true);
            QianBox(mesh, trim, 0.105f, 0.0068f, 0.032f, 0f, 0.0316f, QianTodayFront + 0.004f, 0.00075f);
            QianBox(mesh, concrete, 0.105f, 0.0014f, 0.004f, 0f, 0.0302f, QianTodayFront - 0.0107f);
            for (int sign = -1; sign <= 1; sign++)
                QianBox(mesh, glass, 0.005f, 0.0045f, 0.00075f, sign * 0.010f, 0.033f, QianTodayFront - 0.0121f);
            for (int step = 0; step < 3; step++)
                QianBox(mesh, trim, 0.110f - 0.004f * step, 0.0018f, 0.028f - 0.005f * step, 0f, step * 0.0018f, QianTodayFront + step * 0.0025f, 0.0003f);
        }

        static void QianWindowScreen(Batch mesh, Material concrete, Material trim, Material glass, float x)
        {
            const float width = 0.046f, cell = width / 4f, height = 0.036f, bottom = 0.002f;
            QianBox(mesh, glass, 0.045f, height, 0.003f, x, bottom, -0.058f);
            for (int post = 0; post <= 4; post++)
            {
                QianBox(mesh, concrete, 0.0027f, height, 0.010f, x - width / 2f + post * cell, bottom, -0.062f);
                QianBox(mesh, trim, 0.0019f, height, 0.002f, x - width / 2f + post * cell, bottom, -0.0678f);
            }
            for (int rail = 0; rail <= 3; rail++)
                QianBox(mesh, trim, width + 0.002f, 0.0018f, 0.007f, x, bottom + rail * 0.0116f, -0.0648f);
        }

        // 窗的局部坐标与建筑一致：Y 从窗台起、-Z 朝向窗外，便于同一种窗用于侧墙和背墙。
        static Matrix4x4 QianFace(float x, float y, float z, float yaw = 0f)
        {
            return Matrix4x4.TRS(new Vector3(x, y, z), Quaternion.Euler(0f, yaw, 0f), Vector3.one);
        }

        static void QianSash(Batch mesh, Material trim, Material glass, Matrix4x4 face, float width, float height, int panes, bool transom)
        {
            const float rail = 0.0013f, projection = 0.0026f;
            mesh.Add(glass, ExhibitMeshKit.Quad(new Vector2(width, height)), face * Matrix4x4.Translate(new Vector3(0f, height / 2f, -0.00055f)));
            var vertical = QianSashStrip(rail, height, projection, true);
            for (int i = 0; i <= panes; i++)
                mesh.Add(trim, vertical, face * Matrix4x4.Translate(new Vector3(width * (i / (float)panes - 0.5f), 0f, -0.0009f)));
            var horizontal = QianSashStrip(width + rail, rail, projection, false);
            mesh.Add(trim, horizontal, face * Matrix4x4.Translate(new Vector3(0f, 0f, -0.0009f)));
            mesh.Add(trim, horizontal, face * Matrix4x4.Translate(new Vector3(0f, height - rail, -0.0009f)));
            if (transom) mesh.Add(trim, horizontal, face * Matrix4x4.Translate(new Vector3(0f, height * 0.68f, -0.0009f)));
        }

        // 每条窗棂只绘制面向观众的正面和两条见光长边，背面贴窗、短边藏在交接处。
        static MeshBuilder QianSashStrip(float width, float height, float depth, bool vertical)
        {
            var strip = new MeshBuilder();
            float x = width / 2f, z = depth / 2f;
            var lowLeft = new Vector3(-x, 0f, -z);
            var lowRight = new Vector3(x, 0f, -z);
            var highLeft = new Vector3(-x, height, -z);
            var highRight = new Vector3(x, height, -z);
            var back = Vector3.forward * depth;
            strip.AddFlatPolygon(new[] { lowLeft, highLeft, highRight, lowRight }, Vector3.back);
            if (vertical)
            {
                strip.AddFlatPolygon(new[] { lowLeft, lowLeft + back, highLeft + back, highLeft }, Vector3.left);
                strip.AddFlatPolygon(new[] { lowRight, highRight, highRight + back, lowRight + back }, Vector3.right);
            }
            else
            {
                strip.AddFlatPolygon(new[] { lowLeft, lowRight, lowRight + back, lowLeft + back }, Vector3.down);
                strip.AddFlatPolygon(new[] { highLeft, highLeft + back, highRight + back, highRight }, Vector3.up);
            }
            return strip;
        }

        static void QianBox(Batch mesh, Material material, float width, float height, float depth,
            float x, float y, float z, float bevel = 0f)
        {
            mesh.Add(material, ExhibitMeshKit.Box(new Vector3(width, height, depth), bevel).ScaleUv(QianStoneUv), new Vector3(x, y, z));
        }

        static void QianShadowBox(MeshBuilder mesh, float width, float height, float depth, float x, float y, float z)
        {
            mesh.Add(ExhibitMeshKit.Box(new Vector3(width, height, depth), 0f), Matrix4x4.Translate(new Vector3(x, y, z)));
        }

        static MeshBuilder QianSwatch(MeshBuilder mesh, int column)
        {
            return mesh.RemapUv(new Rect((column + 0.5f) / 8f, 0.5f, 0f, 0f));
        }
    }
}
