using SRTP.Tour.Exhibits;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SRTP.Tour.Editor.Exhibits
{
    public static partial class BuildExhibits
    {
        // ================================================================ 大礼堂「滴水涌泉」

        // 布局（米）：底座 0.80×0.46；后部大礼堂中心 z = 0.12，前部涌泉池中心 z = -0.11。照图册 hall_1、hall_3。
        public const float HallZ = 0.12f, PoolZ = -0.11f, PoolRadius = 0.112f;
        public const float WaterTop = 0.016f, BowlY = 0.056f, SprayRadius = 0.085f;
        public static readonly Vector3 SignPose = new Vector3(0f, 0.395f, 0.07f);

        static GameObject BuildHall()
        {
            Scene scene;
            var ctx = Begin("Hall", out scene);
            var navy = Mat(ctx, "navy", Hex("#0F1E33"), 0f, 0.35f);
            var gold = Mat(ctx, "gold", Hex("#C9A44A"), 0.8f, 0.55f);
            var stoneTexture = Tex("stone.png", true, false);
            var stone = Mat(ctx, "stone", Hex("#E9D9BE"), 0f, 0.23f, stoneTexture);
            var masonry = Mat(ctx, "masonry", Hex("#B9A68C"), 0f, 0.14f, stoneTexture);
            var copper = Glowable(Mat(ctx, "copper", Hex("#648C67"), 0.26f, 0.45f), null);
            var glass = Mat(ctx, "glass", Hex("#303B42"), 0.15f, 0.70f);
            var bronze = Mat(ctx, "bronze", Hex("#6F5141"), 0.45f, 0.48f);
            var water = Mat(ctx, "water", Hex("#227781"), 0f, 0.87f);
            var ripple = Fade(Mat(ctx, "ripple", new Color(0.85f, 0.97f, 1f, 0.7f), 0f, 0.9f));
            var sign = Mat(ctx, "sign", Color.white, 0f, 0.25f, Tex("hall_sign.png", false, false));
            const float y0 = 0.006f;
            var baseNode = Node(ctx, "Base", null, Vector3.zero);
            var bb = new Batch();
            Plinth(ctx, bb, new Vector2(0.80f, 0.46f), navy, gold);
            HallBox(bb, masonry, new Vector3(0.750f, y0 - 0.0016f, 0.422f), Vector3.zero, 0.0015f);
            for (int row = 0; row < 8; row++)
                for (int column = 0; column < 12; column++)
                    HallBox(bb, stone, new Vector3(0.0606f, 0.0016f, 0.0508f),
                        new Vector3((column - 5.5f) * 0.062f, y0 - 0.0016f, (row - 3.5f) * 0.052f));
            bb.Emit(ctx, baseNode.transform);
            var baseShadow = new MeshBuilder();
            AddHallShadowBox(baseShadow, new Vector3(0.798f, 0.0385f, 0.458f), new Vector3(0f, -0.034f, 0f));
            AddShadowProxy(ctx, baseNode.transform, baseShadow, navy);

            var hall = Node(ctx, "Hall", null, Vector3.zero).transform;
            BuildHallFacade(ctx, hall, stone, masonry, glass, bronze);
            BuildHallRoof(ctx, hall, stone, masonry, glass, bronze, gold, copper);
            AddShadowProxy(ctx, hall, HallBuildingShadow(), masonry);
            var pool = BuildHallPool(ctx, y0, stone, masonry, bronze, gold, water);
            AddShadowProxy(ctx, pool.transform, HallPoolShadow(y0), masonry);

            // ---- 涟漪（单位半径的细圆环，运行时缩放）、水滴、字牌：初始都隐藏
            var ripples = Node(ctx, "Ripples", null, new Vector3(0f, WaterTop + 0.0012f, PoolZ));
            var ring = ExhibitMeshKit.Lathe(new[] { new Vector2(1f, 0f), new Vector2(0.9f, 0f) }, 48);
            for (int i = 0; i < 3; i++)
            {
                var r = Part(ctx, "Ripple" + i, ripples.transform, ring, ripple, Vector3.zero);
                r.transform.localScale = new Vector3(0.02f, 1f, 0.02f);
                r.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.SetActive(false);
            }
            var drop = Part(ctx, "Drop", null, ExhibitMeshKit.Lathe(new[] { new Vector2(0f, 0f), new Vector2(0.004f, 0.002f), new Vector2(0.0055f, 0.005f), new Vector2(0.004f, 0.009f), new Vector2(0f, 0.014f) }, 16), water, new Vector3(0f, 0.30f, PoolZ));
            drop.SetActive(false);

            var signNode = Node(ctx, "Sign", null, SignPose);
            var sb = new Batch();
            sb.Add(gold, ExhibitMeshKit.Box(new Vector3(0.262f, 0.086f, 0.006f), 0.0015f), new Vector3(0f, -0.043f, 0.004f));
            sb.Emit(ctx, signNode.transform);
            Part(ctx, "Face", signNode.transform, ExhibitMeshKit.Quad(new Vector2(0.256f, 0.08f)), sign, Vector3.zero);
            signNode.SetActive(false);

            Node(ctx, "FxAnchor", null, new Vector3(0f, BowlY + 0.02f, PoolZ));

            // ---- 玩法（任务 8）：水滴落在池里偏右前的位置（避开中间的铜盆）
            var ex = ctx.Root.AddComponent<HallFountainExhibit>();
            ex.locationId = "seu_dlt_01";
            var impact = new Vector3(0.07f, WaterTop, PoolZ - 0.03f);
            ex.drop = drop.transform;
            ex.dropFrom = impact + Vector3.up * 0.28f;
            ex.dropTo = impact;
            ex.ripples = new Renderer[3];
            for (int i = 0; i < 3; i++) ex.ripples[i] = Find(ctx, "Ripples/Ripple" + i).GetComponent<Renderer>();
            ex.rippleCenter = new Vector3(impact.x, 0f, impact.z - PoolZ);
            ex.rippleMaxScale = 0.095f;
            ex.water = Find(ctx, "Pool/Water").GetComponent<Renderer>();
            ex.dome = Find(ctx, "Hall/Dome").GetComponent<Renderer>();
            ex.sign = signNode.transform;
            var soft = FxMaterial(true);
            var waterColor = new Color(0.9f, 0.97f, 1f, 1f);
            // 微缩比例的水：重力系数 0.25（真实重力下 0.5 m/s 的水柱只升 1 cm），中央水柱约 6 cm、小喷头约 2.5 cm（2026-10-19 截图里看不见水花后调）。
            ex.splashFx = Fx(ctx, "SplashFx", null, impact, Upward, soft, waterColor, 0.007f, 0.35f, 0.5f, 18, 0f, 0.4f, ParticleSystemShapeType.Cone, 0.004f, 35f);
            ex.jetFx = Fx(ctx, "JetFx", pool.transform, new Vector3(0f, BowlY - y0 + 0.014f, 0f), Upward, soft, waterColor, 0.012f, 0.6f, 0.5f, 0, 160f, 0.25f, ParticleSystemShapeType.Cone, 0.004f, 6f, true);
            ex.sprayFx = new ParticleSystem[6];
            for (int i = 0; i < 6; i++)
                ex.sprayFx[i] = Fx(ctx, "SprayFx", Find(ctx, "Pool/Sprays/Spray" + i), Vector3.zero, Upward, soft, waterColor, 0.009f, 0.38f, 0.3f, 0, 30f, 0.25f, ParticleSystemShapeType.Cone, 0.001f, 8f, true);
            ex.completeFx = GoldFx(ctx, new Vector3(0f, 0.34f, HallZ));
            ex.dropClip = Clip("drop");
            ex.splashClip = Clip("splash");
            ex.fountainClip = Clip("fountain_loop");
            return Finish(ctx, scene);
        }

        static readonly Vector2 HallStoneUv = new Vector2(1f / 0.12f, 1f / 0.12f);

        static void HallBox(Batch batch, Material material, Vector3 size, Vector3 bottom, float bevel = 0f)
        {
            batch.Add(material, ExhibitMeshKit.Box(size, bevel).ScaleUv(HallStoneUv), bottom);
        }

        static void AddHallShadowBox(MeshBuilder proxy, Vector3 size, Vector3 bottom)
        {
            proxy.Add(ExhibitMeshKit.Box(size, 0f), Matrix4x4.Translate(bottom));
        }

        // 阴影保留四柱间的空隙和山花、鼓座、穹顶与顶亭的外轮廓。
        static MeshBuilder HallBuildingShadow()
        {
            var proxy = new MeshBuilder();
            AddHallShadowBox(proxy, new Vector3(0.495f, 0.044f, 0.195f), new Vector3(0f, 0.007f, 0.119f));
            AddHallShadowBox(proxy, new Vector3(0.312f, 0.120f, 0.177f), new Vector3(0f, 0.052f, 0.123f));
            foreach (float side in new[] { -1f, 1f })
                AddHallShadowBox(proxy, new Vector3(0.098f, 0.118f, 0.161f), new Vector3(side * 0.199f, 0.053f, 0.123f));
            AddHallShadowBox(proxy, new Vector3(0.276f, 0.008f, 0.064f), new Vector3(0f, 0.046f, 0.010f));
            AddHallShadowBox(proxy, new Vector3(0.270f, 0.014f, 0.061f), new Vector3(0f, 0.166f, 0.006f));
            var column = ExhibitMeshKit.Cylinder(0.0086f, 0.113f, 8, true);
            for (int i = 0; i < 4; i++)
                proxy.Add(column, Matrix4x4.Translate(new Vector3((i - 1.5f) * 0.075f, 0.053f, 0f)));
            proxy.Add(ExhibitMeshKit.Extrude(new[] {
                new Vector2(-0.139f, 0f), new Vector2(0f, 0.036f), new Vector2(0.139f, 0f)
            }, 0.060f), Matrix4x4.Translate(new Vector3(0f, 0.181f, 0.006f)));

            var drum = new Vector3(0f, 0.174f, HallZ + 0.008f);
            var roofScale = new Vector3(1.57f, 1f, 1f);
            proxy.Add(ExhibitMeshKit.Cylinder(0.096f, 0.033f, 16, false), Matrix4x4.TRS(drum, Quaternion.identity, roofScale));
            proxy.Add(ExhibitMeshKit.Lathe(new[] {
                new Vector2(0.102f, 0f), new Vector2(0.095f, 0.024f), new Vector2(0.077f, 0.048f),
                new Vector2(0.052f, 0.062f), new Vector2(0.020f, 0.072f), new Vector2(0f, 0.072f)
            }, 24), Matrix4x4.TRS(drum + Vector3.up * 0.033f, Quaternion.identity, roofScale));
            proxy.Add(ExhibitMeshKit.Cylinder(0.029f, 0.027f, 8, true),
                Matrix4x4.Translate(new Vector3(0f, 0.279f, drum.z)));
            return proxy;
        }

        static MeshBuilder HallPoolShadow(float grade)
        {
            var proxy = ExhibitMeshKit.Lathe(new[] {
                new Vector2(0.125f, 0f), new Vector2(0.126f, 0.021f), new Vector2(0.128f, 0.026f),
                new Vector2(0.114f, 0.026f), new Vector2(0.113f, 0.008f)
            }, 24);
            proxy.Add(ExhibitMeshKit.Lathe(new[] {
                new Vector2(0f, 0f), new Vector2(0.018f, 0f), new Vector2(0.043f, 0.010f),
                new Vector2(0.060f, 0.023f), new Vector2(0f, 0.023f)
            }, 16), Matrix4x4.Translate(Vector3.up * (BowlY - grade)));
            var stem = ExhibitMeshKit.Cylinder(0.0075f, 0.043f, 8, true);
            foreach (float x in new[] { -0.019f, 0.019f })
                proxy.Add(stem, Matrix4x4.Translate(new Vector3(x, WaterTop - grade - 0.002f, 0f)));
            return proxy;
        }

        // 图册 hall_2、hall_4：两层门窗置于四根高柱后，两翼外侧可见壁柱，山花下还有一层台基入口。
        static void BuildHallFacade(Ctx ctx, Transform hall, Material stone, Material masonry, Material glass, Material bronze)
        {
            const float grade = 0.006f, podiumTop = 0.052f, eave = 0.166f;
            const float front = 0.033f, back = 0.213f, middle = (front + back) / 2f;
            var hb = new Batch();
            HallBox(hb, masonry, new Vector3(0.498f, 0.046f, 0.197f), new Vector3(0f, grade, 0.119f), 0.0015f);
            HallBox(hb, stone, new Vector3(0.503f, 0.0045f, 0.201f), new Vector3(0f, 0.009f, 0.119f), 0.0007f);
            HallBox(hb, stone, new Vector3(0.508f, 0.0045f, 0.204f), new Vector3(0f, 0.0475f, 0.119f), 0.0008f);
            HallBox(hb, masonry, new Vector3(0.315f, eave - podiumTop, back - front), new Vector3(0f, podiumTop, middle), 0.001f);
            HallBox(hb, stone, new Vector3(0.327f, 0.009f, 0.191f), new Vector3(0f, eave, middle), 0.001f);
            HallBox(hb, stone, new Vector3(0.320f, 0.004f, 0.186f), new Vector3(0f, 0.104f, middle), 0.0005f);

            float[] bays = { -0.075f, 0f, 0.075f };
            foreach (float x in bays)
            {
                HallOpening(hb, stone, glass, bronze, new Vector3(x, 0.010f, 0.019f), 0.031f, 0.032f, 2, 2);
                HallOpening(hb, stone, glass, bronze, new Vector3(x, 0.067f, front), 0.026f, 0.029f, 2, 3);
                HallOpening(hb, stone, glass, bronze, new Vector3(x, 0.120f, front), 0.025f, 0.029f, 2, 3);
            }
            for (int row = 0; row < 3; row++)
                for (int side = -1; side <= 1; side += 2)
                {
                    float y = 0.019f + row * 0.009f;
                    HallBox(hb, stone, new Vector3(0.060f, 0.0023f, 0.004f), new Vector3(side * 0.140f, y, 0.020f));
                    HallBox(hb, stone, new Vector3(0.021f, 0.0023f, 0.004f), new Vector3(side * 0.233f, y, 0.020f));
                }
            hb.Emit(ctx, Node(ctx, "Body", hall, Vector3.zero).transform);

            var wb = new Batch();
            const float wingFront = 0.041f;
            foreach (float side in new[] { -1f, 1f })
            {
                float x = side * 0.199f;
                HallBox(wb, masonry, new Vector3(0.100f, eave - podiumTop, 0.164f), new Vector3(x, podiumTop, wingFront + 0.082f), 0.001f);
                HallBox(wb, stone, new Vector3(0.112f, 0.007f, 0.173f), new Vector3(x, eave, wingFront + 0.082f), 0.001f);
                HallBox(wb, stone, new Vector3(0.108f, 0.0028f, 0.169f), new Vector3(x, 0.1045f, wingFront + 0.082f), 0.0004f);
                HallOpening(wb, stone, glass, bronze, new Vector3(x, 0.066f, wingFront), 0.026f, 0.032f, 2, 3);
                HallOpening(wb, stone, glass, bronze, new Vector3(x, 0.118f, wingFront), 0.026f, 0.034f, 2, 3);
                HallOpening(wb, stone, glass, bronze, new Vector3(x, 0.017f, 0.019f), 0.023f, 0.024f, 2, 2);
                foreach (float edge in new[] { -0.038f, 0.038f })
                {
                    HallBox(wb, stone, new Vector3(0.011f, 0.098f, 0.008f), new Vector3(x + edge, 0.058f, wingFront));
                    HallBox(wb, stone, new Vector3(0.016f, 0.006f, 0.011f), new Vector3(x + edge, 0.052f, wingFront - 0.001f), 0.0005f);
                    HallBox(wb, stone, new Vector3(0.017f, 0.005f, 0.011f), new Vector3(x + edge, 0.156f, wingFront - 0.001f), 0.0005f);
                }
                for (int i = 0; i < 3; i++)
                {
                    float z = 0.069f + i * 0.046f;
                    var axis = new Vector3(side * 0.249f, 0.071f, z);
                    HallOpening(wb, stone, glass, bronze, axis, 0.021f, 0.029f, 2, 3, side * -90f);
                    HallOpening(wb, stone, glass, bronze, axis + Vector3.up * 0.048f, 0.021f, 0.03f, 2, 3, side * -90f);
                }
            }
            wb.Emit(ctx, Node(ctx, "Wings", hall, Vector3.zero).transform);

            var pb = new Batch();
            const float columnZ = 0.000f, columnBase = 0.053f, shaftBase = 0.067f, shaftHeight = 0.084f;
            HallBox(pb, masonry, new Vector3(0.282f, 0.008f, 0.071f), new Vector3(0f, 0.045f, 0.010f), 0.001f);
            HallBox(pb, stone, new Vector3(0.278f, 0.004f, 0.066f), new Vector3(0f, 0.051f, 0.010f), 0.0006f);
            for (int i = 0; i < 4; i++)
                HallBox(pb, stone, new Vector3(0.253f - i * 0.002f, 0.003f, 0.034f - i * 0.005f),
                    new Vector3(0f, grade + i * 0.003f, 0.009f + i * 0.0025f), 0.0004f);

            var shaft = HallFlutedShaft(0.0106f, 0.0087f, shaftHeight);
            var foot = ExhibitMeshKit.Lathe(new[] {
                new Vector2(0.014f, 0f), new Vector2(0.014f, 0.0025f), new Vector2(0.0117f, 0.004f),
                new Vector2(0.0117f, 0.007f), new Vector2(0.0102f, 0.0082f), new Vector2(0.0106f, 0.010f)
            }, 24);
            var capital = ExhibitMeshKit.Lathe(new[] {
                new Vector2(0.0087f, 0f), new Vector2(0.0092f, 0.002f), new Vector2(0.0089f, 0.004f),
                new Vector2(0.0110f, 0.007f), new Vector2(0.0128f, 0.010f), new Vector2(0.0130f, 0.0115f)
            }, 24);
            for (int i = 0; i < 4; i++)
            {
                float x = (i - 1.5f) * 0.075f;
                HallBox(pb, stone, new Vector3(0.030f, 0.004f, 0.027f), new Vector3(x, columnBase, columnZ), 0.0006f);
                pb.Add(stone, foot, new Vector3(x, columnBase + 0.004f, columnZ));
                pb.Add(stone, shaft, new Vector3(x, shaftBase, columnZ));
                pb.Add(stone, capital, new Vector3(x, shaftBase + shaftHeight, columnZ));
                HallBox(pb, stone, new Vector3(0.028f, 0.0045f, 0.025f), new Vector3(x, 0.162f, columnZ), 0.0007f);
            }

            HallBox(pb, masonry, new Vector3(0.272f, 0.011f, 0.062f), new Vector3(0f, eave, 0.006f), 0.0007f);
            HallBox(pb, stone, new Vector3(0.277f, 0.0023f, 0.063f), new Vector3(0f, 0.167f, 0.006f));
            HallBox(pb, stone, new Vector3(0.285f, 0.004f, 0.069f), new Vector3(0f, 0.177f, 0.005f), 0.0005f);
            for (int i = 0; i < 27; i++)
                HallBox(pb, stone, new Vector3(0.0045f, 0.0028f, 0.0037f), new Vector3((i - 13) * 0.010f, 0.174f, -0.025f));
            const float gableHalf = 0.141f, gableRise = 0.037f;
            var pediment = new[] { new Vector2(-gableHalf, 0f), new Vector2(0f, gableRise), new Vector2(gableHalf, 0f) };
            pb.Add(masonry, ExhibitMeshKit.Extrude(pediment, 0.062f).ScaleUv(HallStoneUv), new Vector3(0f, 0.181f, 0.006f));
            foreach (float side in new[] { -1f, 1f })
            {
                var rake = new[] {
                    new Vector2(side * (gableHalf + 0.003f), 0.001f), new Vector2(0f, gableRise + 0.002f),
                    new Vector2(0f, gableRise - 0.003f), new Vector2(side * (gableHalf - 0.013f), 0.001f)
                };
                pb.Add(stone, ExhibitMeshKit.Extrude(rake, 0.005f).ScaleUv(HallStoneUv), new Vector3(0f, 0.181f, -0.026f));
            }
            pb.Emit(ctx, Node(ctx, "Portico", hall, Vector3.zero).transform);
        }

        // 开口坐标位于外墙表面，窗心后退于石套和木格条。
        static void HallOpening(Batch batch, Material stone, Material glass, Material bronze, Vector3 bottom,
            float width, float height, int cols, int rows, float yaw = 0f)
        {
            const float frame = 0.0014f;
            var rotation = Quaternion.Euler(0f, yaw, 0f);
            var pose = Matrix4x4.TRS(bottom, rotation, Vector3.one);
            var pane = ExhibitMeshKit.Box(new Vector3(width, height, 0.0028f), 0f);
            batch.Add(glass, pane, pose * Matrix4x4.Translate(new Vector3(0f, 0f, -0.0009f)));
            var frameGrid = ExhibitMeshKit.WindowGrid(
                new Vector2((width - (cols + 1) * frame) / cols, (height - (rows + 1) * frame) / rows), cols, rows, frame);
            batch.Add(bronze, frameGrid, pose * Matrix4x4.Translate(new Vector3(0f, 0f, -0.0028f)));
            var surround = new MeshBuilder();
            var jamb = ExhibitMeshKit.Box(new Vector3(0.0034f, height + 0.002f, 0.0045f), 0f).ScaleUv(HallStoneUv);
            foreach (float side in new[] { -1f, 1f })
                surround.Add(jamb, Matrix4x4.Translate(new Vector3(side * (width / 2f + 0.0014f), -0.0005f, -0.0012f)));
            surround.Add(ExhibitMeshKit.Box(new Vector3(width + 0.008f, 0.003f, 0.0055f), 0.0004f).ScaleUv(HallStoneUv),
                Matrix4x4.Translate(new Vector3(0f, height, -0.002f)));
            surround.Add(ExhibitMeshKit.Box(new Vector3(width + 0.009f, 0.0026f, 0.006f), 0.00035f).ScaleUv(HallStoneUv),
                Matrix4x4.Translate(new Vector3(0f, -0.002f, -0.002f)));
            batch.Add(stone, surround, pose);
        }

        static MeshBuilder HallFlutedShaft(float bottom, float top, float height)
        {
            const int sides = 36;
            var mesh = new MeshBuilder();
            var ring = new Vector2[sides];
            for (int i = 0; i < sides; i++)
            {
                float angle = i * 2f * Mathf.PI / sides;
                float radius = i % 3 == 1 ? 0.88f : 1f;
                ring[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            }
            for (int i = 0; i < sides; i++)
            {
                Vector2 a = ring[i], b = ring[(i + 1) % sides];
                Vector2 center = (a + b) * 0.5f;
                mesh.AddFlatPolygon(new[] { new Vector3(a.x * bottom, 0f, a.y * bottom), new Vector3(b.x * bottom, 0f, b.y * bottom),
                    new Vector3(b.x * top, height, b.y * top), new Vector3(a.x * top, height, a.y * top) }, new Vector3(center.x, 0f, center.y));
            }
            return mesh.ScaleUv(HallStoneUv);
        }

        static void BuildHallRoof(Ctx ctx, Transform hall, Material stone, Material masonry, Material glass,
            Material bronze, Material gold, Material copper)
        {
            const float drumY = 0.173f, rimRadius = 0.103f, domeRise = 0.074f;
            const float xStretch = 1.57f, lanternY = drumY + 0.034f + domeRise;
            var center = new Vector3(0f, drumY, HallZ + 0.008f);
            var scale = new Vector3(xStretch, 1f, 1f);
            var ringTransform = Matrix4x4.TRS(center, Quaternion.identity, scale);
            var rb = new Batch();
            rb.Add(masonry, ExhibitMeshKit.Lathe(new[] {
                new Vector2(0.100f, 0f), new Vector2(0.100f, 0.004f), new Vector2(0.097f, 0.005f),
                new Vector2(0.097f, 0.030f), new Vector2(0.101f, 0.031f), new Vector2(0.101f, 0.034f)
            }, 48).ScaleUv(HallStoneUv), ringTransform);
            rb.Add(stone, ExhibitMeshKit.Lathe(new[] {
                new Vector2(0.100f, 0.0295f), new Vector2(0.1035f, 0.031f), new Vector2(0.1035f, 0.034f)
            }, 48).ScaleUv(HallStoneUv), ringTransform);
            var sill = ExhibitMeshKit.Box(new Vector3(0.014f, 0.003f, 0.005f), 0f).ScaleUv(HallStoneUv);
            var slit = ExhibitMeshKit.Box(new Vector3(0.010f, 0.012f, 0.0035f), 0f);
            for (int i = 0; i < 16; i++)
            {
                float angle = (i + 0.5f) * 2f * Mathf.PI / 16f;
                var radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var normal = new Vector3(radial.x / xStretch, 0f, radial.z);
                var axis = center + Vector3.Scale(radial * 0.097f, scale) + Vector3.up * 0.009f;
                var facing = Quaternion.LookRotation(normal);
                rb.Add(glass, slit, Matrix4x4.TRS(axis + Vector3.up * 0.003f, facing, Vector3.one));
                rb.Add(stone, sill, Matrix4x4.TRS(axis, facing, Vector3.one));
                rb.Add(stone, sill, Matrix4x4.TRS(axis + Vector3.up * 0.014f, facing, Vector3.one));
            }

            var lantern = new Vector3(0f, lanternY - 0.0028f, center.z);
            rb.Add(bronze, ExhibitMeshKit.Cylinder(0.030f, 0.024f, 8, false), lantern);
            rb.Add(stone, ExhibitMeshKit.Cylinder(0.031f, 0.003f, 8, false), lantern);
            var lanternPane = ExhibitMeshKit.WindowGrid(new Vector2(0.0052f, 0.0065f), 3, 2, 0.0012f);
            for (int i = 0; i < 8; i++)
            {
                float angle = (i + 0.5f) * 2f * Mathf.PI / 8f;
                var radial = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                var axis = lantern + Vector3.up * 0.004f + radial * 0.028f;
                var facing = Quaternion.LookRotation(radial);
                rb.Add(glass, ExhibitMeshKit.Box(new Vector3(0.019f, 0.016f, 0.002f), 0f), Matrix4x4.TRS(axis, facing, Vector3.one));
                rb.Add(bronze, lanternPane, Matrix4x4.TRS(axis + radial * 0.0012f, facing, Vector3.one));
            }
            rb.Add(gold, ExhibitMeshKit.Lathe(new[] {
                new Vector2(0.0022f, 0f), new Vector2(0.002f, 0.002f), new Vector2(0.00075f, 0.004f), new Vector2(0.00075f, 0.015f), new Vector2(0f, 0.016f)
            }, 8), lantern + Vector3.up * 0.028f);
            rb.Emit(ctx, Node(ctx, "Drum", hall, Vector3.zero).transform);

            var domeProfile = new Vector2[13];
            for (int i = 0; i < domeProfile.Length; i++)
            {
                float pitch = 1.40f * i / (domeProfile.Length - 1);
                domeProfile[i] = new Vector2(rimRadius * Mathf.Cos(pitch), domeRise * Mathf.Sin(pitch));
            }
            var shell = ExhibitMeshKit.Lathe(domeProfile, 72);
            // 沿坡的凸缝并入同一网格，发光时与铜瓦同时亮起。
            for (int i = 0; i < 24; i++)
            {
                float angle = i * 2f * Mathf.PI / 24f;
                var outward = new Vector3(Mathf.Cos(angle), 0.6f, Mathf.Sin(angle));
                for (int row = 0; row + 1 < domeProfile.Length; row++)
                    foreach (float edge in new[] { -0.020f, 0.020f })
                        shell.AddFlatPolygon(new[] {
                            HallRoofPoint(domeProfile[row], angle + edge, 0.00022f), HallRoofPoint(domeProfile[row + 1], angle + edge, 0.00022f),
                            HallRoofPoint(domeProfile[row + 1], angle, 0.0013f), HallRoofPoint(domeProfile[row], angle, 0.0013f)
                        }, outward);
            }
            var dome = new MeshBuilder();
            dome.Add(shell, Matrix4x4.TRS(center + Vector3.up * 0.034f, Quaternion.identity, scale));
            dome.Add(ExhibitMeshKit.Lathe(new[] {
                new Vector2(0.032f, 0f), new Vector2(0.032f, 0.0025f), new Vector2(0.026f, 0.005f), new Vector2(0f, 0.006f)
            }, 8), Matrix4x4.Translate(lantern + Vector3.up * 0.023f));
            Part(ctx, "Dome", hall, dome, copper, Vector3.zero);
        }

        static Vector3 HallRoofPoint(Vector2 point, float angle, float relief)
        {
            return new Vector3((point.x + relief) * Mathf.Cos(angle), point.y, (point.x + relief) * Mathf.Sin(angle));
        }

        static GameObject BuildHallPool(Ctx ctx, float grade, Material stone, Material masonry,
            Material bronze, Material gold, Material water)
        {
            var pool = Node(ctx, "Pool", null, new Vector3(0f, grade, PoolZ));
            var rimProfile = new[] {
                new Vector2(0.128f, 0f), new Vector2(0.128f, 0.003f), new Vector2(0.126f, 0.004f),
                new Vector2(0.126f, 0.018f), new Vector2(0.1275f, 0.020f), new Vector2(0.1275f, 0.022f),
                new Vector2(0.113f, 0.022f), new Vector2(PoolRadius, 0.019f), new Vector2(PoolRadius, 0.008f)
            };
            Part(ctx, "Rim", pool.transform, ExhibitMeshKit.Lathe(rimProfile, 64).ScaleUv(new Vector2(8f, 30f)), masonry, Vector3.zero);
            var coping = new MeshBuilder();
            const int blocks = 40;
            for (int i = 0; i < blocks; i++)
            {
                float width = 2f * Mathf.PI / blocks, start = (i + 0.028f) * width, end = (i + 0.972f) * width;
                var a = new Vector2(Mathf.Cos(start), Mathf.Sin(start));
                var b = new Vector2(Mathf.Cos(end), Mathf.Sin(end));
                var middle = (a + b).normalized;
                float inner = PoolRadius + 0.001f;
                const float outer = 0.129f;
                coping.Add(ExhibitMeshKit.ExtrudeUp(new[] {
                    a * inner, a * outer, middle * outer, b * outer, b * inner, middle * inner
                }, 0.005f).ScaleUv(HallStoneUv), Matrix4x4.Translate(new Vector3(0f, 0.022f, 0f)));
            }
            Part(ctx, "Coping", pool.transform, coping, stone, Vector3.zero);
            Part(ctx, "Water", pool.transform, ExhibitMeshKit.Cylinder(PoolRadius + 0.001f, WaterTop - grade, 64, true), water, Vector3.zero);

            var bowl = new MeshBuilder();
            var localBowl = Vector3.up * (BowlY - grade);
            var vesselProfile = new[] {
                new Vector2(0f, 0f), new Vector2(0.019f, 0f), new Vector2(0.028f, 0.0022f), new Vector2(0.040f, 0.0075f),
                new Vector2(0.052f, 0.014f), new Vector2(0.060f, 0.0205f), new Vector2(0.062f, 0.024f),
                new Vector2(0.062f, 0.026f), new Vector2(0.057f, 0.026f), new Vector2(0.055f, 0.022f),
                new Vector2(0.047f, 0.014f), new Vector2(0.037f, 0.010f), new Vector2(0f, 0.010f)
            };
            bowl.Add(ExhibitMeshKit.Lathe(vesselProfile, 48), Matrix4x4.Translate(localBowl));
            var stemProfile = new[] {
                new Vector2(0.0105f, 0f), new Vector2(0.0105f, 0.005f), new Vector2(0.009f, 0.0065f),
                new Vector2(0.0078f, 0.008f), new Vector2(0.0078f, 0.034f), new Vector2(0.009f, 0.036f),
                new Vector2(0.010f, 0.037f), new Vector2(0.010f, 0.045f)
            };
            var trim = new MeshBuilder();
            trim.Add(ExhibitMeshKit.Lathe(new[] {
                new Vector2(0.0618f, 0.0233f), new Vector2(0.0627f, 0.0242f), new Vector2(0.0627f, 0.0255f),
                new Vector2(0.0617f, 0.0261f), new Vector2(0.0585f, 0.0261f)
            }, 48), Matrix4x4.Translate(localBowl));
            foreach (float side in new[] { -1f, 1f })
            {
                var stem = new Vector3(side * 0.019f, WaterTop - grade - 0.002f, 0f);
                bowl.Add(ExhibitMeshKit.Lathe(stemProfile, 20), Matrix4x4.Translate(stem));
                var collar = ExhibitMeshKit.Lathe(new[] {
                    new Vector2(0.0091f, 0f), new Vector2(0.0096f, 0.0006f), new Vector2(0.0096f, 0.0016f), new Vector2(0.0091f, 0.002f)
                }, 20);
                trim.Add(collar, Matrix4x4.Translate(stem + Vector3.up * 0.006f));
                trim.Add(collar, Matrix4x4.Translate(stem + Vector3.up * 0.034f));
            }
            var bowlNode = Part(ctx, "Bowl", pool.transform, bowl, bronze, Vector3.zero);
            Part(ctx, "LipAndCollars", bowlNode.transform, trim, gold, Vector3.zero);
            Part(ctx, "BowlWater", pool.transform, ExhibitMeshKit.Cylinder(0.0482f, 0.002f, 40, true), water,
                localBowl + Vector3.up * 0.013f);

            var sprays = Node(ctx, "Sprays", pool.transform, Vector3.zero);
            var nozzleShape = ExhibitMeshKit.Lathe(new[] {
                new Vector2(0.0045f, 0f), new Vector2(0.0045f, 0.002f), new Vector2(0.0034f, 0.0027f),
                new Vector2(0.0031f, 0.006f), new Vector2(0.0014f, 0.006f), new Vector2(0.0014f, 0.003f)
            }, 12);
            for (int i = 0; i < 6; i++)
            {
                float angle = (i + 0.5f) * 2f * Mathf.PI / 6f;
                var nozzle = Node(ctx, "Spray" + i, sprays.transform, new Vector3(Mathf.Cos(angle) * SprayRadius,
                    WaterTop - grade + 0.004f, Mathf.Sin(angle) * SprayRadius));
                Part(ctx, "Nozzle", nozzle.transform, nozzleShape, bronze, Vector3.down * 0.006f);
            }
            return pool;
        }
    }
}
