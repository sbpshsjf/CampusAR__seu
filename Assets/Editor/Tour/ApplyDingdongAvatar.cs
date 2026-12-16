#if UNITY_EDITOR
using System;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 叮东吉祥物（2026-10-20，计划 docs/superpowers/plans/2026-10-20-叮东吉祥物.md）：
    /// - ImportAndBuild：FBX 导入设置（Generic、不优化骨骼、15 个片段、材质 Body/Badge 映射到自建材质）、
    ///   SRTP/DingdongToon 材质、Dingdong.controller、Dingdong.prefab；可重复执行，覆盖同路径资源，不生成副本；
    /// - Apply：再把场景里 AvatarRig 的数字人换成叮东（任务 6）。
    /// FBX 由 D:/SRTP_dingdong/src/rig_chibi.py 生成（生成器源码不在工程里）。
    /// </summary>
    public static class ApplyDingdongAvatar
    {
        public const string Folder = "Assets/Tour/Avatar/Dingdong";
        public const string FbxPath = Folder + "/Dingdong_Chibi.fbx";
        public const string BadgeTexturePath = Folder + "/Dingdong_Badge.png";
        public const string ShaderName = "SRTP/DingdongToon";
        public const string BodyMaterialPath = Folder + "/Dingdong_Body.mat";
        public const string BadgeMaterialPath = Folder + "/Dingdong_Badge.mat";
        public const string ControllerPath = Folder + "/Dingdong.controller";
        public const string PrefabPath = Folder + "/Dingdong.prefab";
        public const string ObjectName = "Dingdong";
        public static readonly string[] ClipNames = { "Idle", "IdleLook", "IdleHop", "Greet", "Wave", "Point_R", "Point_L", "Talk", "Think", "Cheer", "ThumbsUp", "Heart", "Nod", "Walk", "Run" };
        static readonly string[] LoopClips = { "Idle", "IdleLook", "IdleHop", "Talk", "Walk", "Run" };
        const float GestureFade = 0.15f;

        [MenuItem("SRTP/叮东/生成资源（导入、材质、控制器、预制体）")]
        static void MenuImport() { Debug.Log("[Dingdong] " + ImportAndBuild()); }

        [MenuItem("SRTP/叮东/生成并替换数字人")]
        static void MenuApply() { Debug.Log("[Dingdong] " + Apply()); }

        /// <summary>
        /// 生成资源后替换数字人：AvatarRig.prefab 里 Character1 停用（不删）、加入叮东实例；
        /// 场景里的 AvatarPresenter 改用叮东（dingdong、guide 置空、bodyRenderers、modelHeight），保存场景。重复执行结果不变。
        /// 之后不要再运行 ApplyTourGuideAvatar（它会把 Character1 接回去）。
        /// </summary>
        public static string Apply()
        {
            var log = new StringBuilder(ImportAndBuild());
            if (log.ToString().Contains("FAIL")) return log.ToString();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var root = PrefabUtility.LoadPrefabContents(ApplyTourGuideAvatar.RigPrefabPath);
            try
            {
                var old = FindDeep(root.transform, ApplyTourGuideAvatar.CharacterName);
                if (old == null) { log.AppendLine("FAIL AvatarRig 里没有 " + ApplyTourGuideAvatar.CharacterName); return log.ToString(); }
                old.gameObject.SetActive(false);
                var dd = FindDeep(root.transform, ObjectName);
                if (dd == null)
                {
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, old.parent);
                    go.name = ObjectName;
                    dd = go.transform;
                }
                dd.localPosition = Vector3.zero;
                dd.localRotation = Quaternion.identity;
                dd.localScale = Vector3.one;
                dd.gameObject.SetActive(true);
                PrefabUtility.SaveAsPrefabAsset(root, ApplyTourGuideAvatar.RigPrefabPath);
                log.AppendLine("OK AvatarRig：Character1 停用，加入 " + ObjectName);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }

            var presenter = UnityEngine.Object.FindObjectOfType<AvatarPresenter>(true);
            if (presenter == null || presenter.rig == null) { log.AppendLine("FAIL 场景里没有 AvatarPresenter / AvatarRig"); return log.ToString(); }
            var guide = presenter.rig.GetComponentsInChildren<DingdongGuide>(true).FirstOrDefault(g => g.gameObject.activeSelf);
            var smr = guide != null ? guide.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
            if (guide == null || smr == null) { log.AppendLine("FAIL 场景的 AvatarRig 里没有叮东"); return log.ToString(); }
            var measureInstance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            float minY, height;
            try { measureInstance.hideFlags = HideFlags.HideAndDontSave; Measure(measureInstance, out minY, out height); }
            finally { UnityEngine.Object.DestroyImmediate(measureInstance); }
            presenter.dingdong = guide;
            presenter.guide = null;
            presenter.bodyRenderers = new Renderer[] { smr };
            presenter.modelHeight = height;
            EditorUtility.SetDirty(presenter);
            EditorSceneManager.MarkSceneDirty(presenter.gameObject.scene);
            EditorSceneManager.SaveScene(presenter.gameObject.scene);
            log.AppendLine("OK 场景：AvatarPresenter 用叮东，modelHeight=" + height.ToString("0.000") + "，已保存 " + presenter.gameObject.scene.path);
            return log.ToString();
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform child in root)
            {
                var found = FindDeep(child, name);
                if (found != null) return found;
            }
            return null;
        }

        public static string ImportAndBuild()
        {
            var log = new StringBuilder();
            if (!ConfigureImport(log)) return log.ToString();
            var body = EnsureMaterial(BodyMaterialPath, null);
            var badge = EnsureMaterial(BadgeMaterialPath, AssetDatabase.LoadAssetAtPath<Texture2D>(BadgeTexturePath));
            var importer = (ModelImporter)AssetImporter.GetAtPath(FbxPath);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Body"), body);
            importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "Badge"), badge);
            importer.SaveAndReimport();
            var clips = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>().Where(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal)).ToDictionary(c => c.name);
            var missing = ClipNames.Where(n => !clips.ContainsKey(n)).ToList();
            if (missing.Count > 0) { log.AppendLine("FAIL 导入后缺片段 " + string.Join("、", missing)); return log.ToString(); }
            var controller = BuildController(clips);
            BuildPrefab(controller, body, badge);
            AssetDatabase.SaveAssets();
            // 控制器是删掉重建的（新 GUID）：不强制重导，已加载的预制体还指着旧控制器，Animator 读出来为空（2026-10-21 第二次执行时发现）
            AssetDatabase.ImportAsset(PrefabPath, ImportAssetOptions.ForceUpdate);
            log.AppendLine("OK 叮东资源：" + clips.Count + " 个片段、控制器、预制体 " + PrefabPath);
            return log.ToString();
        }

        static bool ConfigureImport(StringBuilder log)
        {
            var badgeImporter = AssetImporter.GetAtPath(BadgeTexturePath) as TextureImporter;
            if (badgeImporter != null && (badgeImporter.maxTextureSize != 256 || !badgeImporter.sRGBTexture))
            {
                badgeImporter.maxTextureSize = 256; badgeImporter.sRGBTexture = true; badgeImporter.mipmapEnabled = true;
                badgeImporter.SaveAndReimport();
            }
            var importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
            if (importer == null) { log.AppendLine("FAIL 没有 " + FbxPath); return false; }
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.optimizeGameObjects = false;
            importer.importAnimation = true;
            importer.importBlendShapes = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importVisibility = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.None;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = false;
            importer.globalScale = 1f;
            importer.useFileScale = true;
            importer.clipAnimations = new ModelImporterClipAnimation[0];
            importer.SaveAndReimport();
            var takes = importer.defaultClipAnimations;
            var result = new ModelImporterClipAnimation[ClipNames.Length];
            for (int i = 0; i < ClipNames.Length; i++)
            {
                string name = ClipNames[i];
                var take = takes.FirstOrDefault(t => t.takeName == name || t.takeName.EndsWith("|" + name, StringComparison.Ordinal));
                if (take == null) { log.AppendLine("FAIL FBX 里没有片段 " + name + "（有：" + string.Join("、", takes.Select(t => t.takeName)) + "）"); return false; }
                take.name = name;
                take.loopTime = LoopClips.Contains(name);
                take.loopPose = false;
                result[i] = take;
            }
            importer.clipAnimations = result;
            importer.SaveAndReimport();
            return true;
        }

        static Material EnsureMaterial(string path, Texture2D texture)
        {
            var shader = Shader.Find(ShaderName);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader;
            mat.SetTexture("_MainTex", texture);
            mat.SetColor("_ShadowTint", new Color(0.88f, 0.83f, 0.85f, 1f));   // 偏粉的暗部会让奶白脸和眼白发灰，调中性
            mat.SetFloat("_ShadowThreshold", 0.30f);
            mat.enableInstancing = true;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static AnimatorController BuildController(System.Collections.Generic.Dictionary<string, AnimationClip> clips)
        {
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null) AssetDatabase.DeleteAsset(ControllerPath);
            var c = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            foreach (var t in new[] { "Wave", "Pickup", "Win", "Point", "Greet", "Nod" }) c.AddParameter(t, AnimatorControllerParameterType.Trigger);
            foreach (var b in new[] { "Talk", "PointMirror", "Grounded" }) c.AddParameter(b, AnimatorControllerParameterType.Bool);
            foreach (var f in new[] { "MoveSpeed", "IdleVariant", "PointSide" }) c.AddParameter(f, AnimatorControllerParameterType.Float);
            c.AddParameter("WinVariant", AnimatorControllerParameterType.Int);

            // 第 0 层：Movement（待机三选一）与 Locomotion（备用的走 / 跑）
            var baseMachine = c.layers[0].stateMachine;
            BlendTree idle;
            var movement = c.CreateBlendTreeInController("Movement", out idle, 0);
            Fill(idle, "IdleVariant", clips, new[] { "Idle", "IdleLook", "IdleHop" }, new[] { 0f, 1f, 2f });
            baseMachine.defaultState = movement;
            BlendTree locoTree;
            var loco = c.CreateBlendTreeInController("Locomotion", out locoTree, 0);
            Fill(locoTree, "MoveSpeed", clips, new[] { "Walk", "Run" }, new[] { 0.35f, 1f });
            var toLoco = movement.AddTransition(loco); Setup(toLoco, false, 0.2f); toLoco.AddCondition(AnimatorConditionMode.Greater, 0.1f, "MoveSpeed");
            var back = loco.AddTransition(movement); Setup(back, false, 0.2f); back.AddCondition(AnimatorConditionMode.Less, 0.1f, "MoveSpeed");

            // 第 1 层：手势（覆盖、权重 1）
            c.AddLayer("Gesture");
            var layers = c.layers;
            layers[1].defaultWeight = 1f;
            layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            c.layers = layers;
            var g = c.layers[1].stateMachine;
            var empty = g.AddState("Empty"); g.defaultState = empty;
            var talk = g.AddState("Talk"); talk.motion = clips["Talk"];
            var et = empty.AddTransition(talk); Setup(et, false, GestureFade); et.AddCondition(AnimatorConditionMode.If, 0, "Talk");
            var te = talk.AddTransition(empty); Setup(te, false, GestureFade); te.AddCondition(AnimatorConditionMode.IfNot, 0, "Talk");

            BlendTree pointTree;
            var point = c.CreateBlendTreeInController("Point", out pointTree, 1);
            Fill(pointTree, "PointSide", clips, new[] { "Point_R", "Point_L" }, new[] { 0f, 1f });
            var oneShots = new[]
            {
                new { State = "Wave", Clip = "Wave", Trigger = "Wave", Variant = -1 },
                new { State = "Greet", Clip = "Greet", Trigger = "Greet", Variant = -1 },
                new { State = "Pickup", Clip = "Think", Trigger = "Pickup", Variant = -1 },
                new { State = "Nod", Clip = "Nod", Trigger = "Nod", Variant = -1 },
                new { State = "victory", Clip = "Cheer", Trigger = "Win", Variant = 0 },
                new { State = "ThumbsUp", Clip = "ThumbsUp", Trigger = "Win", Variant = 1 },
                new { State = "Heart", Clip = "Heart", Trigger = "Win", Variant = 2 },
            };
            foreach (var shot in oneShots)
            {
                var state = g.AddState(shot.State); state.motion = clips[shot.Clip];
                AddAnyEntry(g, state, shot.Trigger, shot.Variant);
                AddExits(state, clips[shot.Clip].length, talk, empty);
            }
            AddAnyEntry(g, point, "Point", -1);
            AddExits(point, clips["Point_R"].length, talk, empty);
            EditorUtility.SetDirty(c);
            return c;
        }

        static void Fill(BlendTree tree, string parameter, System.Collections.Generic.Dictionary<string, AnimationClip> clips, string[] names, float[] thresholds)
        {
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = parameter;
            tree.useAutomaticThresholds = false;
            for (int i = 0; i < names.Length; i++) tree.AddChild(clips[names[i]], thresholds[i]);
        }

        static void Setup(AnimatorStateTransition t, bool exitTime, float duration)
        {
            t.hasExitTime = exitTime; t.hasFixedDuration = true; t.duration = duration; t.offset = 0f;
        }

        static void AddAnyEntry(AnimatorStateMachine machine, AnimatorState state, string trigger, int variant)
        {
            var t = machine.AddAnyStateTransition(state);
            Setup(t, false, GestureFade);
            t.canTransitionToSelf = false;
            t.AddCondition(AnimatorConditionMode.If, 0, trigger);
            if (variant >= 0) t.AddCondition(AnimatorConditionMode.Equals, variant, "WinVariant");
        }

        /// <summary>一次性手势播完：Talk 为真回 Talk，否则回 Empty。</summary>
        static void AddExits(AnimatorState state, float length, AnimatorState talk, AnimatorState empty)
        {
            float exit = length > 0f ? Mathf.Clamp01(1f - GestureFade / length) : 0.9f;
            var toTalk = state.AddTransition(talk); Setup(toTalk, true, GestureFade); toTalk.exitTime = exit; toTalk.AddCondition(AnimatorConditionMode.If, 0, "Talk");
            var toEmpty = state.AddTransition(empty); Setup(toEmpty, true, GestureFade); toEmpty.exitTime = exit; toEmpty.AddCondition(AnimatorConditionMode.IfNot, 0, "Talk");
        }

        static void BuildPrefab(AnimatorController controller, Material body, Material badge)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            try
            {
                instance.name = ObjectName;
                var animator = instance.GetComponent<Animator>();
                if (animator == null) animator = instance.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                if (instance.GetComponent<DingdongGuide>() == null) instance.AddComponent<DingdongGuide>();
                foreach (var smr in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    smr.sharedMaterials = new[] { body, badge };
                    smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    smr.receiveShadows = false;
                    smr.updateWhenOffscreen = true;
                    smr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    smr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                    smr.skinnedMotionVectors = false;
                }
                PrefabUtility.SaveAsPrefabAsset(instance, PrefabPath);
            }
            finally { UnityEngine.Object.DestroyImmediate(instance); }
        }

        /// <summary>按 Idle 第 0 帧（爱心缩为 0、闭嘴）烘焙网格，量脚底高度和整体高度（根物体本地坐标）。</summary>
        public static void Measure(GameObject instance, out float minY, out float height)
        {
            minY = float.NaN; height = float.NaN;
            var idle = AssetDatabase.LoadAllAssetsAtPath(FbxPath).OfType<AnimationClip>().FirstOrDefault(c => c.name == "Idle");
            var smr = instance.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (idle == null || smr == null) return;
            idle.SampleAnimation(instance, 0f);
            var mesh = new Mesh();
            try
            {
                smr.BakeMesh(mesh, true);   // FBX 的网格物体带 100 倍缩放：useScale=true 烘出未缩放的本地坐标，再 TransformPoint 才是米
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var v in mesh.vertices)
                {
                    float y = instance.transform.InverseTransformPoint(smr.transform.TransformPoint(v)).y;
                    lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y);
                }
                minY = lo; height = hi - lo;
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); }
        }
    }
}
#endif
