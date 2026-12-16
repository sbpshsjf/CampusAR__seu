#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using Vuforia;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 7：数字人导游。菜单 SRTP/内容/套用数字人导游（任务 7）。
    ///
    /// 资源（Assets/Tour/Avatar）：
    /// - 兼容旧版 Character1 的控制器使用 Supercyan 随包提供的 Humanoid 动作。
    /// - TourGuide.controller：FreeAnimations.controller 的复制品（原文件不改）。原有参数、状态、转换全部保留
    ///   （GuideAvatarController 依赖 Grounded、MoveSpeed、Wave、Pickup、Win 和状态名 Movement）；
    ///   新增参数 Talk、Point、PointMirror、IdleVariant；Movement 混合树中的 Idle 子树使用公共依赖包自带的待机动作；
    ///   第 1 层加 Point（指向地标，可镜像）和 Talk（循环讲解手势）；第 1 层开 IK Pass（看向用户）；默认状态 Midair → Movement，Grounded 默认 true；
    /// - AvatarRig.prefab：Character1（Assets/Character1.prefab 的实例，换成 TourGuide.controller、加 TourGuideAvatar、关阴影）
    ///   + 字幕气泡（AvatarSpeechBubble：底板 + 尖角 + TextMeshPro 3D，不用 Canvas）。
    /// 场景（一个 Undo 步骤；只标记为已修改，不自动保存）：
    /// - 场景根新增 AvatarPresenter（含 AvatarRig 预制体实例）；
    /// - 15 个启用的 ImageTarget 各加一个空的 AvatarAnchor 子物体；
    /// - 停用全部 Character1（启用目标下 15 个 + 停用的重复目标下 7 个），不删除。
    /// ImageTargetBehaviour、DefaultObserverEventHandler 和其他既有组件一律不碰。可以重复执行。
    /// </summary>
    public static class ApplyTourGuideAvatar
    {
        const string UndoName = "Apply Tour Guide Avatar";
        public const string Root = "Assets/Tour/Avatar";
        public const string ControllerPath = Root + "/TourGuide.controller";
        public const string SourceControllerPath = "Assets/Supercyan Character Pack Free Sample/AnimatorControllers/FreeAnimations.controller";
        public const string RigPrefabPath = Root + "/AvatarRig.prefab";
        public const string TailSpritePath = Root + "/Sprites/tour_bubble_tail.png";
        public const string CharacterPrefabPath = "Assets/Character1.prefab";
        public const string PresenterName = "AvatarPresenter";
        public const string CharacterName = "Character1";
        public const string BubbleName = "SpeechBubble";

        const string AnimationRoot = "Assets/Supercyan Character Pack Free Sample/Animations/";
        public const string IdlePath = AnimationRoot + "common_people@idle.FBX";
        public const string PointingPath = AnimationRoot + "common_people@pickup.FBX";
        public static readonly string[] LegacyIdleClipNames = { "idle", "idle", "idle" };

        // 气泡版式（设计单位：2 m 外的 1 mm，与 Canvas、标题牌相同）。3D 的 TextMeshPro 字号是 Canvas 同号字的 10 倍。
        const float BubbleFontSize = 32f;
        const float TmpScale3D = 10f;

        [MenuItem("SRTP/内容/套用数字人导游（任务 7）")]
        public static void ApplyMenu()
        {
            Debug.Log("[ApplyTourGuideAvatar]\n" + Apply());
        }

        public static string Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Play Mode 下不执行：改动不会保存。";
            var log = new StringBuilder();
            var theme = ApplyTourTheme.EnsureAssets(log);
            var controller = EnsureController(log);
            ImportTailSprite();
            float modelHeight;
            var rigPrefab = EnsureRigPrefab(theme, controller, log, out modelHeight);
            if (controller == null || rigPrefab == null) return log.Append("资源没有准备好，场景未改动。").ToString();
            ApplyScene(rigPrefab, modelHeight, log);
            return log.ToString();
        }

        public static AnimationClip LoadClip(string path)
        {
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal));
        }

        // ---------------------------------------------------------------- 控制器

        public static AnimatorController EnsureController(StringBuilder log)
        {
            var idleClip = LoadClip(IdlePath);
            var pointClip = LoadClip(PointingPath);
            if (idleClip == null || pointClip == null)
            {
                log.AppendLine("请先导入 Supercyan Character Pack Free Sample。");
                return null;
            }

            Directory.CreateDirectory(Root);
            if (!File.Exists(ControllerPath))
            {
                if (!AssetDatabase.CopyAsset(SourceControllerPath, ControllerPath)) { log.AppendLine("FAIL 复制控制器失败"); return null; }
                log.AppendLine("复制 " + SourceControllerPath + " → " + ControllerPath);
            }
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null) { log.AppendLine("FAIL 读不到 " + ControllerPath); return null; }

            // 参数：原有的全部保留，新增 4 个；Grounded 默认 true（数字人一直站在地上）。
            AddParameter(controller, TourGuideAvatar.TalkParam, AnimatorControllerParameterType.Bool);
            AddParameter(controller, TourGuideAvatar.PointParam, AnimatorControllerParameterType.Trigger);
            AddParameter(controller, TourGuideAvatar.PointMirrorParam, AnimatorControllerParameterType.Bool);
            AddParameter(controller, TourGuideAvatar.IdleVariantParam, AnimatorControllerParameterType.Float);
            var parameters = controller.parameters;
            foreach (var p in parameters) if (p.name == "Grounded") p.defaultBool = true;
            controller.parameters = parameters;

            // 第 0 层：默认状态改为 Movement；混合树里的 idle 换成 Idle 子混合树。
            var layers = controller.layers;
            var baseMachine = layers[0].stateMachine;
            var movement = baseMachine.states.Select(s => s.state).FirstOrDefault(s => s.name == TourGuideAvatar.IdleStateName);
            if (movement == null) { log.AppendLine("FAIL 控制器里没有 Movement 状态"); return null; }
            baseMachine.defaultState = movement;
            var tree = movement.motion as BlendTree;
            if (tree == null) { log.AppendLine("FAIL Movement 不是混合树"); return null; }
            var children = tree.children;
            int idleIndex = Array.FindIndex(children, c => Mathf.Abs(c.threshold) < 1e-4f);
            if (idleIndex < 0) { log.AppendLine("FAIL Movement 混合树里没有阈值 0 的 idle"); return null; }
            var idleTree = children[idleIndex].motion as BlendTree;
            if (idleTree == null)
            {
                idleTree = new BlendTree { name = "Idle", hideFlags = HideFlags.HideInHierarchy };
                AssetDatabase.AddObjectToAsset(idleTree, controller);
            }
            idleTree.blendType = BlendTreeType.Simple1D;
            idleTree.blendParameter = TourGuideAvatar.IdleVariantParam;
            idleTree.useAutomaticThresholds = false;
            var idleChildren = new ChildMotion[LegacyIdleClipNames.Length];
            for (int i = 0; i < idleChildren.Length; i++) idleChildren[i] = new ChildMotion { motion = idleClip, threshold = i, timeScale = 1f };
            idleTree.children = idleChildren;
            children[idleIndex].motion = idleTree;
            tree.children = children;

            // 第 1 层（Animations）：Point、Talk。
            var gesture = layers[1].stateMachine;
            var empty = gesture.states.Select(s => s.state).FirstOrDefault(s => s.name == TourGuideAvatar.EmptyStateName);
            if (empty == null) { log.AppendLine("FAIL 第 1 层没有 Empty 状态"); return null; }
            var point = State(gesture, TourGuideAvatar.PointStateName, pointClip, new Vector3(240f, 60f, 0f));
            point.speed = 1.2f;
            point.mirrorParameterActive = true;
            point.mirrorParameter = TourGuideAvatar.PointMirrorParam;
            point.writeDefaultValues = true;
            var talk = State(gesture, TourGuideAvatar.TalkStateName, idleClip, new Vector3(-220f, 60f, 0f));
            talk.writeDefaultValues = true;

            // 转换：任何状态 → Point（讲解开始）；Point 播完 → Talk（还在讲）或 Empty；Empty ↔ Talk 由 Talk 开关。
            foreach (var t in gesture.anyStateTransitions.Where(t => t.destinationState == point).ToArray()) gesture.RemoveAnyStateTransition(t);
            var toPoint = gesture.AddAnyStateTransition(point);
            Configure(toPoint, false, 0f, 0.2f);
            toPoint.canTransitionToSelf = false;
            toPoint.AddCondition(AnimatorConditionMode.If, 0f, TourGuideAvatar.PointParam);

            foreach (var t in point.transitions.ToArray()) point.RemoveTransition(t);
            var pointToTalk = point.AddTransition(talk);
            Configure(pointToTalk, true, 0.85f, 0.35f);
            pointToTalk.AddCondition(AnimatorConditionMode.If, 0f, TourGuideAvatar.TalkParam);
            var pointToEmpty = point.AddTransition(empty);
            Configure(pointToEmpty, true, 0.9f, 0.3f);
            pointToEmpty.AddCondition(AnimatorConditionMode.IfNot, 0f, TourGuideAvatar.TalkParam);

            foreach (var t in empty.transitions.Where(t => t.destinationState == talk).ToArray()) empty.RemoveTransition(t);
            var emptyToTalk = empty.AddTransition(talk);
            Configure(emptyToTalk, false, 0f, 0.35f);
            emptyToTalk.AddCondition(AnimatorConditionMode.If, 0f, TourGuideAvatar.TalkParam);

            foreach (var t in talk.transitions.ToArray()) talk.RemoveTransition(t);
            var talkToEmpty = talk.AddTransition(empty);
            Configure(talkToEmpty, false, 0f, 0.35f);
            talkToEmpty.AddCondition(AnimatorConditionMode.IfNot, 0f, TourGuideAvatar.TalkParam);

            // 看向用户：只在最上面的手势层开 IK Pass（TourGuideAvatar 在这一层设置注视；第 1 层没有手势时是空状态，
            // 注视照样作用在第 0 层的待机动作上）。两层都开会把注视叠加两次，实际权重就不是 0.6 了。
            layers[0].iKPass = false;
            layers[1].iKPass = true;
            controller.layers = layers;

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            log.AppendLine("控制器 " + ControllerPath + "：参数 " + string.Join("、", controller.parameters.Select(p => p.name + "(" + p.type + ")"))
                + "；第 1 层状态 " + string.Join("、", controller.layers[1].stateMachine.states.Select(s => s.state.name)));
            return controller;
        }

        static void AddParameter(AnimatorController controller, string name, AnimatorControllerParameterType type)
        {
            var existing = controller.parameters.FirstOrDefault(p => p.name == name);
            if (existing != null && existing.type == type) return;
            if (existing != null) controller.RemoveParameter(existing);
            controller.AddParameter(name, type);
        }

        static AnimatorState State(AnimatorStateMachine machine, string name, Motion motion, Vector3 position)
        {
            var state = machine.states.Select(s => s.state).FirstOrDefault(s => s.name == name);
            if (state == null) state = machine.AddState(name, position);
            state.motion = motion;
            return state;
        }

        static void Configure(AnimatorStateTransition t, bool hasExitTime, float exitTime, float duration)
        {
            t.hasExitTime = hasExitTime;
            t.exitTime = exitTime;
            t.hasFixedDuration = true;
            t.duration = duration;
            t.offset = 0f;
            t.interruptionSource = TransitionInterruptionSource.None;
        }

        // ---------------------------------------------------------------- 气泡贴图

        static void ImportTailSprite()
        {
            var importer = AssetImporter.GetAtPath(TailSpritePath) as TextureImporter;
            if (importer == null) return;
            bool changed = importer.textureType != TextureImporterType.Sprite || Math.Abs(importer.spritePixelsPerUnit - 2f) > 1e-4f || importer.mipmapEnabled || !importer.alphaIsTransparency;
            if (!changed) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 2f; // 与标题牌底板相同：2 px = 1 设计单位
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
        }

        // ---------------------------------------------------------------- 预制体

        static GameObject EnsureRigPrefab(UITheme theme, AnimatorController controller, StringBuilder log, out float modelHeight)
        {
            modelHeight = 0f;
            var character = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPrefabPath);
            var plateSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ApplyLandmarkContent.CardSpritePath);
            var tailSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TailSpritePath);
            if (character == null || plateSprite == null || tailSprite == null || theme == null || theme.bodyFont == null || controller == null)
            {
                log.AppendLine("FAIL 缺少 Character1 预制体、气泡贴图或字体");
                return null;
            }

            var preview = EditorSceneManager.NewPreviewScene();
            bool exists = File.Exists(RigPrefabPath);
            GameObject root = null;
            try
            {
                root = exists ? PrefabUtility.LoadPrefabContents(RigPrefabPath) : NewObject(AvatarPresenter.RigName, preview);
                root.name = AvatarPresenter.RigName;

                // 数字人：Character1 预制体的实例（外观与原来一致，不背书包）
                var body = root.transform.Find(CharacterName);
                if (body != null && PrefabUtility.GetCorrespondingObjectFromSource(body.gameObject) != character)
                {
                    UnityEngine.Object.DestroyImmediate(body.gameObject);
                    body = null;
                }
                if (body == null)
                {
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(character, root.scene);
                    instance.transform.SetParent(root.transform, false);
                    instance.name = CharacterName;
                    body = instance.transform;
                }
                body.SetSiblingIndex(0);
                body.localPosition = Vector3.zero;
                body.localRotation = Quaternion.identity;
                body.localScale = Vector3.one;
                var animator = body.GetComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms; // 隐藏时（渲染器关着）不写骨骼
                animator.updateMode = AnimatorUpdateMode.Normal;
                var guide = Component<TourGuideAvatar>(body.gameObject);
                guide.idleVariantCount = LegacyIdleClipNames.Length;
                foreach (var r in body.GetComponentsInChildren<Renderer>(true))
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; // 路线第 2.7 节：不新增实时阴影
                    r.receiveShadows = false;
                }

                // 站立高度：绑定姿势下蒙皮网格的包围盒（脚底在原点附近）。
                var renderers = body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var bounds = renderers[0].bounds;
                foreach (var r in renderers) bounds.Encapsulate(r.bounds);
                modelHeight = bounds.max.y - root.transform.position.y;
                log.AppendLine("数字人模型：高 " + modelHeight.ToString("0.000") + "、脚底 " + (bounds.min.y - root.transform.position.y).ToString("0.000") + "、宽 " + bounds.size.x.ToString("0.000") + "（AvatarRig 本地单位）");

                BuildBubble(root.transform, theme, plateSprite, tailSprite);
                PrefabUtility.SaveAsPrefabAsset(root, RigPrefabPath);
            }
            finally
            {
                if (root != null)
                {
                    if (exists) PrefabUtility.UnloadPrefabContents(root);
                    else UnityEngine.Object.DestroyImmediate(root);
                }
                EditorSceneManager.ClosePreviewScene(preview);
            }
            log.AppendLine("预制体 " + RigPrefabPath);
            return AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefabPath);
        }

        static void BuildBubble(Transform rig, UITheme theme, Sprite plateSprite, Sprite tailSprite)
        {
            var bubbleObject = Child(rig, BubbleName);
            var bubble = Component<AvatarSpeechBubble>(bubbleObject.gameObject);
            bubbleObject.localPosition = new Vector3(0f, 1.3f, 0f);
            bubbleObject.localRotation = Quaternion.identity;
            bubbleObject.localScale = Vector3.one * 0.002f; // 编辑器里大约 1 m 宽，只为在场景视图里看得见；运行时按视角缩放

            var plateObject = Child(bubbleObject, "Plate");
            var plate = Component<SpriteRenderer>(plateObject.gameObject);
            plate.sprite = plateSprite;
            plate.drawMode = SpriteDrawMode.Sliced;
            plate.size = new Vector2(bubble.maxWidth, 120f);
            plate.color = Color.white; // 深蓝 85% 和金色细边画在贴图里
            Quiet(plate);
            plateObject.localPosition = new Vector3(0f, 60f, 0f);
            plateObject.localRotation = Quaternion.identity;
            plateObject.localScale = Vector3.one;

            var tailObject = Child(bubbleObject, "Tail");
            var tail = Component<SpriteRenderer>(tailObject.gameObject);
            tail.sprite = tailSprite;
            tail.drawMode = SpriteDrawMode.Simple;
            tail.color = Color.white;
            Quiet(tail);
            tailObject.localPosition = new Vector3(0f, -bubble.tailSize.y * 0.5f, -bubble.tailLift);
            tailObject.localRotation = Quaternion.identity;
            tailObject.localScale = Vector3.one;

            var text = Component<TextMeshPro>(Child(bubbleObject, "Text").gameObject);
            if (text.font != theme.bodyFont) text.font = theme.bodyFont;
            text.fontSize = BubbleFontSize * TmpScale3D;
            text.enableAutoSizing = false;
            text.color = theme.textColor;
            text.alignment = TextAlignmentOptions.Left;
            text.enableWordWrapping = true;
            text.overflowMode = TextOverflowModes.Overflow;
            text.richText = false;
            text.margin = Vector4.zero;
            text.lineSpacing = 0f;
            text.text = "讲解字幕";
            Quiet(text.GetComponent<MeshRenderer>());
            var rect = text.rectTransform; // 加 TextMeshPro 时 Transform 换成了 RectTransform
            rect.sizeDelta = new Vector2(bubble.maxWidth - 2f * bubble.padding.x, 60f);
            rect.localPosition = new Vector3(0f, 60f, -bubble.textLift);
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;

            bubble.plate = plate;
            bubble.tail = tail;
            bubble.text = text;
            bubbleObject.gameObject.SetActive(false); // 有字幕时才显示
        }

        static void Quiet(Renderer r)
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        // ---------------------------------------------------------------- 场景

        static void ApplyScene(GameObject rigPrefab, float modelHeight, StringBuilder log)
        {
            Undo.SetCurrentGroupName(UndoName);
            int group = Undo.GetCurrentGroup();
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();

            // 1. AvatarPresenter + AvatarRig（场景里唯一的数字人）
            var presenters = UnityEngine.Object.FindObjectsOfType<AvatarPresenter>(true);
            AvatarPresenter presenter = presenters.FirstOrDefault();
            if (presenter == null)
            {
                var go = new GameObject(PresenterName);
                Undo.RegisterCreatedObjectUndo(go, UndoName);
                presenter = Undo.AddComponent<AvatarPresenter>(go);
            }
            var rig = presenter.transform.Find(AvatarPresenter.RigName);
            if (rig != null && PrefabUtility.GetCorrespondingObjectFromSource(rig.gameObject) != rigPrefab)
            {
                Undo.DestroyObjectImmediate(rig.gameObject);
                rig = null;
            }
            if (rig == null)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab, scene);
                Undo.RegisterCreatedObjectUndo(instance, UndoName);
                Undo.SetTransformParent(instance.transform, presenter.transform, UndoName);
                instance.name = AvatarPresenter.RigName;
                rig = instance.transform;
            }
            Undo.RecordObject(rig, UndoName);
            rig.localPosition = Vector3.zero;
            rig.localRotation = Quaternion.identity;
            rig.localScale = Vector3.one;

            Undo.RecordObject(presenter, UndoName);
            presenter.rig = rig;
            presenter.guide = rig.GetComponentInChildren<TourGuideAvatar>(true);
            presenter.bubble = rig.GetComponentInChildren<AvatarSpeechBubble>(true);
            var bubbleRenderers = presenter.bubble != null ? presenter.bubble.GetComponentsInChildren<Renderer>(true) : new Renderer[0];
            presenter.bodyRenderers = rig.GetComponentsInChildren<Renderer>(true).Where(r => !bubbleRenderers.Contains(r)).ToArray();
            if (modelHeight > 0.1f) presenter.modelHeight = (float)Math.Round(modelHeight, 3);

            // 2. 每个启用的目标加 AvatarAnchor（运行时由 AvatarPresenter 摆放；这里的位置只为在场景视图里示意：图片左侧、略低于中心）
            int anchorsAdded = 0, targets = 0;
            foreach (var image in UnityEngine.Object.FindObjectsOfType<ImageTargetBehaviour>(true)
                         .Where(o => o.isActiveAndEnabled && !string.IsNullOrEmpty(o.TargetName))
                         .OrderBy(o => o.TargetName, StringComparer.Ordinal))
            {
                targets++;
                var target = image.transform;
                var anchor = target.Cast<Transform>().FirstOrDefault(t => t.name == AvatarPresenter.AnchorName);
                if (anchor == null)
                {
                    var go = new GameObject(AvatarPresenter.AnchorName);
                    Undo.RegisterCreatedObjectUndo(go, UndoName);
                    Undo.SetTransformParent(go.transform, target, UndoName);
                    go.layer = target.gameObject.layer;
                    anchor = go.transform;
                    anchorsAdded++;
                }
                Vector2 size = image.GetSize();
                Undo.RecordObject(anchor, UndoName);
                anchor.localPosition = new Vector3(-size.x * 0.5f - 0.12f, 0f, -size.y * 0.5f + 0.05f);
                anchor.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward); // 面朝图片法线（相机一侧），头朝图片上方
                anchor.localScale = Vector3.one * (size.y * 0.8f / Mathf.Max(0.1f, presenter.modelHeight));
            }

            // 3. 停用全部旧的 Character1（不删除）
            int disabled = 0, total = 0;
            foreach (var animator in UnityEngine.Object.FindObjectsOfType<Animator>(true))
            {
                if (animator == null || animator.gameObject.name != CharacterName || animator.transform.IsChildOf(presenter.transform)) continue;
                if (animator.GetComponentInParent<ObserverBehaviour>(true) == null) continue;
                total++;
                if (!animator.gameObject.activeSelf) continue;
                Undo.RecordObject(animator.gameObject, UndoName);
                animator.gameObject.SetActive(false);
                disabled++;
            }

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(scene);
            log.AppendLine("场景：AvatarPresenter 1 个（AvatarRig 预制体实例）；启用的目标 " + targets + " 个，新建 AvatarAnchor " + anchorsAdded + " 个；旧 Character1 共 " + total + " 个，本次停用 " + disabled + " 个（不删除）；modelHeight=" + presenter.modelHeight);
            if (presenters.Length > 1) log.AppendLine("WARN 场景里有 " + presenters.Length + " 个 AvatarPresenter");
        }

        // ---------------------------------------------------------------- 工具函数

        static T Component<T>(GameObject go) where T : Component
        {
            var existing = go.GetComponent<T>(); // 编辑器里缺组件时返回"假 null"，不能用 ?? 判断
            return existing != null ? existing : go.AddComponent<T>();
        }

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
    }
}
#endif
