using System;
using System.Collections.Generic;
using System.IO;
using SRTP.Tour.Exhibits;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SRTP.Tour.Editor.Exhibits
{
    /// <summary>
    /// 地标互动展品（2026-10-19）的模型生成：代码建模 → Mesh / 材质资产 + 预制体，放在 Assets/Tour/Exhibits/&lt;Site&gt;/。
    /// 可重复执行：网格、材质按原路径原 GUID 覆盖，预制体整体重存；只动本工具自己的产物。
    /// 预制体约定：根 &lt;Site&gt;Exhibit，原点在底座顶面中心，正面朝 −Z，全部在第 29 层（ExhibitLighting.Layer）。
    /// 比例照图册照片（door_4 等），是示意模型，不是测绘复原。
    /// </summary>
    public static partial class BuildExhibits
    {
        public const string Root = "Assets/Tour/Exhibits";
        public const string TextureFolder = Root + "/Textures";

        [MenuItem("SRTP/互动展品/生成全部模型")]
        static void BuildAllMenu()
        {
            foreach (var site in new[] { "gate", "hall", "meian", "qian" }) Debug.Log("[BuildExhibits] " + site + " → " + AssetDatabase.GetAssetPath(Build(site)));
            ImportAudio();
            WriteCatalog();
        }

        public const string AudioFolder = Root + "/Audio";
        public const string CatalogPath = Root + "/ExhibitCatalog.asset";

        /// <summary>
        /// 写展品目录（计划「文案」表）：地标 → 预制体、标题条、完成说明，内容状态「草稿·待审核」。已有则原地更新（GUID 不变）。
        /// 说明文字的出处见 spec §6：大门（东南大学校史网站）、大礼堂（seu-guide-txt/大礼堂 (3).txt）、
        /// 梅庵（mei_07、mei_18）、前工院（前工院 (3).txt、前工院.txt，1987 年见图册说明，待校核）。
        /// </summary>
        [MenuItem("SRTP/互动展品/写展品目录")]
        public static ExhibitCatalog WriteCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<ExhibitCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<ExhibitCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            Func<string, GameObject> prefab = site => AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/" + site + "/" + site + "Exhibit.prefab");
            const string draft = "草稿·待审核";
            catalog.entries = new[]
            {
                new ExhibitCatalog.Entry { locationId = "seu_door_01", title = "互动 · 校训印台", caption = "东南大学校训：止于至善", contentStatus = draft, prefab = prefab("Gate") },
                new ExhibitCatalog.Entry { locationId = "seu_dlt_01", title = "互动 · 滴水涌泉", caption = "2002 年百年校庆时，大礼堂前增建涌泉池，寓意师生对父母、母校和社会之恩当涌泉相报", contentStatus = draft, prefab = prefab("Hall") },
                new ExhibitCatalog.Entry { locationId = "seu_mei_01", title = "互动 · 松风琴韵", caption = "南高时期王燕卿在梅庵教授古琴，梅庵琴派由此得名；诗句出自刘长卿《听弹琴》", contentStatus = draft, prefab = prefab("Meian") },
                new ExhibitCatalog.Entry { locationId = "seu_qian_01", title = "互动 · 图纸成形", caption = "1929 年始建为两层教学楼，1957 年命名前工院，1987 年原地重建", contentStatus = draft, prefab = prefab("Qian") },
            };
            EditorUtility.SetDirty(catalog);
            AssetDatabase.SaveAssets();
            return catalog;
        }

        /// <summary>
        /// 合成音效的导入设置（gen_exhibit_audio.py 生成）：短音效 Decompress On Load + ADPCM，喷泉循环 Compressed In Memory + Vorbis 70%；
        /// 全部预载、不强制单声道（文件本身就是单声道）。返回改动的文件数。
        /// </summary>
        [MenuItem("SRTP/互动展品/音效导入设置")]
        public static int ImportAudio()
        {
            int changed = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { AudioFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) continue;
                bool loop = Path.GetFileNameWithoutExtension(path) == "fountain_loop";
                var s = importer.defaultSampleSettings;
                var load = loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                var format = loop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM;
                if (s.loadType == load && s.compressionFormat == format && s.preloadAudioData && (!loop || Mathf.Approximately(s.quality, 0.7f))) continue;
                s.loadType = load;
                s.compressionFormat = format;
                s.preloadAudioData = true;
                if (loop) s.quality = 0.7f;
                importer.defaultSampleSettings = s;
                importer.SaveAndReimport();
                changed++;
            }
            Debug.Log("[BuildExhibits] 音效导入设置：改了 " + changed + " 个");
            return changed;
        }

        /// <summary>生成一站，返回预制体资产。site：gate / hall / meian / qian。</summary>
        public static GameObject Build(string site)
        {
            switch (site)
            {
                case "gate": return BuildGate();
                case "hall": return BuildHall();
                case "meian": return BuildMeian();
                case "qian": return BuildQian();
                default: throw new ArgumentException("未知的站：" + site);
            }
        }

        // ================================================================ 通用

        sealed class Ctx
        {
            public string Site;            // 目录名，如 Gate
            public string Folder;          // Assets/Tour/Exhibits/Gate
            public GameObject Root;
            public readonly Dictionary<string, Material> Materials = new Dictionary<string, Material>();
            public int MeshCount;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace("\\", "/");
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        /// <summary>贴图导入：最大 1024、mipmap、sRGB、Android ASTC 6x6；repeat 决定平铺。</summary>
        static Texture2D Tex(string file, bool repeat, bool alpha)
        {
            string path = TextureFolder + "/" + file;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new FileNotFoundException("缺贴图（先运行 gen_exhibit_textures.py）：" + path);
            bool changed = false;
            Action<bool> mark = c => changed |= c;
            mark(importer.textureType != TextureImporterType.Default); importer.textureType = TextureImporterType.Default;
            mark(importer.maxTextureSize != 1024); importer.maxTextureSize = 1024;
            mark(!importer.mipmapEnabled); importer.mipmapEnabled = true;
            mark(!importer.sRGBTexture); importer.sRGBTexture = true;
            var wrap = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            mark(importer.wrapMode != wrap); importer.wrapMode = wrap;
            mark(importer.alphaIsTransparency != alpha); importer.alphaIsTransparency = alpha;
            mark(importer.anisoLevel != 4); importer.anisoLevel = 4;
            var android = importer.GetPlatformTextureSettings("Android");
            if (!android.overridden || android.format != TextureImporterFormat.ASTC_6x6 || android.maxTextureSize != 1024)
            {
                android.overridden = true;
                android.format = TextureImporterFormat.ASTC_6x6;
                android.maxTextureSize = 1024;
                importer.SetPlatformTextureSettings(android);
                changed = true;
            }
            if (changed) importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Standard 材质：按名字取已有资产或新建，每次都重设属性。</summary>
        static Material Mat(Ctx ctx, string key, Color color, float metallic, float smoothness, Texture2D texture = null, Vector2? tiling = null)
        {
            Material m;
            if (!ctx.Materials.TryGetValue(key, out m))
            {
                string folder = ctx.Folder + "/Materials";
                EnsureFolder(folder);
                string path = folder + "/" + ctx.Site + "_" + key + ".mat";
                m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null)
                {
                    m = new Material(Shader.Find("Standard"));
                    AssetDatabase.CreateAsset(m, path);
                }
                ctx.Materials[key] = m;
            }
            m.shader = Shader.Find("Standard");
            m.color = color;
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Glossiness", smoothness);
            m.mainTexture = texture;
            m.mainTextureScale = tiling ?? Vector2.one;
            m.SetFloat("_Mode", 0f);
            m.SetOverrideTag("RenderType", "");
            m.SetInt("_SrcBlend", 1);
            m.SetInt("_DstBlend", 0);
            m.SetInt("_ZWrite", 1);
            m.DisableKeyword("_ALPHATEST_ON");
            m.DisableKeyword("_ALPHABLEND_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.DisableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
            m.SetTexture("_EmissionMap", null);
            m.renderQueue = -1;
            m.enableInstancing = true;
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>可以发光的材质：打开 _EMISSION、发光色为黑（运行时用 MaterialPropertyBlock 点亮）。</summary>
        static Material Glowable(Material m, Texture2D emissionMap)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
            m.SetTexture("_EmissionMap", emissionMap);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            return m;
        }

        /// <summary>镂空（Cutout）：印文、松针这类有透明底的贴图。</summary>
        static Material Cutout(Material m, float cutoff)
        {
            m.SetFloat("_Mode", 1f);
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cutoff", cutoff);
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            return m;
        }

        /// <summary>半透明淡入淡出（Fade）：涟漪、水花这类要改透明度的。</summary>
        static Material Fade(Material m)
        {
            m.SetFloat("_Mode", 2f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_ALPHABLEND_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return m;
        }

        // ---------------------------------------------------------------- 粒子

        const string FxSource = "Assets/Tour/Effects/Materials/cfxr magic star hdr ab (Tour).mat";
        const string SoftTexture = "Assets/JMO Assets/Cartoon FX Remaster/CFXR Assets/Graphics/cfxr fire circle blur.png";

        /// <summary>
        /// 粒子材质：复制任务 6 已在头显上验证过的 CFXR 材质（关软粒子、HDR 增亮和抖动阴影），soft 时换成 CFXR 的圆形柔光贴图。
        /// CFXR 原包不改。已有则原地保留（只重设贴图）。
        /// </summary>
        static Material FxMaterial(bool soft)
        {
            string folder = Root + "/Materials";
            EnsureFolder(folder);
            string path = folder + (soft ? "/exhibit_fx_soft.mat" : "/exhibit_fx_star.mat");
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                if (!AssetDatabase.CopyAsset(FxSource, path)) throw new IOException("复制粒子材质失败：" + FxSource);
                m = AssetDatabase.LoadAssetAtPath<Material>(path);
            }
            if (soft)
            {
                var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(SoftTexture);
                if (tex == null) throw new FileNotFoundException("缺 CFXR 贴图：" + SoftTexture);
                m.mainTexture = tex;
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>一个小粒子系统（米制、本地空间、不自动播放）。burst &gt; 0 是一次性爆发，rate &gt; 0 是持续喷（loop）。</summary>
        static ParticleSystem Fx(Ctx ctx, string name, Transform parent, Vector3 localPosition, Quaternion localRotation, Material material, Color color,
            float size, float speed, float lifetime, int burst, float rate, float gravity, ParticleSystemShapeType shape, float radius, float angle, bool stretch = false)
        {
            var go = Node(ctx, name, parent, localPosition);
            go.transform.localRotation = localRotation;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = rate > 0f;
            main.duration = rate > 0f ? 1f : Mathf.Max(lifetime, 0.2f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.7f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.6f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            main.startColor = color;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = burst > 0 ? burst + 4 : Mathf.CeilToInt(rate * lifetime * 1.3f) + 2; // 刚好够用，守住同屏粒子预算
            var emission = ps.emission;
            emission.rateOverTime = rate;
            emission.SetBursts(burst > 0 ? new[] { new ParticleSystem.Burst(0f, (short)burst) } : new ParticleSystem.Burst[0]);
            var sh = ps.shape;
            sh.shapeType = shape;
            sh.radius = radius;
            sh.angle = angle;
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = gradient;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.4f));
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = stretch ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
            if (stretch) { renderer.velocityScale = 0.06f; renderer.lengthScale = 1.2f; } // 水柱：按速度拉成水线
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.maxParticleSize = 0.2f;
            return ps;
        }

        static readonly Quaternion Upward = Quaternion.Euler(-90f, 0f, 0f); // 粒子形状默认沿 +Z 发射，转成向上

        static ParticleSystem GoldFx(Ctx ctx, Vector3 localPosition)
        {
            return Fx(ctx, "CompleteFx", null, localPosition, Upward, FxMaterial(false), new Color(1f, 0.82f, 0.35f),
                0.014f, 0.16f, 1.1f, 26, 0f, -0.05f, ParticleSystemShapeType.Sphere, 0.09f, 0f);
        }

        static AudioClip Clip(string name)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioFolder + "/" + name + ".wav");
            if (clip == null) throw new FileNotFoundException("缺音效（先运行 gen_exhibit_audio.py）：" + name);
            return clip;
        }

        static Transform Find(Ctx ctx, string path)
        {
            var t = ctx.Root.transform.Find(path);
            if (t == null) throw new InvalidOperationException(ctx.Site + " 预制体缺子物体 " + path);
            return t;
        }

        /// <summary>某物体下用指定材质的第一个渲染器。</summary>
        static Renderer RendererWith(Transform node, Material material)
        {
            foreach (var r in node.GetComponentsInChildren<Renderer>(true)) if (r.sharedMaterial == material) return r;
            throw new InvalidOperationException(node.name + " 下没有用 " + material.name + " 的渲染器");
        }

        /// <summary>网格存成资产（已有则原地覆盖，GUID 不变）。</summary>
        static Mesh SaveMesh(Ctx ctx, Mesh mesh)
        {
            string folder = ctx.Folder + "/Meshes";
            EnsureFolder(folder);
            string path = folder + "/" + mesh.name + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            ctx.MeshCount++;
            if (existing == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                return mesh;
            }
            existing.Clear();
            EditorUtility.CopySerialized(mesh, existing);
            UnityEngine.Object.DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        static GameObject Node(Ctx ctx, string name, Transform parent, Vector3 localPosition)
        {
            var go = new GameObject(name);
            go.layer = ExhibitLighting.Layer;
            go.transform.SetParent(parent != null ? parent : ctx.Root.transform, false);
            go.transform.localPosition = localPosition;
            return go;
        }

        /// <summary>一个网格 + 一个材质的物体。网格资产名 = &lt;Site&gt;_&lt;路径&gt;。</summary>
        static GameObject Part(Ctx ctx, string name, Transform parent, MeshBuilder builder, Material material, Vector3 localPosition)
        {
            var go = Node(ctx, name, parent, localPosition);
            string meshName = ctx.Site + "_" + PathOf(ctx, go.transform).Replace("/", "_");
            go.AddComponent<MeshFilter>().sharedMesh = SaveMesh(ctx, builder.ToMesh(meshName));
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.BlendProbes;
            return go;
        }

        // 用轮廓网格投射实时阴影，细部网格只接收阴影，避免在阴影通道重画一遍窗格和线脚。
        static void AddShadowProxy(Ctx ctx, Transform group, MeshBuilder proxy, Material material)
        {
            foreach (var renderer in group.GetComponentsInChildren<MeshRenderer>(true))
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var shadow = Part(ctx, "Shadow", group, proxy, material, Vector3.zero).GetComponent<MeshRenderer>();
            shadow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            shadow.receiveShadows = false;
        }

        static string PathOf(Ctx ctx, Transform t)
        {
            var names = new List<string>();
            for (var c = t; c != null && c != ctx.Root.transform; c = c.parent) names.Insert(0, c.name);
            return string.Join("/", names.ToArray());
        }

        /// <summary>按材质分组累加静态几何，最后每个材质出一个子物体（减少绘制次数）。</summary>
        sealed class Batch
        {
            readonly Dictionary<Material, MeshBuilder> byMaterial = new Dictionary<Material, MeshBuilder>();
            readonly List<Material> order = new List<Material>();

            public void Add(Material material, MeshBuilder builder, Matrix4x4 matrix)
            {
                MeshBuilder target;
                if (!byMaterial.TryGetValue(material, out target))
                {
                    target = new MeshBuilder();
                    byMaterial[material] = target;
                    order.Add(material);
                }
                target.Add(builder, matrix);
            }

            public void Add(Material material, MeshBuilder builder, Vector3 position)
            {
                Add(material, builder, Matrix4x4.Translate(position));
            }

            /// <summary>parent 下每个材质一个子物体，名字 = parent 名 + "_" + 材质键（取材质名最后一段）。</summary>
            public void Emit(Ctx ctx, Transform parent)
            {
                foreach (var m in order)
                {
                    string key = m.name.Substring(m.name.IndexOf('_') + 1);
                    Part(ctx, parent.name + "_" + key, parent, byMaterial[m], m, Vector3.zero);
                }
            }
        }

        /// <summary>文字图集（4×4 格）里第 (col,row) 格的 UV 矩形；row 0 在图片顶部。每边内缩 1.5% 防止 mipmap 串格。</summary>
        static Rect Cell(int col, int row)
        {
            const float inset = 0.25f * 0.015f;
            return new Rect(col * 0.25f + inset, 1f - (row + 1) * 0.25f + inset, 0.25f - 2f * inset, 0.25f - 2f * inset);
        }

        /// <summary>开始一站：预览场景里建根物体（不碰当前场景）。</summary>
        static Ctx Begin(string site, out Scene scene)
        {
            var ctx = new Ctx { Site = site, Folder = Root + "/" + site };
            EnsureFolder(ctx.Folder);
            scene = EditorSceneManager.NewPreviewScene();
            ctx.Root = new GameObject(site + "Exhibit");
            SceneManager.MoveGameObjectToScene(ctx.Root, scene);
            ctx.Root.layer = ExhibitLighting.Layer;
            return ctx;
        }

        static GameObject Finish(Ctx ctx, Scene scene)
        {
            string path = ctx.Folder + "/" + ctx.Site + "Exhibit.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(ctx.Root, path);
            EditorSceneManager.ClosePreviewScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("[BuildExhibits] " + path + "：网格 " + ctx.MeshCount + " 个，材质 " + ctx.Materials.Count + " 个");
            return prefab;
        }

        static Color Hex(string hex)
        {
            Color c;
            ColorUtility.TryParseHtmlString(hex, out c);
            return c;
        }

        /// <summary>底座：深蓝倒角台 + 一圈金线（四站共用的样式）。</summary>
        static void Plinth(Ctx ctx, Batch batch, Vector2 size, Material navy, Material gold)
        {
            batch.Add(navy, ExhibitMeshKit.Box(new Vector3(size.x, 0.035f, size.y), 0.006f), new Vector3(0f, -0.035f, 0f));
            batch.Add(gold, ExhibitMeshKit.Box(new Vector3(size.x + 0.003f, 0.005f, size.y + 0.003f), 0f), new Vector3(0f, -0.022f, 0f));
        }

        static Vector2[] Ellipse(float radius, float height, int steps, float bottomRadius = 0f, float topRadius = 0f)
        {
            var p = new Vector2[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float a = -Mathf.PI / 2f + Mathf.PI * i / steps;
                float r = Mathf.Cos(a) * radius;
                if (i == 0) r = bottomRadius;
                if (i == steps) r = topRadius;
                p[i] = new Vector2(Mathf.Max(r, 0f), (Mathf.Sin(a) + 1f) / 2f * height);
            }
            return p;
        }
    }
}
