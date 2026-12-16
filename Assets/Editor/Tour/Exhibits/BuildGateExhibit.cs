using SRTP.Tour.Exhibits;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SRTP.Tour.Editor.Exhibits
{
    public static partial class BuildExhibits
    {
        // ================================================================ 四牌楼大门「校训印台」

        // 布局（米）：底座 0.80×0.44；后部大门中心 z = 0.11，前部木案中心 z = -0.10。
        public const float GateZ = 0.11f, DeskZ = -0.10f, PaperZ = -0.125f, SealRestZ = -0.045f;
        public static readonly float[] SealX = { -0.15f, -0.05f, 0.05f, 0.15f };
        public static readonly float[] ImprintX = { -0.12f, -0.04f, 0.04f, 0.12f };
        public const float DeskTop = 0.066f, PaperTop = 0.068f;

        const float GateFloor = 0.006f;
        const float GateBeamY = 0.304f, GateBeamHeight = 0.066f, GateBeamDepth = 0.066f;
        static readonly Vector2 GateStoneUv = Vector2.one / 0.10f;
        static readonly Vector2 GateWoodUv = new Vector2(1f / 0.32f, 1f / 0.15f);

        static GameObject BuildGate()
        {
            Scene scene;
            var ctx = Begin("Gate", out scene);
            var atlas = Tex("gate_text_atlas.png", false, true);
            var navy = Mat(ctx, "navy", Hex("#0F1E33"), 0f, 0.35f);
            var gold = Mat(ctx, "gold", Hex("#C9A44A"), 0.8f, 0.55f);
            var stone = Mat(ctx, "stone", Color.white, 0f, 0.18f, Tex("stone.png", true, false), new Vector2(1f, 1f));
            var wood = Mat(ctx, "wood", Color.white, 0f, 0.42f, Tex("wood.png", true, false));
            var paper = Mat(ctx, "paper", Color.white, 0f, 0.1f, Tex("paper.png", true, false));
            var jade = Mat(ctx, "jade", Hex("#2E6B57"), 0.05f, 0.7f);
            var lantern = Glowable(Mat(ctx, "lantern", Hex("#C42A20"), 0f, 0.35f), null);
            var text = Glowable(Mat(ctx, "text", Color.white, 0f, 0.3f, atlas), atlas);
            var imprint = Cutout(Mat(ctx, "imprint", Color.white, 0f, 0.15f, atlas), 0.35f);
            var iron = Mat(ctx, "iron", Hex("#1C1E21"), 0.6f, 0.45f);

            // ---- 底座和石铺地面
            var baseNode = Node(ctx, "Base", null, Vector3.zero);
            var bb = new Batch();
            Plinth(ctx, bb, new Vector2(0.80f, 0.44f), navy, gold);
            AddGatePaving(bb, stone);
            bb.Emit(ctx, baseNode.transform);

            // ---- 图册 door_4 的四根方柱、三门洞、分层檐口与两翼矮墙
            var gateNode = Node(ctx, "Gate", null, Vector3.zero);
            var gb = new Batch();
            AddGateStonework(gb, stone);
            AddGateIronwork(gb, iron);
            gb.Emit(ctx, gateNode.transform);

            // ---- 四块匾「東南大學」：贴在横楣正面
            var plaques = Node(ctx, "Plaques", null, Vector3.zero);
            float beamFront = GateZ - GateBeamDepth / 2f - 0.0024f;
            float[] plaqueX = { -0.165f, -0.055f, 0.055f, 0.165f };
            for (int i = 0; i < 4; i++)
            {
                var plaque = new MeshBuilder();
                plaque.Add(ExhibitMeshKit.Box(new Vector3(0.044f, 0.044f, 0.003f), 0.0007f)
                    .RemapUv(Cell(i, 0)), Matrix4x4.Translate(new Vector3(0f, -0.022f, 0.002f)));
                plaque.Add(ExhibitMeshKit.Quad(Vector2.one * 0.042f).RemapUv(Cell(i, 0)));
                Part(ctx, "Plaque" + i, plaques.transform, plaque, text, new Vector3(plaqueX[i], GateBeamY + GateBeamHeight / 2f, beamFront));
            }

            // ---- 四个红灯笼：挂在横楣下（物体原点在挂点，方便轻轻摆动）
            var lanterns = Node(ctx, "Lanterns", null, Vector3.zero);
            float[] lanternX = { -0.18f, -0.04f, 0.04f, 0.18f };
            var body = GateLanternBody();
            var ferrule = ExhibitMeshKit.Lathe(new[]
            {
                new Vector2(0.0052f, 0f), new Vector2(0.0078f, 0.001f),
                new Vector2(0.0078f, 0.0023f), new Vector2(0.0056f, 0.0038f),
            }, 12);
            var tassel = ExhibitMeshKit.Lathe(new[]
            {
                new Vector2(0.0031f, 0f), new Vector2(0.0021f, 0.006f),
                new Vector2(0.0024f, 0.009f), new Vector2(0.0018f, 0.011f),
            }, 8);
            for (int i = 0; i < 4; i++)
            {
                var node = Node(ctx, "Lantern" + i, lanterns.transform, new Vector3(lanternX[i], GateBeamY, GateZ));
                var lb = new Batch();
                lb.Add(gold, ExhibitMeshKit.Cylinder(0.0011f, 0.021f, 6, false), new Vector3(0f, -0.021f, 0f));
                lb.Add(gold, ferrule, new Vector3(0f, -0.025f, 0f));
                lb.Add(gold, ferrule, new Vector3(0f, -0.057f, 0f));
                lb.Add(gold, ExhibitMeshKit.Cylinder(0.0026f, 0.003f, 8, true), new Vector3(0f, -0.060f, 0f));
                lb.Add(lantern, tassel, new Vector3(0f, -0.071f, 0f));
                lb.Add(lantern, body, new Vector3(0f, -0.054f, 0f));
                lb.Emit(ctx, node.transform);
            }

            // ---- 木案（腿、横枨）和宣纸
            var deskNode = Node(ctx, "Desk", null, Vector3.zero);
            var db = new Batch();
            AddGateDesk(db, wood, gold, iron, lantern);
            db.Emit(ctx, deskNode.transform);
            var paperStack = new MeshBuilder();
            const float backingHeight = 0.0007f;
            paperStack.Add(ExhibitMeshKit.Box(new Vector3(0.364f, backingHeight, 0.103f), 0f));
            paperStack.Add(ExhibitMeshKit.Box(new Vector3(0.36f, PaperTop - DeskTop - backingHeight, 0.10f), 0.00045f),
                Matrix4x4.Translate(Vector3.up * backingHeight));
            Part(ctx, "Paper", null, paperStack.ScaleUv(Vector2.one / 0.36f), paper, new Vector3(0f, DeskTop, PaperZ));

            // ---- 四枚印章（每枚一个组，组原点在印底中心）：玉色印身、金色印钮、正面字签
            var seals = Node(ctx, "Seals", null, Vector3.zero);
            var sealBody = GateRectangularProfile(new[]
            {
                new Vector3(0.030f, 0f, 0.030f), new Vector3(0.034f, 0.002f, 0.034f),
                new Vector3(0.034f, 0.005f, 0.034f), new Vector3(0.031f, 0.007f, 0.031f),
                new Vector3(0.031f, 0.030f, 0.031f), new Vector3(0.028f, 0.034f, 0.028f),
            });
            var knob = ExhibitMeshKit.Lathe(new[]
            {
                new Vector2(0.010f, 0f), new Vector2(0.0115f, 0.0015f), new Vector2(0.010f, 0.003f),
                new Vector2(0.006f, 0.005f), new Vector2(0.005f, 0.008f), new Vector2(0.0096f, 0.012f),
                new Vector2(0.0105f, 0.016f), new Vector2(0.0075f, 0.021f), new Vector2(0f, 0.023f),
            }, 16);
            for (int i = 0; i < 4; i++)
            {
                var group = Node(ctx, "Seal" + i, seals.transform, new Vector3(SealX[i], DeskTop, SealRestZ));
                Part(ctx, "Body", group.transform, sealBody, jade, Vector3.zero);
                Part(ctx, "Knob", group.transform, knob, gold, new Vector3(0f, 0.034f, 0f));
                Part(ctx, "Face", group.transform, ExhibitMeshKit.Quad(Vector2.one * 0.022f).RemapUv(Cell(i, 1)), text, new Vector3(0f, 0.0185f, -0.0158f));
            }

            // ---- 纸上的四个印文（初始隐藏），面朝上，字头朝 +Z（从观看者一侧正读）
            var imprints = Node(ctx, "Imprints", null, Vector3.zero);
            for (int i = 0; i < 4; i++)
            {
                var go = Part(ctx, "Imprint" + i, imprints.transform, ExhibitMeshKit.Quad(new Vector2(0.034f, 0.034f)).RemapUv(Cell(i, 2)), imprint, new Vector3(ImprintX[i], PaperTop + 0.0006f, PaperZ));
                go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                go.SetActive(false);
            }

            Node(ctx, "FxAnchor", null, new Vector3(0f, PaperTop, PaperZ));

            // ---- 玩法（任务 8）
            var ex = ctx.Root.AddComponent<GateMottoExhibit>();
            ex.locationId = "seu_door_01";
            for (int i = 0; i < 4; i++)
            {
                ex.seals[i] = Find(ctx, "Seals/Seal" + i);
                ex.imprints[i] = Find(ctx, "Imprints/Imprint" + i).gameObject;
                ex.pressPoints[i] = new Vector3(ImprintX[i], PaperTop, PaperZ);
            }
            ex.lanterns = new Renderer[4];
            ex.plaques = new Renderer[4];
            for (int i = 0; i < 4; i++)
            {
                ex.lanterns[i] = RendererWith(Find(ctx, "Lanterns/Lantern" + i), lantern);
                ex.plaques[i] = Find(ctx, "Plaques/Plaque" + i).GetComponent<Renderer>();
            }
            ex.cinnabarFx = Fx(ctx, "CinnabarFx", null, new Vector3(0f, PaperTop, PaperZ), Upward, FxMaterial(true), new Color(0.78f, 0.16f, 0.12f),
                0.005f, 0.09f, 0.45f, 14, 0f, 0.4f, ParticleSystemShapeType.Cone, 0.008f, 70f);
            ex.completeFx = GoldFx(ctx, new Vector3(0f, 0.36f, GateZ - 0.05f));
            ex.stampClip = Clip("stamp");
            return Finish(ctx, scene);
        }

        static void AddGatePaving(Batch batch, Material stone)
        {
            batch.Add(stone, ExhibitMeshKit.Box(new Vector3(0.75f, 0.003f, 0.40f), 0.001f)
                .ScaleUv(GateStoneUv), Vector3.zero);
            const float pitchX = 0.087f, pitchZ = 0.088f;
            var flagstone = ExhibitMeshKit.Box(new Vector3(pitchX - 0.0012f, 0.003f, pitchZ - 0.0012f), 0.00065f)
                .ScaleUv(GateStoneUv);
            for (int row = 0; row < 4; row++)
            {
                for (int col = 0; col < 8; col++)
                    batch.Add(stone, flagstone, new Vector3((col - 3.5f) * pitchX, 0.003f, (row - 1.5f) * pitchZ));
            }
            foreach (float side in new[] { -1f, 1f })
            {
                batch.Add(stone, ExhibitMeshKit.Box(new Vector3(0.746f, 0.003f, 0.020f), 0.0008f)
                    .ScaleUv(GateStoneUv), new Vector3(0f, 0.003f, side * 0.1865f));
                batch.Add(stone, ExhibitMeshKit.Box(new Vector3(0.023f, 0.003f, 0.350f), 0.0008f)
                    .ScaleUv(GateStoneUv), new Vector3(side * 0.3615f, 0.003f, 0f));
            }
        }

        static void AddGateStonework(Batch batch, Material stone)
        {
            // 柱身竖槽在柱础和柱头之间止住，两侧门洞比中央门洞窄。
            var foot = GateRectangularProfile(new[]
            {
                new Vector3(0.064f, 0f, 0.064f), new Vector3(0.064f, 0.005f, 0.064f),
                new Vector3(0.060f, 0.007f, 0.061f), new Vector3(0.060f, 0.024f, 0.061f),
                new Vector3(0.054f, 0.027f, 0.055f), new Vector3(0.054f, 0.030f, 0.055f),
            }).ScaleUv(GateStoneUv);
            var shaft = ExhibitMeshKit.FlutedPillar(0.045f, 0.244f, 5).ScaleUv(GateStoneUv);
            var capital = GateRectangularProfile(new[]
            {
                new Vector3(0.045f, 0f, 0.045f), new Vector3(0.051f, 0.005f, 0.052f),
                new Vector3(0.051f, 0.009f, 0.052f), new Vector3(0.048f, 0.010f, 0.049f),
                new Vector3(0.050f, 0.013f, 0.053f), new Vector3(0.059f, 0.017f, 0.061f),
                new Vector3(0.059f, 0.020f, 0.061f), new Vector3(0.063f, 0.021f, 0.064f),
                new Vector3(0.063f, 0.024f, 0.064f),
            }).ScaleUv(GateStoneUv);
            foreach (float x in new[] { -0.2525f, -0.1075f, 0.1075f, 0.2525f })
            {
                batch.Add(stone, foot, new Vector3(x, GateFloor, GateZ));
                batch.Add(stone, shaft, new Vector3(x, 0.036f, GateZ));
                batch.Add(stone, capital, new Vector3(x, 0.280f, GateZ));
            }

            // 横楣正面用三道薄凹接缝表现石料；檐口与女儿墙保持连续轮廓。
            var entablature = GateRectangularProfile(new[]
            {
                new Vector3(0.558f, 0f, 0.067f), new Vector3(0.567f, 0.002f, 0.074f),
                new Vector3(0.567f, 0.005f, 0.074f), new Vector3(0.560f, 0.008f, 0.066f),
                new Vector3(0.560f, 0.012f, 0.066f), new Vector3(0.558f, 0.0125f, 0.063f),
                new Vector3(0.558f, 0.035f, 0.063f), new Vector3(0.560f, 0.036f, 0.066f),
                new Vector3(0.560f, 0.037f, 0.066f), new Vector3(0.558f, 0.038f, 0.063f),
                new Vector3(0.558f, 0.0595f, 0.063f), new Vector3(0.561f, 0.061f, 0.066f),
                new Vector3(0.561f, GateBeamHeight, 0.066f),
            }).ScaleUv(GateStoneUv);
            batch.Add(stone, entablature, new Vector3(0f, GateBeamY, GateZ));
            var cornice = GateRectangularProfile(new[]
            {
                new Vector3(0.561f, 0f, 0.066f), new Vector3(0.569f, 0.002f, 0.073f),
                new Vector3(0.574f, 0.005f, 0.077f), new Vector3(0.574f, 0.007f, 0.077f),
                new Vector3(0.582f, 0.008f, 0.084f), new Vector3(0.585f, 0.011f, 0.086f),
                new Vector3(0.583f, 0.015f, 0.084f), new Vector3(0.557f, 0.016f, 0.062f),
                new Vector3(0.552f, 0.020f, 0.059f),
            }).ScaleUv(GateStoneUv);
            batch.Add(stone, cornice, new Vector3(0f, GateBeamY + GateBeamHeight, GateZ));
            var parapet = GateRectangularProfile(new[]
            {
                new Vector3(0.302f, 0f, 0.054f), new Vector3(0.299f, 0.006f, 0.053f),
                new Vector3(0.266f, 0.006f, 0.050f), new Vector3(0.263f, 0.011f, 0.049f),
                new Vector3(0.222f, 0.011f, 0.047f), new Vector3(0.222f, 0.023f, 0.047f),
                new Vector3(0.219f, 0.026f, 0.044f),
            }).ScaleUv(GateStoneUv);
            batch.Add(stone, parapet, new Vector3(0f, 0.390f, GateZ));

            var wingCourse = ExhibitMeshKit.Box(new Vector3(0.110f, 0.0243f, 0.036f), 0.00065f).ScaleUv(GateStoneUv);
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * 0.329f;
                batch.Add(stone, ExhibitMeshKit.Box(new Vector3(0.108f, 0.1476f, 0.033f), 0.0005f)
                    .ScaleUv(GateStoneUv), new Vector3(x, GateFloor, GateZ + 0.010f));
                for (int course = 0; course < 6; course++)
                    batch.Add(stone, wingCourse, new Vector3(x, GateFloor + course * 0.0246f, GateZ + 0.010f));
                batch.Add(stone, ExhibitMeshKit.Box(new Vector3(0.115f, 0.008f, 0.044f), 0.0018f)
                    .ScaleUv(GateStoneUv), new Vector3(x, GateFloor + 0.1476f, GateZ + 0.010f));
            }
        }

        static void AddGateIronwork(Batch batch, Material iron)
        {
            // 两侧的门扇各有中缝、铰链和尖矛，中央主门保持敞开。
            const float grilleZ = GateZ + 0.012f;
            const float leafW = 0.046f, grilleTop = 0.153f;
            var post = ExhibitMeshKit.Box(new Vector3(0.0031f, grilleTop, 0.0044f), 0.0004f);
            var picket = ExhibitMeshKit.Box(new Vector3(0.0021f, grilleTop, 0.0021f), 0f);
            var rail = ExhibitMeshKit.Box(new Vector3(leafW, 0.0038f, 0.0044f), 0.0004f);
            var spear = ExhibitMeshKit.Extrude(new[]
            {
                new Vector2(-0.0010f, 0f), new Vector2(0.0010f, 0f),
                new Vector2(0.0023f, 0.0030f), new Vector2(0f, 0.0080f),
                new Vector2(-0.0023f, 0.0030f),
            }, 0.0021f);
            foreach (float openingX in new[] { -0.18f, 0.18f })
            {
                foreach (float side in new[] { -1f, 1f })
                {
                    float leafX = openingX + side * 0.024f;
                    foreach (float y in new[] { 0.013f, 0.087f, 0.151f })
                        batch.Add(iron, rail, new Vector3(leafX, GateFloor + y, grilleZ));
                    for (int i = 0; i < 6; i++)
                    {
                        float x = leafX + (i - 2.5f) * 0.00845f;
                        batch.Add(iron, i == 0 || i == 5 ? post : picket, new Vector3(x, GateFloor + 0.002f, grilleZ));
                        batch.Add(iron, spear, new Vector3(x, GateFloor + 0.002f + grilleTop, grilleZ));
                    }
                    foreach (float y in new[] { 0.022f, 0.128f })
                        batch.Add(iron, ExhibitMeshKit.Cylinder(0.0030f, 0.009f, 6, true),
                            new Vector3(leafX + side * 0.023f, GateFloor + y, grilleZ - 0.0008f));
                }
                batch.Add(iron, ExhibitMeshKit.Box(new Vector3(0.013f, 0.004f, 0.0020f), 0.0004f),
                    new Vector3(openingX, GateFloor + 0.083f, grilleZ - 0.0025f));
            }
        }

        static void AddGateDesk(Batch batch, Material wood, Material gold, Material iron, Material red)
        {
            // 案面、束腰和牙板下留空，木纹沿长边延伸。
            var top = GateRectangularProfile(new[]
            {
                new Vector3(0.459f, 0f, 0.151f), new Vector3(0.465f, 0.003f, 0.156f),
                new Vector3(0.475f, 0.0045f, 0.166f), new Vector3(0.480f, 0.007f, 0.170f),
                new Vector3(0.480f, 0.010f, 0.170f), new Vector3(0.476f, 0.012f, 0.166f),
            }).ScaleUv(GateWoodUv);
            batch.Add(wood, top, new Vector3(0f, DeskTop - 0.012f, DeskZ));
            var leg = GateRectangularProfile(new[]
            {
                new Vector3(0.020f, 0f, 0.020f), new Vector3(0.021f, 0.005f, 0.021f),
                new Vector3(0.016f, 0.010f, 0.016f), new Vector3(0.014f, 0.019f, 0.014f),
                new Vector3(0.016f, 0.042f, 0.016f), new Vector3(0.020f, 0.048f, 0.020f),
            }).ScaleUv(GateWoodUv);
            var apron = ExhibitMeshKit.Extrude(new[]
            {
                new Vector2(-0.215f, 0.001f), new Vector2(-0.196f, 0.001f),
                new Vector2(-0.177f, 0.007f), new Vector2(0.177f, 0.007f),
                new Vector2(0.196f, 0.001f), new Vector2(0.215f, 0.001f),
                new Vector2(0.215f, 0.018f), new Vector2(-0.215f, 0.018f),
            }, 0.008f).ScaleUv(GateWoodUv);
            var inlay = ExhibitMeshKit.Box(new Vector3(0.345f, 0.0018f, 0.00085f), 0f);
            foreach (float side in new[] { -1f, 1f })
            {
                foreach (float corner in new[] { -1f, 1f })
                    batch.Add(wood, leg, new Vector3(side * 0.215f, GateFloor, DeskZ + corner * 0.065f));
                batch.Add(wood, apron, new Vector3(0f, 0.036f, DeskZ + side * 0.065f));
                batch.Add(wood, ExhibitMeshKit.Box(new Vector3(0.010f, 0.009f, 0.128f), 0.001f)
                    .ScaleUv(GateWoodUv), new Vector3(side * 0.215f, 0.035f, DeskZ));
                batch.Add(gold, inlay, new Vector3(0f, 0.049f, DeskZ + side * 0.0692f));
                batch.Add(wood, ExhibitMeshKit.Box(new Vector3(0.008f, 0.006f, 0.115f), 0.0008f)
                    .ScaleUv(GateWoodUv), new Vector3(side * 0.215f, 0.019f, DeskZ));
            }
            batch.Add(wood, ExhibitMeshKit.Box(new Vector3(0.430f, 0.007f, 0.012f), 0.001f)
                .ScaleUv(GateWoodUv), new Vector3(0f, 0.019f, DeskZ));

            // 朱砂印泥碟在纸张左侧，避开四枚印章的压印路径。
            var dish = ExhibitMeshKit.Lathe(new[]
            {
                new Vector2(0f, 0f), new Vector2(0.011f, 0f), new Vector2(0.015f, 0.004f),
                new Vector2(0.016f, 0.007f), new Vector2(0.0145f, 0.009f),
                new Vector2(0.0132f, 0.0083f), new Vector2(0.0113f, 0.0064f),
                new Vector2(0f, 0.0064f),
            }, 20);
            var dishPosition = new Vector3(-0.210f, DeskTop, PaperZ);
            batch.Add(iron, dish, dishPosition);
            batch.Add(gold, ExhibitMeshKit.Lathe(new[]
            {
                new Vector2(0.0153f, 0.006f), new Vector2(0.0161f, 0.0067f),
                new Vector2(0.0161f, 0.0074f), new Vector2(0.0152f, 0.0087f),
            }, 20), dishPosition);
            batch.Add(red, ExhibitMeshKit.Cylinder(0.0108f, 0.0012f, 20, true),
                dishPosition + Vector3.up * 0.0064f);
        }

        // 连续截面共用边，避免层层重叠的盒子形成共面或重复三角形。
        static MeshBuilder GateRectangularProfile(Vector3[] sections)
        {
            var rings = new Vector3[sections.Length][];
            for (int i = 0; i < sections.Length; i++)
            {
                float x = sections[i].x * 0.5f, y = sections[i].y, z = sections[i].z * 0.5f;
                rings[i] = new[]
                {
                    new Vector3(-x, y, -z), new Vector3(x, y, -z),
                    new Vector3(x, y, z), new Vector3(-x, y, z),
                };
            }
            Vector3[] sides = { Vector3.back, Vector3.right, Vector3.forward, Vector3.left };
            var mesh = new MeshBuilder();
            mesh.AddFlatPolygon(rings[0], Vector3.down);
            for (int row = 1; row < rings.Length; row++)
            {
                for (int side = 0; side < sides.Length; side++)
                {
                    int next = (side + 1) % sides.Length;
                    Vector3 normal = sides[side];
                    if (sections[row].y == sections[row - 1].y)
                        normal += sections[row].x < sections[row - 1].x ? Vector3.up : Vector3.down;
                    mesh.AddFlatPolygon(new[]
                    {
                        rings[row - 1][side], rings[row - 1][next], rings[row][next], rings[row][side],
                    }, normal);
                }
            }
            mesh.AddFlatPolygon(rings[rings.Length - 1], Vector3.up);
            return mesh;
        }

        static MeshBuilder GateLanternBody()
        {
            // 扁圆灯笼的丝绸分瓣用轮廓和法线表现，共用每盏灯的发光网格。
            const int bands = 8, slices = 36;
            const float halfHeight = 0.015f, radius = 0.0215f, latitude = 1.24f;
            var mesh = new MeshBuilder();
            var points = new int[bands + 1, slices + 1];
            for (int row = 0; row <= bands; row++)
            {
                float v = (float)row / bands;
                float phi = Mathf.Lerp(-latitude, latitude, v);
                for (int slice = 0; slice <= slices; slice++)
                {
                    float u = (float)slice / slices;
                    float theta = u * 2f * Mathf.PI;
                    float ribPhase = 12f * theta;
                    float rib = 0.98f + 0.02f * Mathf.Cos(ribPhase);
                    var radial = new Vector3(Mathf.Cos(theta), 0f, Mathf.Sin(theta));
                    var tangent = new Vector3(-radial.z, 0f, radial.x);
                    float ring = Mathf.Cos(phi);
                    var position = radial * (radius * ring * rib) + Vector3.up * (halfHeight * (1f + Mathf.Sin(phi)));
                    var normal = (radial + tangent * (0.22f * Mathf.Sin(ribPhase))) * ring / radius
                        + Vector3.up * (Mathf.Sin(phi) / halfHeight);
                    points[row, slice] = mesh.AddVertex(position, normal, new Vector2(u, v));
                }
            }
            for (int row = 0; row < bands; row++)
            {
                for (int slice = 0; slice < slices; slice++)
                {
                    float a = (slice + 0.5f) * 2f * Mathf.PI / slices;
                    var normal = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    mesh.AddTriangleOutward(points[row, slice], points[row, slice + 1], points[row + 1, slice + 1], normal);
                    mesh.AddTriangleOutward(points[row, slice], points[row + 1, slice + 1], points[row + 1, slice], normal);
                }
            }
            return mesh;
        }
    }
}
