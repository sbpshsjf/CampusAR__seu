#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Vuforia;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 6：识别成功反馈 + 地标标题牌。菜单 SRTP/内容/套用地标标题牌与识别反馈（任务 6）。
    ///
    /// 资源（Assets/Tour/Landmarks、Assets/Tour/Effects）：
    /// - TourLandmarkCatalog.asset：按下面 Texts 表写入的标题牌文字；
    /// - TitleCard.prefab（底板 + 标题 + 正文）和 4 个地标的变体 TitleCard_*.prefab；
    /// - TourTargetFound.prefab：金色四角框 + Cartoon FX「CFXR3 Hit Light B (Air)」的复制品
    ///   （去掉点光源和 CFXR_Effect 脚本；材质另存一份，关掉软粒子、HDR 增亮和抖动阴影，颜色改成金色）。原包一个文件都不改。
    /// 场景（只动 15 个启用的 ImageTarget，7 个停用的重复目标保持原样）：
    /// - 停用 3D 长文本（Gate、Hall、Mei、Qian），不删除；
    /// - 加标题牌（预制体实例）和停用的特效子物体，在目标上加 TargetFoundFeedback；
    /// - ImageTargetBehaviour、DefaultObserverEventHandler 和其他既有组件一律不碰。
    /// 可以重复执行（有则更新、无则创建），场景部分是一个 Undo 步骤；场景只标记为已修改，不自动保存。
    /// </summary>
    public static class ApplyLandmarkContent
    {
        const string UndoName = "Apply Landmark Content";
        public const string Root = "Assets/Tour/Landmarks";
        public const string CatalogPath = Root + "/TourLandmarkCatalog.asset";
        public const string CardSpritePath = Root + "/Sprites/tour_card_glass.png";
        public const string FrameSpritePath = Root + "/Sprites/tour_target_frame.png";
        public const string BaseCardPath = Root + "/TitleCard.prefab";
        public const string EffectRoot = "Assets/Tour/Effects";
        public const string EffectPath = EffectRoot + "/TourTargetFound.prefab";
        const string CfxrSourcePath = "Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/Light/CFXR3 Hit Light B (Air).prefab";

        public const string CardObjectName = "LandmarkTitleCard";
        public const string EffectObjectName = "TargetFoundFX";
        /// <summary>原来的 3D 长文本对象名（任务 6 停用）。</summary>
        public static readonly string[] LongTextNames = { "Gate", "Hall", "Mei", "Qian" };

        public sealed class LandmarkText
        {
            public readonly string LocationId, Suffix, Name, Era, Intro;
            public LandmarkText(string locationId, string suffix, string name, string era, string intro)
            { LocationId = locationId; Suffix = suffix; Name = name; Era = era; Intro = intro; }
        }

        /// <summary>
        /// 标题牌文字，2026-10-03 用户确认。全部摘自任务 5 确认的讲解稿（TourNarrationScripts），没有新增史实。
        /// 简介里的换行是为了断行好看（标题牌每行约 13 个字），显示时不额外加段距。
        /// </summary>
        public static readonly LandmarkText[] Texts =
        {
            new LandmarkText("seu_door_01", "Door", "四牌楼大门", "始建于1933年", "杨廷宝设计，\n国立中央大学时期标志性建筑"),
            new LandmarkText("seu_dlt_01", "Hall", "大礼堂", "1931年竣工", "正八边形主体配铜质穹窿顶，\n东大的精神象征"),
            new LandmarkText("seu_mei_01", "Mei", "梅庵", "1914年始建，1933年改建", "著名红色旧址，\n梅庵琴派发源地"),
            new LandmarkText("seu_qian_01", "Qian", "前工院", "1929年始建，1987年原地重建", "东大工科教育传承的重要地标"),
        };
        public const string DetailHint = "完整介绍：菜单「详情」";

        // 标题牌版式（设计单位：2 m 外的 1 mm，与 Canvas 相同）。3D 的 TextMeshPro 字号是 Canvas 同号字的 10 倍。
        public const float CardWidth = 492f;      // 2 m 处约 14.0° 宽（路线要求 10°～15°）；最长的一行「1929年始建，1987年原地重建」排版宽 430
        const float CardPadding = 28f;
        const float TitleBodyGap = 6f;
        const float TitleSize = 64f;              // 大标题（视觉规范的 displaySize）
        const float BodySize = 32f;               // 正文下限
        const float TmpScale3D = 10f;
        const float TextLift = 30f;               // 文字比底板靠近相机，透明排序时保证画在底板之后
        const float CardSpritePixelsPerUnit = 2f; // 192 px 贴图、圆角 48 px → 设计单位里圆角 24，与界面面板一致
        const float FrameSpritePixelsPerUnit = 900f; // 四角框每个角 128 px → 目标本地 0.142（图片宽 1）

        [MenuItem("SRTP/内容/套用地标标题牌与识别反馈（任务 6）")]
        public static void ApplyMenu()
        {
            Debug.Log("[ApplyLandmarkContent]\n" + Apply());
        }

        public static string Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Play Mode 下不执行：改动不会保存。";
            var log = new StringBuilder();
            var theme = ApplyTourTheme.EnsureAssets(log);
            var catalog = EnsureCatalog();
            ImportSprite(CardSpritePath, new Vector4(64, 64, 64, 64), CardSpritePixelsPerUnit);
            ImportSprite(FrameSpritePath, new Vector4(128, 128, 128, 128), FrameSpritePixelsPerUnit);
            var effectPrefab = EnsureEffectPrefab(log);
            var cards = EnsureCardPrefabs(theme, catalog, log);
            if (effectPrefab == null || cards.Count != Texts.Length) return log.Append("资源没有准备好，场景未改动。").ToString();

            Undo.SetCurrentGroupName(UndoName);
            int group = Undo.GetCurrentGroup();
            int targets = 0, hidden = 0, cardsAdded = 0, effectsAdded = 0, feedbackAdded = 0;
            var skipped = new List<string>();
            foreach (var image in UnityEngine.Object.FindObjectsOfType<ImageTargetBehaviour>(true)
                         .Where(o => o.isActiveAndEnabled && !string.IsNullOrEmpty(o.TargetName))
                         .OrderBy(o => o.TargetName, StringComparer.Ordinal))
            {
                var landmark = TourLandmarkRules.ForTarget(image.TargetName);
                GameObject cardPrefab;
                if (landmark == null || !cards.TryGetValue(landmark.LocationId, out cardPrefab))
                {
                    skipped.Add(image.TargetName);
                    continue;
                }
                targets++;
                var target = image.transform;
                Vector2 size = image.GetSize();

                // 1. 停用原来的 3D 长文本（不删除）
                foreach (Transform child in target)
                {
                    if (!LongTextNames.Contains(child.name) || child.GetComponent<TMP_Text>() == null || !child.gameObject.activeSelf) continue;
                    Undo.RecordObject(child.gameObject, UndoName);
                    child.gameObject.SetActive(false);
                    hidden++;
                }

                // 2. 标题牌：预制体实例。编辑器里先摆在目标上沿上方、正对目标的法线方向，运行时由 LandmarkTitleCard 每帧重新摆放。
                var card = target.Cast<Transform>().FirstOrDefault(t => t.name == CardObjectName);
                if (card != null && PrefabUtility.GetCorrespondingObjectFromSource(card.gameObject) != cardPrefab)
                {
                    Undo.DestroyObjectImmediate(card.gameObject); // 换了地标或预制体：重建（只会是本工具建的对象）
                    card = null;
                }
                if (card == null)
                {
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(cardPrefab, target.gameObject.scene);
                    Undo.RegisterCreatedObjectUndo(instance, UndoName);
                    Undo.SetTransformParent(instance.transform, target, UndoName);
                    instance.name = CardObjectName;
                    card = instance.transform;
                    cardsAdded++;
                }
                Undo.RecordObject(card, UndoName);
                card.localPosition = new Vector3(0f, 0.02f, size.y * 0.5f + 0.25f);
                card.localRotation = Quaternion.Euler(90f, 0f, 0f); // 文字正面朝 +Y（相机一侧），上方朝 +Z（图片上方）
                card.localScale = Vector3.one * (0.6f / CardWidth); // 编辑器里约 0.6 倍图片宽，只为在场景视图里看得见
                card.gameObject.layer = target.gameObject.layer;

                // 3. 识别特效：停用的预制体实例
                var fx = target.Cast<Transform>().FirstOrDefault(t => t.name == EffectObjectName);
                if (fx == null)
                {
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(effectPrefab, target.gameObject.scene);
                    Undo.RegisterCreatedObjectUndo(instance, UndoName);
                    Undo.SetTransformParent(instance.transform, target, UndoName);
                    instance.name = EffectObjectName;
                    fx = instance.transform;
                    effectsAdded++;
                }
                Undo.RecordObject(fx, UndoName);
                fx.localPosition = Vector3.zero;
                fx.localRotation = Quaternion.identity;
                fx.localScale = Vector3.one;
                if (fx.gameObject.activeSelf)
                {
                    Undo.RecordObject(fx.gameObject, UndoName);
                    fx.gameObject.SetActive(false);
                }

                // 4. 识别反馈组件：挂在目标上，与既有组件并列，不改它们
                var feedback = target.GetComponent<TargetFoundFeedback>();
                if (feedback == null)
                {
                    feedback = Undo.AddComponent<TargetFoundFeedback>(target.gameObject);
                    feedbackAdded++;
                }
                Undo.RecordObject(feedback, UndoName);
                feedback.theme = theme;
                feedback.effect = fx.GetComponent<TargetFoundEffect>();
            }
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());

            log.AppendLine("启用的目标 " + targets + " 个：停用 3D 长文本 " + hidden + " 个，新建标题牌 " + cardsAdded + " 个、特效 " + effectsAdded + " 个、TargetFoundFeedback " + feedbackAdded + " 个。");
            if (skipped.Count > 0) log.AppendLine("WARN 不属于任何地标、未处理的目标：" + string.Join("、", skipped));
            return log.ToString();
        }

        // ---------------------------------------------------------------- 文字目录

        public static TourLandmarkCatalog EnsureCatalog()
        {
            Directory.CreateDirectory(Root);
            var catalog = AssetDatabase.LoadAssetAtPath<TourLandmarkCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<TourLandmarkCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            var entries = Texts.Select(t => new TourLandmarkCatalog.Entry { locationId = t.LocationId, landmarkName = t.Name, era = t.Era, intro = t.Intro }).ToArray();
            bool same = catalog.detailHint == DetailHint && catalog.entries != null && catalog.entries.Length == entries.Length
                && catalog.entries.Zip(entries, (a, b) => a != null && a.locationId == b.locationId && a.landmarkName == b.landmarkName && a.era == b.era && a.intro == b.intro).All(x => x);
            if (!same)
            {
                catalog.detailHint = DetailHint;
                catalog.entries = entries;
                EditorUtility.SetDirty(catalog);
                AssetDatabase.SaveAssets();
            }
            return catalog;
        }

        /// <summary>标题牌正文：金色年代 / 一句话简介 / 灰色提示。简介里的换行用 \v（只换行、不加段距）。</summary>
        public static string BodyText(LandmarkText text, UITheme theme)
        {
            return "<color=#" + ColorUtility.ToHtmlStringRGB(theme.accentColor) + ">" + text.Era + "</color>\n"
                + text.Intro.Replace("\n", "\v") + "\n"
                + "<color=#" + ColorUtility.ToHtmlStringRGB(theme.secondaryTextColor) + ">" + DetailHint + "</color>";
        }

        // ---------------------------------------------------------------- 标题牌预制体

        static Dictionary<string, GameObject> EnsureCardPrefabs(UITheme theme, TourLandmarkCatalog catalog, StringBuilder log)
        {
            var result = new Dictionary<string, GameObject>();
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(CardSpritePath);
            if (sprite == null || theme.bodyFont == null) { log.AppendLine("FAIL 缺少标题牌贴图或字体"); return result; }

            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                BuildCardPrefabs(theme, sprite, preview, result, log);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
            return result;
        }

        static void BuildCardPrefabs(UITheme theme, Sprite sprite, UnityEngine.SceneManagement.Scene preview, Dictionary<string, GameObject> result, StringBuilder log)
        {
            // 基础预制体：版式和组件。各地标的变体只覆盖文字和高度。
            bool baseExists = File.Exists(BaseCardPath);
            var root = baseExists ? PrefabUtility.LoadPrefabContents(BaseCardPath) : NewObject(CardObjectName, preview);
            try
            {
                BuildCard(root, theme, sprite, "地标名", "<color=#D9A441>年代</color>\n一句话简介\n" + DetailHint);
                PrefabUtility.SaveAsPrefabAsset(root, BaseCardPath);
            }
            finally
            {
                if (baseExists) PrefabUtility.UnloadPrefabContents(root);
                else UnityEngine.Object.DestroyImmediate(root);
            }
            var basePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BaseCardPath);

            foreach (var text in Texts)
            {
                string path = Root + "/TitleCard_" + text.Suffix + ".prefab";
                bool exists = File.Exists(path);
                var variant = exists ? PrefabUtility.LoadPrefabContents(path) : (GameObject)PrefabUtility.InstantiatePrefab(basePrefab, preview);
                try
                {
                    var card = variant.GetComponent<LandmarkTitleCard>();
                    card.titleText.text = text.Name;
                    card.bodyText.text = BodyText(text, theme);
                    Layout(card);
                    variant.name = CardObjectName;
                    PrefabUtility.SaveAsPrefabAsset(variant, path); // 基础预制体的实例另存 = 变体
                }
                finally
                {
                    if (exists) PrefabUtility.UnloadPrefabContents(variant);
                    else UnityEngine.Object.DestroyImmediate(variant);
                }
                result[text.LocationId] = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var saved = result[text.LocationId].GetComponent<LandmarkTitleCard>();
                log.AppendLine("标题牌 " + text.Name + "：" + saved.size.x.ToString("0") + "×" + saved.size.y.ToString("0") + "（2 m 处 "
                    + (2f * Mathf.Atan(saved.size.x * 0.5f / 2000f) * Mathf.Rad2Deg).ToString("0.0") + "°×" + (2f * Mathf.Atan(saved.size.y * 0.5f / 2000f) * Mathf.Rad2Deg).ToString("0.0") + "°）");
            }
        }

        static void BuildCard(GameObject root, UITheme theme, Sprite sprite, string title, string body)
        {
            root.name = CardObjectName;
            var card = Component<LandmarkTitleCard>(root);

            var plateObject = Child(root.transform, "Plate");
            var plate = Component<SpriteRenderer>(plateObject.gameObject);
            plate.sprite = sprite;
            plate.drawMode = SpriteDrawMode.Sliced;
            plate.color = Color.white; // 深蓝 85% 和金色细边画在贴图里
            plate.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            plate.receiveShadows = false;
            plateObject.localPosition = Vector3.zero;
            plateObject.localRotation = Quaternion.identity;
            plateObject.localScale = Vector3.one;

            var titleText = Text3D(root.transform, "Title", theme.titleFont != null ? theme.titleFont : theme.bodyFont, TitleSize, theme.textColor);
            titleText.text = title;
            titleText.enableWordWrapping = false;
            var bodyText = Text3D(root.transform, "Body", theme.bodyFont, BodySize, theme.textColor);
            bodyText.text = body;
            bodyText.enableWordWrapping = true;
            bodyText.lineSpacing = 0f;
            bodyText.paragraphSpacing = 30f; // 单位是 em 的 1/100：年代、简介、提示三段之间约 10 设计单位

            card.plate = plate;
            card.titleText = titleText;
            card.bodyText = bodyText;
            Layout(card);
        }

        static TMP_Text Text3D(Transform parent, string name, TMP_FontAsset font, float size, Color color)
        {
            var text = Component<TextMeshPro>(Child(parent, name).gameObject);
            var go = text.rectTransform; // 加 TextMeshPro 时 Transform 会被换成 RectTransform，原来的引用失效
            if (text.font != font) text.font = font;
            text.fontSize = size * TmpScale3D;
            text.enableAutoSizing = false;
            text.color = color;
            text.alignment = TextAlignmentOptions.Top;
            text.overflowMode = TextOverflowModes.Overflow;
            text.richText = true;
            text.margin = Vector4.zero;
            var renderer = text.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            go.localRotation = Quaternion.identity;
            go.localScale = Vector3.one;
            return text;
        }

        /// <summary>按文字的实际排版高度定底板高度：上下留白 28，标题和正文之间 6。</summary>
        static void Layout(LandmarkTitleCard card)
        {
            float inner = CardWidth - 2f * CardPadding;
            float titleHeight = card.titleText.GetPreferredValues(card.titleText.text, inner, 0f).y;
            float bodyHeight = card.bodyText.GetPreferredValues(card.bodyText.text, inner, 0f).y;
            float height = Mathf.Ceil(CardPadding * 2f + titleHeight + TitleBodyGap + bodyHeight);
            card.size = new Vector2(CardWidth, height);
            card.plate.size = card.size;

            var title = card.titleText.rectTransform;
            title.sizeDelta = new Vector2(inner, titleHeight);
            title.localPosition = new Vector3(0f, height * 0.5f - CardPadding - titleHeight * 0.5f, -TextLift);
            var body = card.bodyText.rectTransform;
            body.sizeDelta = new Vector2(inner, bodyHeight);
            body.localPosition = new Vector3(0f, -height * 0.5f + CardPadding + bodyHeight * 0.5f, -TextLift);
        }

        static T Component<T>(GameObject go) where T : Component
        {
            var existing = go.GetComponent<T>(); // 编辑器里缺组件时返回"假 null"，不能用 ?? 判断
            return existing != null ? existing : go.AddComponent<T>();
        }

        /// <summary>在预览场景里新建物体：生成预制体时不碰当前场景。</summary>
        static GameObject NewObject(string name, UnityEngine.SceneManagement.Scene scene)
        {
            var go = new GameObject(name);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
            return go;
        }

        static Transform Child(Transform parent, string name)
        {
            var existing = parent.Cast<Transform>().FirstOrDefault(t => t.name == name);
            if (existing != null) return existing;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        // ---------------------------------------------------------------- 识别特效预制体

        static GameObject EnsureEffectPrefab(StringBuilder log)
        {
            Directory.CreateDirectory(EffectRoot + "/Materials");
            var frameSprite = AssetDatabase.LoadAssetAtPath<Sprite>(FrameSpritePath);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(CfxrSourcePath);
            if (frameSprite == null || source == null)
            {
                log.AppendLine("FAIL 缺少四角框贴图或 Cartoon FX 源预制体：" + CfxrSourcePath);
                return null;
            }

            bool exists = File.Exists(EffectPath);
            var preview = EditorSceneManager.NewPreviewScene();
            var root = exists ? PrefabUtility.LoadPrefabContents(EffectPath) : NewObject(EffectObjectName, preview);
            try
            {
                root.name = EffectObjectName;
                var effect = Component<TargetFoundEffect>(root);

                // 四角框：躺在图片平面上（本地 XZ），正面朝 +Y（朝向相机）
                var frameObject = Child(root.transform, "Frame");
                var frame = Component<SpriteRenderer>(frameObject.gameObject);
                frame.sprite = frameSprite;
                frame.drawMode = SpriteDrawMode.Sliced;
                frame.size = new Vector2(1.1f, 0.85f);
                frame.color = Color.white; // 金色和深蓝描边画在贴图里
                frame.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                frame.receiveShadows = false;
                frameObject.localPosition = new Vector3(0f, 0.004f, 0f);
                frameObject.localRotation = Quaternion.Euler(90f, 0f, 0f);
                frameObject.localScale = Vector3.one;

                // 光环和星光：每次从原包重新复制，保证与原包一致后再改
                var old = root.transform.Find("Burst");
                if (old != null) UnityEngine.Object.DestroyImmediate(old.gameObject);
                var burst = (GameObject)PrefabUtility.InstantiatePrefab(source, root.scene);
                PrefabUtility.UnpackPrefabInstance(burst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                burst.name = "Burst";
                burst.transform.SetParent(root.transform, false);
                burst.transform.localPosition = new Vector3(0f, 0.01f, 0f);
                burst.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // 粒子的本地 XY 平面 = 图片平面
                burst.transform.localScale = Vector3.one * 0.65f; // 外圈光环约为图片宽的 0.98，留在四角框里
                int lights = 0, scripts = 0, systems = 0, maxParticles = 0;
                foreach (var light in burst.GetComponentsInChildren<Light>(true).ToArray())
                {
                    UnityEngine.Object.DestroyImmediate(light.gameObject == burst ? (UnityEngine.Object)light : light.gameObject);
                    lights++;
                }
                foreach (var behaviour in burst.GetComponentsInChildren<MonoBehaviour>(true).Where(b => b != null && b.GetType().FullName == "CartoonFX.CFXR_Effect").ToArray())
                {
                    UnityEngine.Object.DestroyImmediate(behaviour);
                    scripts++;
                }
                var gold = new Color32(0xF0, 0xBF, 0x5E, 255);
                foreach (var system in burst.GetComponentsInChildren<ParticleSystem>(true))
                {
                    systems++;
                    var main = system.main;
                    main.playOnAwake = false;
                    main.loop = false;
                    main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                    main.simulationSpace = ParticleSystemSimulationSpace.Local;
                    main.startColor = new ParticleSystem.MinMaxGradient(gold);
                    maxParticles += main.maxParticles;
                    var renderer = system.GetComponent<ParticleSystemRenderer>();
                    if (renderer == null) continue;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    renderer.sharedMaterials = renderer.sharedMaterials.Select(CopyMaterial).ToArray();
                }

                effect.frame = frame;
                effect.burst = burst.GetComponent<ParticleSystem>();
                PrefabUtility.SaveAsPrefabAsset(root, EffectPath);
                log.AppendLine("识别特效：" + EffectPath + "（粒子系统 " + systems + " 个，粒子上限合计 " + maxParticles + "；去掉点光源 " + lights + " 个、CFXR_Effect " + scripts + " 个）");
            }
            finally
            {
                if (exists) PrefabUtility.UnloadPrefabContents(root);
                else UnityEngine.Object.DestroyImmediate(root);
                EditorSceneManager.ClosePreviewScene(preview);
            }
            return AssetDatabase.LoadAssetAtPath<GameObject>(EffectPath);
        }

        /// <summary>材质另存一份：关掉软粒子（不依赖深度图）、HDR 增亮（没有 Bloom，增亮只会发白）和抖动阴影。</summary>
        static Material CopyMaterial(Material source)
        {
            if (source == null) return null;
            if (AssetDatabase.GetAssetPath(source).StartsWith(EffectRoot + "/")) return source;
            string path = EffectRoot + "/Materials/" + source.name + " (Tour).mat";
            var copy = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (copy == null)
            {
                copy = new Material(source);
                AssetDatabase.CreateAsset(copy, path);
            }
            else copy.CopyPropertiesFromMaterial(source);
            copy.name = source.name + " (Tour)";
            if (copy.HasProperty("_UseSP")) copy.SetFloat("_UseSP", 0f);
            copy.DisableKeyword("_FADING_ON");
            if (copy.HasProperty("_HdrMultiply")) copy.SetFloat("_HdrMultiply", 0f);
            copy.DisableKeyword("_CFXR_HDR_BOOST");
            if (copy.HasProperty("_CFXR_DITHERED_SHADOWS")) copy.SetFloat("_CFXR_DITHERED_SHADOWS", 0f);
            copy.DisableKeyword("_CFXR_DITHERED_SHADOWS_ON");
            copy.DisableKeyword("_CFXR_DITHERED_SHADOWS_CUSTOMTEXTURE");
            copy.EnableKeyword("_CFXR_DITHERED_SHADOWS_OFF");
            EditorUtility.SetDirty(copy);
            return copy;
        }

        static void ImportSprite(string path, Vector4 border, float pixelsPerUnit)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) return;
            }
            bool changed = false;
            if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; changed = true; }
            if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; changed = true; }
            if (importer.spriteBorder != border) { importer.spriteBorder = border; changed = true; }
            if (!Mathf.Approximately(importer.spritePixelsPerUnit, pixelsPerUnit)) { importer.spritePixelsPerUnit = pixelsPerUnit; changed = true; }
            if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; changed = true; }
            if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; changed = true; } // 3D 里远近都有，开 mipmap 减少闪烁
            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; changed = true; }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; changed = true; }
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            if (settings.spriteMeshType != SpriteMeshType.FullRect) { settings.spriteMeshType = SpriteMeshType.FullRect; importer.SetTextureSettings(settings); changed = true; } // 9-slice 需要 FullRect
            if (changed) importer.SaveAndReimport();
        }
    }
}
#endif
