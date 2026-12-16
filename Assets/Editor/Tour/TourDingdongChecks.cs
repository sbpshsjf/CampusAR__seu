#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SRTP.Tour.Dev;
using SRTP.Tour.UI;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Vuforia;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 叮东吉祥物替换数字人（2026-10-20，计划 docs/superpowers/plans/2026-10-20-叮东吉祥物.md）的回归检查。
    /// 静态：FBX 导入、材质映射、着色器、控制器、预制体（1 个蒙皮网格、2 个材质、面朝 +Z、脚底在原点）。
    /// </summary>
    static class TourDingdongChecks
    {
        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("叮东 资源", RunStatic);
            TourEditorRegression.RegisterRoutine("叮东 动作驱动", RunGuide);
            TourEditorRegression.RegisterRoutine("叮东 迎接", RunGreet);
            TourEditorRegression.RegisterRoutine("叮东 说话", RunVoice);
        }

        /// <summary>
        /// 叮东说话（2026-10-24）：互动组件带着 DingdongVoice、接着头顶气泡；每句台词都读得出来；
        /// 回归里不联网——说一句时气泡立刻出现（记一次「没有声音」），收回后气泡消失。
        /// </summary>
        static IEnumerator RunVoice(List<string> report)
        {
            var problems = new List<string>();
            var interaction = UnityEngine.Object.FindObjectOfType<DingdongInteraction>();
            yield return TourEditorRegression.Frames(2);
            var voice = interaction != null ? interaction.voice : null;
            if (interaction == null) problems.Add("没有 DingdongInteraction");
            else if (voice == null) problems.Add("DingdongInteraction 没有 DingdongVoice");
            else
            {
                if (voice.bubble == null || interaction.presenter == null || voice.bubble != interaction.presenter.bubble) problems.Add("DingdongVoice 没接头顶气泡");
                if (voice.Source == null || voice.Source.playOnAwake || voice.Source.loop) problems.Add("AudioSource 设置不对");
                int lines = 0;
                foreach (string line in DingdongInteraction.AllLines)
                {
                    lines++;
                    if (string.IsNullOrWhiteSpace(QAAnswerSpeech.SpeakableText(line))) problems.Add("读不出来：" + line);
                }
                if (lines != 12) problems.Add("台词 " + lines + " 句（应 12：原来 9 句 + 叮东对话问答的问候、没听清、听不到声音 3 句）");
                int silent = voice.SilentCount;
                voice.Say("回归测试一句", 2f);
                yield return TourEditorRegression.Frames(2);
                if (voice.bubble != null && !voice.bubble.Saying) problems.Add("说话后气泡没有这句");
                if (voice.SilentCount != silent + 1) problems.Add("回归里应不联网、记一次没有声音");
                voice.Hush();
                yield return TourEditorRegression.Frames(1);
                if (voice.bubble != null && voice.bubble.Saying) problems.Add("收回后气泡还在");
            }
            report.Add(Line(problems.Count == 0, "说话：DingdongVoice 接气泡、12 句台词都读得出来、回归里不联网照样出气泡、收回即消失", problems));
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "叮东 " + title, problems);
        }

        static IEnumerator RunStatic(List<string> report)
        {
            report.AddRange(StaticChecks());
            yield break;
        }

        /// <summary>Edit Mode 也能跑（run.py --static）。</summary>
        static List<string> StaticChecks()
        {
            return new List<string> { CheckImport(), CheckShader(), CheckController(), CheckPrefab(), CheckScene() };
        }

        static readonly string[] LoopClips = { "Idle", "IdleLook", "IdleHop", "Talk", "Walk", "Run" };
        static readonly string[] MouthShapes = { "MouthOpen33", "MouthOpen67", "MouthOpen100" };

        static string CheckImport()
        {
            var problems = new List<string>();
            var importer = AssetImporter.GetAtPath(ApplyDingdongAvatar.FbxPath) as ModelImporter;
            if (importer == null) return Line(false, "FBX 导入", new[] { "没有 " + ApplyDingdongAvatar.FbxPath });
            if (importer.animationType != ModelImporterAnimationType.Generic) problems.Add("animationType=" + importer.animationType);
            if (importer.optimizeGameObjects) problems.Add("optimizeGameObjects 开着（DingdongGuide 要直接改骨骼）");
            if (!importer.importBlendShapes) problems.Add("未启用嘴型形变导入");
            var clips = importer.clipAnimations;
            var names = clips.Select(c => c.name).ToArray();
            if (!names.SequenceEqual(ApplyDingdongAvatar.ClipNames)) problems.Add("片段=" + string.Join("、", names));
            foreach (var c in clips)
                if (c.loopTime != LoopClips.Contains(c.name)) problems.Add(c.name + " loopTime=" + c.loopTime);
            var remap = importer.GetExternalObjectMap();
            foreach (var pair in new[] { new KeyValuePair<string, string>("Body", ApplyDingdongAvatar.BodyMaterialPath), new KeyValuePair<string, string>("Badge", ApplyDingdongAvatar.BadgeMaterialPath) })
            {
                UnityEngine.Object mapped;
                if (!remap.TryGetValue(new AssetImporter.SourceAssetIdentifier(typeof(Material), pair.Key), out mapped) || mapped == null || AssetDatabase.GetAssetPath(mapped) != pair.Value)
                    problems.Add("材质 " + pair.Key + " 没有映射到 " + pair.Value);
            }
            return Line(problems.Count == 0, "FBX 导入：Generic、嘴型形变、不优化骨骼、15 个片段名和循环设置、Body/Badge 材质映射", problems);
        }

        static string CheckShader()
        {
            var problems = new List<string>();
            var shader = Shader.Find(ApplyDingdongAvatar.ShaderName);
            if (shader == null) return Line(false, "着色器", new[] { "找不到 " + ApplyDingdongAvatar.ShaderName });
            if (ShaderUtil.ShaderHasError(shader)) problems.Add("编译错误");
            var path = AssetDatabase.GetAssetPath(shader);
            var source = File.Exists(path) ? File.ReadAllText(path) : "";
            foreach (var key in new[] { "UNITY_VERTEX_OUTPUT_STEREO", "UNITY_VERTEX_INPUT_INSTANCE_ID", "UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO", "multi_compile_instancing" })
                if (!source.Contains(key)) problems.Add("缺 " + key);
            if (source.Contains("\"ShadowCaster\"")) problems.Add("不应有 ShadowCaster Pass");
            return Line(problems.Count == 0, "着色器 " + ApplyDingdongAvatar.ShaderName + "：无编译错误、支持单通道实例化立体、不投影", problems);
        }

        static readonly Dictionary<string, AnimatorControllerParameterType> Parameters = new Dictionary<string, AnimatorControllerParameterType>
        {
            { "Wave", AnimatorControllerParameterType.Trigger }, { "Pickup", AnimatorControllerParameterType.Trigger }, { "Win", AnimatorControllerParameterType.Trigger },
            { "Point", AnimatorControllerParameterType.Trigger }, { "Greet", AnimatorControllerParameterType.Trigger }, { "Nod", AnimatorControllerParameterType.Trigger },
            { "Talk", AnimatorControllerParameterType.Bool }, { "PointMirror", AnimatorControllerParameterType.Bool }, { "Grounded", AnimatorControllerParameterType.Bool },
            { "MoveSpeed", AnimatorControllerParameterType.Float }, { "IdleVariant", AnimatorControllerParameterType.Float }, { "PointSide", AnimatorControllerParameterType.Float },
            { "WinVariant", AnimatorControllerParameterType.Int },
        };
        public static readonly string[] GestureStates = { "Empty", "Wave", "Greet", "Point", "Pickup", "victory", "ThumbsUp", "Heart", "Nod", "Talk" };

        static string CheckController()
        {
            var problems = new List<string>();
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ApplyDingdongAvatar.ControllerPath);
            if (controller == null) return Line(false, "控制器", new[] { "没有 " + ApplyDingdongAvatar.ControllerPath });
            foreach (var pair in Parameters)
            {
                var p = controller.parameters.FirstOrDefault(x => x.name == pair.Key);
                if (p == null) problems.Add("缺参数 " + pair.Key);
                else if (p.type != pair.Value) problems.Add(pair.Key + " 类型=" + p.type);
            }
            if (controller.layers.Length != 2) return Line(false, "控制器", new[] { "层数=" + controller.layers.Length });
            var baseMachine = controller.layers[0].stateMachine;
            var baseStates = baseMachine.states.Select(s => s.state).ToList();
            var movement = baseStates.FirstOrDefault(s => s.name == "Movement");
            if (movement == null || baseMachine.defaultState != movement) problems.Add("第 0 层默认状态不是 Movement");
            else
            {
                var tree = movement.motion as BlendTree;
                if (tree == null || tree.blendParameter != "IdleVariant" || !tree.children.Select(c => c.motion.name).SequenceEqual(new[] { "Idle", "IdleLook", "IdleHop" }))
                    problems.Add("Movement 不是 IdleVariant 控制的 Idle/IdleLook/IdleHop 混合树");
            }
            var loco = baseStates.FirstOrDefault(s => s.name == "Locomotion");
            if (loco == null || !(loco.motion is BlendTree) || ((BlendTree)loco.motion).blendParameter != "MoveSpeed") problems.Add("缺 Locomotion（MoveSpeed 混合 Walk/Run）");
            var gesture = controller.layers[1];
            if (gesture.defaultWeight < 0.999f || gesture.blendingMode != AnimatorLayerBlendingMode.Override) problems.Add("第 1 层不是权重 1 的覆盖层");
            var gestureStates = gesture.stateMachine.states.Select(s => s.state).ToList();
            foreach (var name in GestureStates)
                if (!gestureStates.Any(s => s.name == name)) problems.Add("第 1 层缺状态 " + name);
            if (gesture.stateMachine.defaultState == null || gesture.stateMachine.defaultState.name != "Empty") problems.Add("第 1 层默认状态不是 Empty");
            var point = gestureStates.FirstOrDefault(s => s.name == "Point");
            if (point != null && (!(point.motion is BlendTree) || ((BlendTree)point.motion).blendParameter != "PointSide")) problems.Add("Point 不是 PointSide 混合树");
            var wins = gesture.stateMachine.anyStateTransitions.Where(t => t.conditions.Any(c => c.parameter == "Win")).ToList();
            var expected = new Dictionary<int, string> { { 0, "victory" }, { 1, "ThumbsUp" }, { 2, "Heart" } };
            foreach (var pair in expected)
                if (!wins.Any(t => t.destinationState != null && t.destinationState.name == pair.Value
                    && t.conditions.Any(c => c.parameter == "WinVariant" && c.mode == AnimatorConditionMode.Equals && Mathf.RoundToInt(c.threshold) == pair.Key)))
                    problems.Add("缺 Win + WinVariant=" + pair.Key + " → " + pair.Value);
            return Line(problems.Count == 0, "控制器：参数齐全；第 0 层 Movement / Locomotion；第 1 层手势状态齐全，Win 按 WinVariant 分三种", problems);
        }

        static string CheckPrefab()
        {
            var problems = new List<string>();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ApplyDingdongAvatar.PrefabPath);
            if (prefab == null) return Line(false, "预制体", new[] { "没有 " + ApplyDingdongAvatar.PrefabPath });
            var renderers = prefab.GetComponentsInChildren<Renderer>(true);
            var skinned = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (renderers.Length != 1 || skinned.Length != 1) problems.Add("渲染器 " + renderers.Length + " 个、蒙皮 " + skinned.Length + " 个");
            else
            {
                var smr = skinned[0];
                var mats = smr.sharedMaterials;
                if (mats.Length != 2 || mats.Any(m => m == null) || AssetDatabase.GetAssetPath(mats[0]) != ApplyDingdongAvatar.BodyMaterialPath || AssetDatabase.GetAssetPath(mats[1]) != ApplyDingdongAvatar.BadgeMaterialPath)
                    problems.Add("材质=" + string.Join("、", mats.Select(m => m == null ? "空" : m.name)));
                if (smr.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off || smr.receiveShadows) problems.Add("阴影没关");
                int tris = smr.sharedMesh != null ? smr.sharedMesh.triangles.Length / 3 : 0;
                if (tris == 0 || tris > 25000) problems.Add("三角面=" + tris);
                if (smr.sharedMesh != null && smr.sharedMesh.colors32.Length != smr.sharedMesh.vertexCount) problems.Add("没有顶点色");
                if (smr.sharedMesh != null && MouthShapes.Any(name => smr.sharedMesh.GetBlendShapeIndex(name) < 0))
                    problems.Add("没有导入口型形变");
            }
            var animator = prefab.GetComponent<Animator>();
            if (animator == null || AssetDatabase.GetAssetPath(animator.runtimeAnimatorController) != ApplyDingdongAvatar.ControllerPath || animator.applyRootMotion)
                problems.Add("根物体 Animator 没接 Dingdong.controller 或开了 Root Motion");
            if (problems.Count == 0)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                try
                {
                    instance.hideFlags = HideFlags.HideAndDontSave;
                    float minY, height;
                    ApplyDingdongAvatar.Measure(instance, out minY, out height);
                    if (Mathf.Abs(minY) > 0.02f) problems.Add("脚底 y=" + minY.ToString("0.000"));
                    if (height < 0.9f || height > 1.2f) problems.Add("高度=" + height.ToString("0.000"));
                    var head = FindDeep(instance.transform, "Head"); var mouth = FindDeep(instance.transform, "Mouth");
                    if (head == null || mouth == null) problems.Add("找不到 Head / Mouth 骨骼");
                    else if (instance.transform.InverseTransformPoint(mouth.position).z <= instance.transform.InverseTransformPoint(head.position).z + 0.05f) problems.Add("没有面朝 +Z");
                }
                finally { UnityEngine.Object.DestroyImmediate(instance); }
            }
            return Line(problems.Count == 0, "预制体：1 个蒙皮网格、Body/Badge 两个材质、不投影、≤ 25,000 面、有顶点色；Animator 接 Dingdong.controller；面朝 +Z、脚底在原点、高 0.9～1.2", problems);
        }

        // ------------------------------------------------------------ 任务 5：动作驱动（Play Mode）

        sealed class Harness
        {
            public AvatarPresenter presenter;
            public DingdongGuide guide;
            public Animator animator;
            public ObserverBehaviour door;
            public float maxBlink;
        }

        static Harness Prepare(List<string> report, string title)
        {
            var h = new Harness { presenter = AvatarPresenter.Instance };
            h.door = TourTargetSimulator.EnabledObservers().FirstOrDefault(o => o.TargetName == "door8");
            if (h.presenter == null || h.presenter.dingdong == null || h.door == null || NarrationManager.Instance == null || PanelManager.Instance == null)
            {
                report.Add(Line(false, title, new[] { "缺少 AvatarPresenter.dingdong / door8 / NarrationManager / PanelManager" }));
                return null;
            }
            h.guide = h.presenter.dingdong;
            h.animator = h.guide.GetComponent<Animator>();
            if (GuideAvatarController.SharedAnimator != h.animator) report.Add(Line(false, title, new[] { "GuideAvatarController.SharedAnimator 不是叮东的 Animator" }));
            return h;
        }

        static void Cleanup(Harness h)
        {
            if (h == null) return;
            foreach (var o in TourTargetSimulator.EnabledObservers()) TourTargetSimulator.SetStatus(o, Status.NO_POSE, SimDistance, SimWidth);
            if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
            if (PanelManager.Instance != null && PanelManager.Instance.CurrentId.Length > 0) PanelManager.Instance.CloseCurrent();
        }

        const float SimDistance = 0.5f, SimWidth = 0.283f;

        static void Show(Harness h, ObserverBehaviour target) { TourTargetSimulator.SetStatus(target, Status.TRACKED, SimDistance, SimWidth); }

        static void Hide(Harness h, ObserverBehaviour target) { TourTargetSimulator.SetStatus(target, Status.NO_POSE, SimDistance, SimWidth); }

        static bool InState(Animator a, string state)
        {
            if (a.GetCurrentAnimatorStateInfo(DingdongGuide.GestureLayer).IsName(state)) return true;
            return a.IsInTransition(DingdongGuide.GestureLayer) && a.GetNextAnimatorStateInfo(DingdongGuide.GestureLayer).IsName(state);
        }

        static bool SettledIn(Animator a, string state)
        {
            return !a.IsInTransition(DingdongGuide.GestureLayer) && a.GetCurrentAnimatorStateInfo(DingdongGuide.GestureLayer).IsName(state);
        }

        public static string GestureName(Animator a)
        {
            var info = a.GetCurrentAnimatorStateInfo(DingdongGuide.GestureLayer);
            foreach (var name in GestureStates) if (info.IsName(name)) return name + (a.IsInTransition(DingdongGuide.GestureLayer) ? "→…" : "");
            return "?";
        }

        static IEnumerable<object> Watch(Harness h, double seconds, Action each)
        {
            double until = EditorApplication.timeSinceStartup + seconds;
            while (EditorApplication.timeSinceStartup < until)
            {
                yield return TourEditorRegression.Frames(1);
                h.maxBlink = Mathf.Max(h.maxBlink, h.guide.BlinkAmount);
                each();
            }
        }

        static IEnumerable<object> WaitFor(Harness h, Func<bool> condition, double timeout)
        {
            double until = EditorApplication.timeSinceStartup + timeout;
            while (!condition() && EditorApplication.timeSinceStartup < until)
            {
                yield return TourEditorRegression.Frames(1);
                h.maxBlink = Mathf.Max(h.maxBlink, h.guide.BlinkAmount);
            }
        }

        static IEnumerator RunGuide(List<string> report)
        {
            var h = Prepare(report, "动作驱动");
            if (h == null) yield break;
            try
            {
                var a = h.animator; var g = h.guide; var narration = NarrationManager.Instance;
                var skin = g.GetComponentInChildren<SkinnedMeshRenderer>(true);
                var mouthIndices = skin != null && skin.sharedMesh != null
                    ? MouthShapes.Select(skin.sharedMesh.GetBlendShapeIndex).Where(index => index >= 0).ToArray()
                    : Array.Empty<int>();
                yield return TourEditorRegression.Frames(2);

                // 1. 出现：Greet，随后 1 s 不挥手
                var p = new List<string>();
                int greets = g.GreetCount;
                Show(h, h.door);
                bool greeted = false, waved = false;
                foreach (var s in Watch(h, 1.0, () => greeted |= InState(a, "Greet"))) yield return s;
                foreach (var s in Watch(h, 1.0, () => waved |= InState(a, "Wave"))) yield return s;
                if (!greeted) p.Add("1 s 内没进 Greet（" + GestureName(a) + "）");
                if (waved) p.Add("出现后又挥手（Wave）");
                if (g.GreetCount != greets + 1) p.Add("GreetCount +" + (g.GreetCount - greets));
                report.Add(Line(p.Count == 0, "出现：蹦出来挥手（Greet）一次，不再叠一次 Wave", p));
                foreach (var s in WaitFor(h, () => SettledIn(a, "Empty"), 4)) yield return s;

                // 2. 讲解：Point（朝目标一侧的手）→ Talk；嘴巴随声音张开
                p = new List<string>();
                bool targetOnLeft = g.transform.InverseTransformPoint(h.door.transform.position).x < 0f;   // 叮东的左侧是本地 -X
                PanelManager.Instance.OnNavClicked(PanelManager.NarrationId);
                bool pointed = false, mirrorOk = true;
                foreach (var s in WaitFor(h, () => { if (InState(a, "Point")) { pointed = true; mirrorOk &= a.GetBool(DingdongGuide.PointMirrorParam) == targetOnLeft && Mathf.Approximately(a.GetFloat(DingdongGuide.PointSideParam), targetOnLeft ? 1f : 0f); } return SettledIn(a, "Talk"); }, 6)) yield return s;
                if (!pointed) p.Add("没有进 Point");
                if (!mirrorOk) p.Add("Point 用错了手（目标在" + (targetOnLeft ? "左" : "右") + "侧）");
                if (!SettledIn(a, "Talk")) p.Add("没有稳定在 Talk（" + GestureName(a) + "）");
                if (!g.Talking) p.Add("Talking=false");
                float mouthMax = 0f, shapeMax = 0f;
                foreach (var s in Watch(h, 1.0, () =>
                {
                    mouthMax = Mathf.Max(mouthMax, g.MouthOpen);
                    foreach (int index in mouthIndices) shapeMax = Mathf.Max(shapeMax, skin.GetBlendShapeWeight(index));
                })) yield return s;
                if (mouthMax <= 0.3f) p.Add("讲解 1 s 内张嘴最大 " + mouthMax.ToString("0.00"));
                if (mouthIndices.Length != MouthShapes.Length || shapeMax <= 20f) p.Add("语音没有驱动嘴型形变，最大权重 " + shapeMax.ToString("0.0"));
                report.Add(Line(p.Count == 0, "讲解：先用朝地标一侧的手 Point，再进 Talk；1 s 内张嘴 > 0.3（最大 " + mouthMax.ToString("0.00") + "，兜底=" + g.UsingFallbackMouth + "）", p));

                // 3. 暂停后 0.1 s 内闭嘴
                p = new List<string>();
                narration.Pause();
                yield return TourEditorRegression.Seconds(0.1);
                if (g.MouthOpen >= 0.05f) p.Add("暂停 0.1 s 后张嘴 " + g.MouthOpen.ToString("0.00"));
                if (mouthIndices.Any(index => skin.GetBlendShapeWeight(index) >= 15f)) p.Add("暂停后嘴型形变仍未收回");
                report.Add(Line(p.Count == 0, "讲解暂停后 0.1 s 内闭嘴", p));
                narration.Resume();
                yield return TourEditorRegression.Seconds(0.3);

                // 4. 嘴型兜底：音源音量 0（读到的全是 0）时按节奏开合
                p = new List<string>();
                bool savedMute = narration.audioSource.mute;
                try
                {
                    narration.audioSource.mute = true;
                    narration.Restart();
                    float m = 0f; bool fallback = false;
                    foreach (var s in Watch(h, 1.0, () => { m = Mathf.Max(m, g.MouthOpen); fallback |= g.UsingFallbackMouth; })) yield return s;
                    if (!fallback) p.Add("没有进入兜底");
                    if (m <= 0.25f) p.Add("兜底张嘴最大 " + m.ToString("0.00"));
                }
                finally { narration.audioSource.mute = savedMute; }
                report.Add(Line(p.Count == 0, "嘴型兜底：讲解音源静音（读到的全是 0）时 1 s 内按节奏开合（> 0.25）", p));
                foreach (var s in WaitFor(h, () => SettledIn(a, "Talk"), 3)) yield return s;

                // 5. Talk 中插入答对手势，播完回到 Talk，Talking 一直为真
                p = new List<string>();
                GuideAvatarController.OnQuizAnswer(true);
                bool gestured = false, alwaysTalking = true;
                foreach (var s in WaitFor(h, () => { gestured |= InState(a, "victory") || InState(a, "ThumbsUp") || InState(a, "Heart"); alwaysTalking &= g.Talking; return gestured && SettledIn(a, "Talk"); }, 5)) yield return s;
                if (!gestured) p.Add("没有进答对手势");
                if (!SettledIn(a, "Talk")) p.Add("手势后没回 Talk（" + GestureName(a) + "）");
                if (!alwaysTalking) p.Add("期间 Talking 变成 false");
                report.Add(Line(p.Count == 0, "讲解中答对：插入答对手势，播完回到 Talk", p));
                narration.Stop();
                foreach (var s in WaitFor(h, () => SettledIn(a, "Empty"), 3)) yield return s;

                // 6. 问答开始 → Pickup（Think）
                p = new List<string>();
                GuideAvatarController.OnQaStarted();
                bool picked = false;
                foreach (var s in Watch(h, 1.0, () => picked |= InState(a, "Pickup"))) yield return s;
                if (!picked) p.Add("1 s 内没进 Pickup");
                report.Add(Line(p.Count == 0, "问答开始：揉脸颊托腮（Pickup 状态播 Think）", p));
                foreach (var s in WaitFor(h, () => SettledIn(a, "Empty"), 4)) yield return s;

                // 7. 答对花样：连续 6 次，不连续重复，三种都出现；Heart 时爱心弹出又收回
                p = new List<string>();
                var seen = new List<int>();
                float heartPeak = -1f, heartAfter = 1f;
                for (int i = 0; i < 6; i++)
                {
                    GuideAvatarController.OnQuizAnswer(true);
                    yield return TourEditorRegression.Frames(2);
                    seen.Add(g.LastWinVariant);
                    if (g.LastWinVariant == 2)
                    {
                        foreach (var s in WaitFor(h, () => InState(a, "Heart"), 1)) yield return s;
                        yield return TourEditorRegression.Seconds(0.6);
                        heartPeak = h.guide.HeartBone != null ? h.guide.HeartBone.localScale.x : -1f;
                    }
                    foreach (var s in WaitFor(h, () => SettledIn(a, "Empty"), 4)) yield return s;
                    if (g.LastWinVariant == 2 && h.guide.HeartBone != null) heartAfter = h.guide.HeartBone.localScale.x;
                }
                for (int i = 1; i < seen.Count; i++) if (seen[i] == seen[i - 1]) p.Add("第 " + i + "、" + (i + 1) + " 次相同");
                if (new HashSet<int>(seen).Count != 3) p.Add("没有三种都出现");
                if (heartPeak <= 0.5f) p.Add("爱心 0.6 s 时缩放 " + heartPeak.ToString("0.00"));
                if (heartAfter >= 0.01f) p.Add("爱心播完缩放 " + heartAfter.ToString("0.000"));
                report.Add(Line(p.Count == 0, "答对花样：6 次 " + string.Join(",", seen.Select(x => x.ToString()).ToArray()) + "（0 欢呼 1 点赞 2 爱心），不连续重复、三种都出现；爱心弹出 " + heartPeak.ToString("0.00") + " 后收回", p));

                // 8. 回答朗读：说话；读完点头
                p = new List<string>();
                var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
                var speech = view != null ? view.speech : null;
                var sim = QAAnswerSpeech.Simulation;
                if (speech == null || sim == null) p.Add("缺少 QAPanelView.speech 或不是编辑器模拟");
                else
                {
                    float savedRate = sim.secondsPerChar;
                    try
                    {
                        sim.secondsPerChar = 0.08f;
                        if (!PanelManager.Instance.IsOpen(PanelManager.QaId)) PanelManager.Instance.OnNavClicked(PanelManager.QaId);
                        yield return TourEditorRegression.Seconds(0.4);
                        foreach (var s in WaitFor(h, () => SettledIn(a, "Empty"), 4)) yield return s;
                        speech.Speak("大礼堂建于一九三一年。");
                        foreach (var s in WaitFor(h, () => QAAnswerSpeech.AnySpeaking, 3)) yield return s;
                        yield return TourEditorRegression.Frames(3);
                        if (!g.Talking) p.Add("朗读中 Talking=false");
                        if (QAAnswerSpeech.SpeakingNow != speech) p.Add("QAAnswerSpeech.SpeakingNow 不是正在念的实例");
                        foreach (var s in WaitFor(h, () => !QAAnswerSpeech.AnySpeaking, 8)) yield return s;
                        bool nodded = false;
                        foreach (var s in Watch(h, 1.0, () => nodded |= InState(a, "Nod"))) yield return s;
                        if (!nodded) p.Add("读完 1 s 内没进 Nod（" + GestureName(a) + "）");
                    }
                    finally { sim.secondsPerChar = savedRate; }
                    if (PanelManager.Instance.IsOpen(PanelManager.QaId)) PanelManager.Instance.CloseCurrent();
                }
                report.Add(Line(p.Count == 0, "回答朗读：念的时候说话，读完点头（Nod）", p));
                foreach (var s in WaitFor(h, () => SettledIn(a, "Empty"), 4)) yield return s;

                // 9. 看向游客：关掉注视时的夹角 vs 打开后
                p = new List<string>();
                g.lookAtUser = false;
                yield return TourEditorRegression.Seconds(0.6);
                float off = g.HeadLookAngle;
                g.lookAtUser = true;
                yield return TourEditorRegression.Seconds(0.6);
                float on = g.HeadLookAngle;
                if (!(on < off - 3f)) p.Add("注视前 " + off.ToString("0.0") + "°，注视后 " + on.ToString("0.0") + "°");
                if (g.LookOffsetDegrees > 25.01f) p.Add("注视转了 " + g.LookOffsetDegrees.ToString("0.0") + "°");
                if (g.CurrentLookAtWeight < 0.99f) p.Add("注视权重 " + g.CurrentLookAtWeight.ToString("0.00"));
                report.Add(Line(p.Count == 0, "看向游客：头部与看向相机的夹角 " + off.ToString("0.0") + "° → " + on.ToString("0.0") + "°，转动 ≤ 25°", p));

                // 10. 眨眼（整个例程里至少闭眼一次）
                report.Add(Line(h.maxBlink > 0.8f, "眨眼：例程期间闭眼程度最大 " + h.maxBlink.ToString("0.00"), new[] { "没有眨眼" }));
                // 2026-10-21 用户在编辑器里看到叮东只有一只眼：Eye_R 的缩放曲线是常数，导入时被删掉，Animator 不再每帧写回，
                // 眨眼的乘法一次次累积，右眼被压扁。眨过多次之后，不眨眼时两只眼的竖直缩放都应接近 1。
                p = new List<string>();
                foreach (var s in WaitFor(h, () => g.BlinkAmount == 0f && SettledIn(a, "Empty"), 3)) yield return s;
                foreach (var eye in new[] { "Eye_L", "Eye_R" })
                {
                    var bone = FindDeep(g.transform, eye);
                    float v = bone == null ? 0f : Mathf.Min(bone.localScale.x, Mathf.Min(bone.localScale.y, bone.localScale.z));
                    if (v < 0.95f) p.Add(eye + " 缩放 " + (bone == null ? "（找不到）" : bone.localScale.ToString("0.000")));
                }
                report.Add(Line(p.Count == 0, "眨眼后两只眼都完全睁开（各轴缩放 ≥ 0.95）", p));

                // 11. 讲解中、爱心弹出时离开地点：同一帧闭嘴睁眼；再次出现时爱心已收回
                p = new List<string>();
                narration.Play();
                foreach (var s in WaitFor(h, () => SettledIn(a, "Talk") || InState(a, "Talk"), 4)) yield return s;
                a.SetInteger(DingdongGuide.WinVariantParam, 2);
                a.Play("Heart", DingdongGuide.GestureLayer, 0f);
                yield return TourEditorRegression.Seconds(0.6);
                Hide(h, h.door);
                yield return TourEditorRegression.Frames(1);
                if (g.MouthOpen != 0f || g.BlinkAmount != 0f) p.Add("隐藏后张嘴 " + g.MouthOpen + "、闭眼 " + g.BlinkAmount);
                yield return TourEditorRegression.Seconds(0.3);
                Show(h, h.door);
                yield return TourEditorRegression.Frames(3);
                float heartNow = h.guide.HeartBone != null ? h.guide.HeartBone.localScale.x : 1f;
                if (heartNow >= 0.01f) p.Add("再次出现时爱心缩放 " + heartNow.ToString("0.000"));
                report.Add(Line(p.Count == 0, "隐藏复位：说话、比爱心时离开地点，嘴巴和眼睛立即复位，再出现时没有残留的爱心", p));
            }
            finally { Cleanup(h); }
            yield return TourEditorRegression.Seconds(0.3);
        }

        // ------------------------------------------------------------ 任务 6：场景与迎接站位

        static string CheckScene()
        {
            var problems = new List<string>();
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ApplyTourGuideAvatar.RigPrefabPath);
            if (rigPrefab == null) return Line(false, "场景", new[] { "没有 " + ApplyTourGuideAvatar.RigPrefabPath });
            var oldChar = FindDeep(rigPrefab.transform, ApplyTourGuideAvatar.CharacterName);
            var dd = FindDeep(rigPrefab.transform, ApplyDingdongAvatar.ObjectName);
            if (oldChar == null || oldChar.gameObject.activeSelf) problems.Add("AvatarRig 里的 Character1 不存在或没停用");
            if (dd == null || !dd.gameObject.activeSelf || dd.GetComponent<DingdongGuide>() == null) problems.Add("AvatarRig 里没有启用的 Dingdong（带 DingdongGuide）");
            if (rigPrefab.GetComponentsInChildren<Animator>(false).Count(a => a.enabled) != 1) problems.Add("AvatarRig 里启用的 Animator 不是 1 个");
            var presenters = UnityEngine.Object.FindObjectsOfType<AvatarPresenter>(true);
            if (presenters.Length != 1) problems.Add("场景里 AvatarPresenter " + presenters.Length + " 个");
            else
            {
                var pr = presenters[0];
                if (pr.dingdong == null) problems.Add("presenter.dingdong 为空");
                if (pr.guide != null) problems.Add("presenter.guide 还指着 " + pr.guide.name);
                var smr = pr.dingdong != null ? pr.dingdong.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
                if (smr == null || pr.bodyRenderers.Length != 1 || pr.bodyRenderers[0] != smr) problems.Add("bodyRenderers 不是叮东的 1 个蒙皮网格");
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ApplyDingdongAvatar.PrefabPath);
                if (prefab != null)
                {
                    var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    try
                    {
                        inst.hideFlags = HideFlags.HideAndDontSave;
                        float minY, height;
                        ApplyDingdongAvatar.Measure(inst, out minY, out height);
                        if (Mathf.Abs(pr.modelHeight - height) > height * 0.01f) problems.Add("modelHeight=" + pr.modelHeight.ToString("0.000") + "，实测 " + height.ToString("0.000"));
                    }
                    finally { UnityEngine.Object.DestroyImmediate(inst); }
                }
            }
            return Line(problems.Count == 0, "场景：AvatarRig 里 Character1 停用、Dingdong 启用；AvatarPresenter 用叮东（guide 为空、bodyRenderers、modelHeight 与实测一致）", problems);
        }

        static Rect AvatarRect(AvatarPresenter pr)
        {
            float h = pr.heightDegrees, w = h * pr.widthRatio;
            return new Rect(pr.LastAzimuth - w * 0.5f, pr.LastElevation - h * 0.5f, w, h);
        }

        static bool Overlaps(Rect a, Rect b) { return a.xMax > b.xMin && a.xMin < b.xMax && a.yMax > b.yMin && a.yMin < b.yMax; }

        static string R(Rect r) { return "(" + r.xMin.ToString("0.0") + "～" + r.xMax.ToString("0.0") + "°, " + r.yMin.ToString("0.0") + "～" + r.yMax.ToString("0.0") + "°)"; }

        static IEnumerator RunGreet(List<string> report)
        {
            var pr = AvatarPresenter.Instance;
            var cam = Camera.main;
            var start = UnityEngine.Object.FindObjectOfType<SRTP.Tour.UI.ResearchStartPanel>(true);
            var hint = UnityEngine.Object.FindObjectOfType<SearchHint>(true);
            var door = TourTargetSimulator.EnabledObservers().FirstOrDefault(o => o.TargetName == "door8");
            if (pr == null || pr.dingdong == null || cam == null || start == null || hint == null || door == null)
            {
                report.Add(Line(false, "迎接 准备", new[] { "缺少 AvatarPresenter.dingdong / Camera.main / ResearchStartPanel / SearchHint / door8" }));
                yield break;
            }
            bool startWasActive = start.gameObject.activeSelf;
            float savedMaxAz = pr.maxAzimuthDegrees;
            // 完整回归 2026-10-21 第 2 次：前面的例程让 TourProgress.SuppressPopups 保持为真，选择卡不出现。照 ResearchTestKit 的做法临时关掉、结束还原。
            bool savedSuppress = TourProgress.SuppressPopups;
            // 完整回归 2026-10-22（地标识别回归）：前面的例程在压住弹窗时集齐了 4 站，完成总结在等弹窗放开；这里放开后它会盖住选择卡。
            // 例程期间把「总结已弹过」临时设为真（等待中的总结看到后不再弹出），结束还原。
            var progress = TourProgress.Instance;
            bool savedSummaryShown = progress != null && progress.Data != null && progress.Data.summaryShown;
            if (progress != null && progress.Data != null) progress.Data.summaryShown = true;
            TourProgress.SuppressPopups = false;
            var g = pr.dingdong;
            try
            {
                // 计数从清除地点之前开始：清除后选择卡先出来（叮东蹦出来迎接），再切到开始页时仍在迎接，不重复蹦
                bool wasGreeting = pr.GreetMode;
                int greets = g.GreetCount;
                foreach (var o in TourTargetSimulator.EnabledObservers()) TourTargetSimulator.SetStatus(o, Status.NO_POSE, SimDistance, SimWidth);
                if (PanelManager.Instance.CurrentId.Length > 0) PanelManager.Instance.CloseCurrent();
                // 前面的例程可能把讲解停在暂停处：「继续讲解」提示条会挡住选择卡（完整回归 2026-10-21 第 1 次）
                if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
                yield return TourEditorRegression.Seconds(0.3);

                // 1. 开始页
                var p = new List<string>();
                start.Show();
                yield return TourEditorRegression.Seconds(0.5);
                Rect zone;
                bool hasZone = TourViewZones.Angles(start.transform as RectTransform, cam.transform, out zone);
                var me = AvatarRect(pr);
                if (!pr.Shown || !pr.GreetMode) p.Add("没有进入迎接（Shown=" + pr.Shown + " GreetMode=" + pr.GreetMode + "）");
                if (!hasZone) p.Add("量不到开始页范围");
                else
                {
                    if (Overlaps(me, zone)) p.Add("与开始页重叠：叮东 " + R(me) + "，面板 " + R(zone));
                    if (pr.LastAzimuth >= zone.center.x) p.Add("不在面板左侧");
                }
                if (g.GreetCount != greets + (wasGreeting ? 0 : 1)) p.Add("GreetCount +" + (g.GreetCount - greets) + "（选择卡 → 开始页应共蹦 1 次）");
                if (pr.bubble != null && pr.bubble.Visible) p.Add("气泡显示着");
                report.Add(Line(p.Count == 0, "开始页：叮东在面板左侧迎接 " + R(me) + "，蹦出来挥手一次，不显示气泡", p));

                // 2. 选择卡（开始页关掉后普通导览、无地点）
                p = new List<string>();
                start.gameObject.SetActive(false);
                foreach (var s in WaitFor(g, () => hint.IsShowing && pr.GreetMode, 2)) yield return s;
                yield return TourEditorRegression.Seconds(0.4);
                hasZone = TourViewZones.Angles(hint.card.transform as RectTransform, cam.transform, out zone);
                me = AvatarRect(pr);
                if (!hint.IsShowing) p.Add("选择卡没出现（" + PickerBlockers() + "）");
                if (!pr.Shown || !pr.GreetMode) p.Add("没有进入迎接");
                if (hasZone && Overlaps(me, zone)) p.Add("与选择卡重叠：叮东 " + R(me) + "，卡 " + R(zone));
                if (hasZone && pr.LastAzimuth >= zone.center.x) p.Add("不在选择卡左侧");
                report.Add(Line(p.Count == 0, "选择卡：叮东在卡片左侧迎接 " + R(me), p));

                // 3. 迎接 → 地标：不闪到相机原点，再蹦一次，站到目标左侧
                p = new List<string>();
                greets = g.GreetCount;
                float minDist = float.MaxValue;
                TourTargetSimulator.SetStatus(door, Status.TRACKED, SimDistance, SimWidth);
                for (int i = 0; i < 20; i++)
                {
                    yield return TourEditorRegression.Frames(1);
                    if (pr.Shown) minDist = Mathf.Min(minDist, Vector3.Distance(g.transform.position, cam.transform.position));
                    if (!pr.GreetMode && pr.Current == door) break;
                }
                yield return TourEditorRegression.Frames(3);
                if (pr.GreetMode || pr.Current != door) p.Add("没有转到 door8（GreetMode=" + pr.GreetMode + "）");
                if (g.GreetCount != greets + 1) p.Add("GreetCount +" + (g.GreetCount - greets));
                if (minDist <= 0.3f) p.Add("过程中离相机只有 " + minDist.ToString("0.00") + " m");
                if (AvatarRect(pr).xMax > pr.LastTargetLeft) p.Add("压住目标图像");
                report.Add(Line(p.Count == 0, "迎接 → 地标：从面板旁蹦到地标左侧（离相机最近 " + minDist.ToString("0.00") + " m）", p));

                // 4. 离开地点：选择卡回来，叮东回到迎接位置
                p = new List<string>();
                TourTargetSimulator.SetStatus(door, Status.NO_POSE, SimDistance, SimWidth);
                foreach (var s in WaitFor(g, () => hint.IsShowing && pr.GreetMode, 2)) yield return s;
                if (!pr.GreetMode || !pr.Shown) p.Add("离开地点后没回到迎接（Shown=" + pr.Shown + "；" + PickerBlockers() + "）");
                report.Add(Line(p.Count == 0, "离开地点：选择卡出现，叮东回到迎接位置", p));

                // 5. 放不下：左边只剩 10°，改站面板下方左侧
                p = new List<string>();
                pr.maxAzimuthDegrees = 10f;
                yield return TourEditorRegression.Seconds(0.2);
                hasZone = TourViewZones.Angles(hint.card.transform as RectTransform, cam.transform, out zone);
                me = AvatarRect(pr);
                if (hasZone && Overlaps(me, zone)) p.Add("与选择卡重叠：叮东 " + R(me) + "，卡 " + R(zone));
                if (hasZone && me.yMax > zone.yMin + 0.01f) p.Add("没有站到卡片下方");
                report.Add(Line(p.Count == 0, "放不下：左侧只有 10° 时站到卡片下方 " + R(me), p));

                // 6. 打开面板（选择卡收起）且没有地点：叮东隐藏
                p = new List<string>();
                pr.maxAzimuthDegrees = savedMaxAz;
                PanelManager.Instance.OnNavClicked(PanelManager.SettingsId);
                foreach (var s in WaitFor(g, () => !pr.Shown, 2)) yield return s;
                if (pr.Shown) p.Add("面板打开、选择卡收起后叮东还在");
                report.Add(Line(p.Count == 0, "没有地点且选择卡 / 开始页都不显示时隐藏", p));
            }
            finally
            {
                pr.maxAzimuthDegrees = savedMaxAz;
                TourProgress.SuppressPopups = savedSuppress;
                if (progress != null && progress.Data != null) progress.Data.summaryShown = savedSummaryShown;
                if (PanelManager.Instance.CurrentId.Length > 0) PanelManager.Instance.CloseCurrent();
                start.gameObject.SetActive(startWasActive);
                foreach (var o in TourTargetSimulator.EnabledObservers()) TourTargetSimulator.SetStatus(o, Status.NO_POSE, SimDistance, SimWidth);
            }
            yield return TourEditorRegression.Seconds(0.3);
        }

        /// <summary>选择卡出现的条件（同 SearchHint.Update），失败时写进报告。</summary>
        static string PickerBlockers()
        {
            var context = AppContext.I;
            return "地点=" + (context != null ? context.CurrentLocationId : "?") + " 面板=" + (PanelManager.Instance != null ? PanelManager.Instance.CurrentId : "?")
                + " 继续讲解提示=" + NarrationResumePrompt.Showing + " SuppressPopups=" + TourProgress.SuppressPopups
                + " 讲解=" + NarrationPlayback.State + " PickerAllowed=" + SRTP.Tour.Research.ResearchFlow.PickerAllowed
                + " 练习=" + (SRTP.Tour.Research.ResearchSession.Current != null && SRTP.Tour.Research.ResearchSession.Current.IsPractice);
        }

        static IEnumerable<object> WaitFor(DingdongGuide g, Func<bool> condition, double timeout)
        {
            double until = EditorApplication.timeSinceStartup + timeout;
            while (!condition() && EditorApplication.timeSinceStartup < until) yield return TourEditorRegression.Frames(1);
        }

        public static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform child in root)
            {
                var found = FindDeep(child, name);
                if (found != null) return found;
            }
            return null;
        }
    }
}
#endif
