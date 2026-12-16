#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using SRTP.Tour.Dev;
using SRTP.Tour.UI;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Vuforia;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 7 登记到一键回归里的检查：
    /// - 静态：TourGuide.controller 保留原有参数和状态（Wave / Pickup / Win、Grounded、MoveSpeed、Movement）并新增 Talk / Point / Idle 变体，
    ///   手势层开 IK Pass；FreeAnimations.controller 没被改；旧版数字人使用的动作是 Humanoid；场景里只有 1 个 AvatarPresenter、1 个启用的 Character1，
    ///   22 个旧 Character1 停用但还在；15 个启用目标各有 1 个 AvatarAnchor；数字人里没有 Canvas、不投射阴影；
    /// - 依次识别 15 个目标：数字人始终只有 1 个处于显示状态，挂在当前目标的 AvatarAnchor 上，出现时 Wave，站在目标左侧、不挡目标图像；
    ///   EXTENDED_TRACKED 保持，NO_POSE 隐藏；两个目标同时识别时跟最新的，当前目标丢失时转到另一个还看得见的目标；
    /// - 讲解：开始时 Point（朝目标那一侧的手）再进入 Talk，暂停回到 Idle、继续回到 Talk（不再 Point），播完回到 Idle，重播再 Point；
    ///   字幕气泡显示当前句、随字幕换句、不用 Canvas、在头顶上方、不压住面板区和状态条，讲解结束后隐藏；
    /// - 看向用户：OnAnimatorIK 在调用，权重 0.6；开、关看向用户时头部朝向与相机方向的夹角对比；
    /// - 站位：屏幕测试档（0.283 m、0.5 m）在目标左侧；真实建筑档（20 m、15 m）改为站在用户前方 2.5 m、偏向目标；
    ///   有面板打开时让开中央面板区；
    /// - Play Mode 全程 Console 没有 Animator 相关的警告或错误。
    /// 菜单 SRTP/编辑器回归/数字人导游检查（静态）可以在 Edit Mode 下单独跑静态部分。
    /// </summary>
    static class TourTask7Checks
    {
        const float SimDistance = 0.5f, SimWidth = 0.283f;
        const float FarSimDistance = 15f, FarSimWidth = 20f;
        /// <summary>FreeAnimations.controller 在任务 7 开始前的 SHA-256（D:\SRTP_pico_backups\任务7_20261004_104936）。</summary>
        const string SourceControllerSha256 = "a35dbbd5afbc30118abcfc0cbc75b1f4da3ac0dd0a1c31c04a26f4d9a9d3eca3";
        static readonly string[] ShotTargets = { "door8", "hall11", "mei11", "qian2" };
        static readonly string[] AnimatorKeywords = { "Animator", "animator", "AnimationClip", "Avatar", "avatar", "[GuideAvatar]", "humanoid", "Humanoid", "Parameter '" };

        static readonly List<string> animatorLogs = new List<string>();
        static bool listening;

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("任务7 数字人导游", Run);
            // Animator 警告可能在任何时候出现（例如进入 Play Mode 时控制器参数对不上），从 Play Mode 一开始就记录。
            if (!listening)
            {
                listening = true;
                Application.logMessageReceived += OnLog;
                EditorApplication.playModeStateChanged += change =>
                {
                    if (change == PlayModeStateChange.ExitingEditMode || change == PlayModeStateChange.EnteredPlayMode) lock (animatorLogs) animatorLogs.Clear();
                };
            }
        }

        static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type == LogType.Log || !Application.isPlaying) return;
            string first = (condition ?? "").Split('\n')[0];
            if (AnimatorKeywords.Any(k => first.IndexOf(k, StringComparison.Ordinal) >= 0))
                lock (animatorLogs) animatorLogs.Add(type + ": " + first);
        }

        [MenuItem("SRTP/编辑器回归/数字人导游检查（静态）")]
        static void StaticMenu()
        {
            var lines = StaticLines();
            Debug.Log("[TourTask7Checks] " + (lines.Any(l => l.StartsWith("FAIL ")) ? "FAIL" : "PASS") + "\n" + string.Join("\n", lines));
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "任务7 " + title, problems);
        }

        // ------------------------------------------------------------------ 公共小工具

        sealed class Rig
        {
            public AvatarPresenter presenter;
            public DingdongGuide guide;   // 叮东吉祥物（2026-10-20）起，数字人是叮东
            public Animator animator;
            public AvatarSpeechBubble bubble;
            public List<ObserverBehaviour> observers;
            public Transform head;
        }

        static Rig FindRig(List<string> report)
        {
            var rig = new Rig
            {
                presenter = AvatarPresenter.Instance,
                observers = TourTargetSimulator.EnabledObservers().OrderBy(o => o.TargetName, StringComparer.Ordinal).ToList(),
                head = Camera.main != null ? Camera.main.transform : null,
            };
            if (rig.presenter != null)
            {
                rig.guide = rig.presenter.dingdong;
                rig.bubble = rig.presenter.bubble;
                rig.animator = rig.guide != null ? rig.guide.Animator : null;
            }
            if (rig.presenter == null || rig.guide == null || rig.animator == null || rig.bubble == null || rig.head == null)
            {
                report.Add(Line(false, "运行时", new[] { "缺少 AvatarPresenter.dingdong / Animator / 气泡 / Camera.main" }));
                return null;
            }
            return rig;
        }

        static ObserverBehaviour Target(Rig rig, string name)
        {
            return rig.observers.FirstOrDefault(o => o.TargetName == name);
        }

        static void LoseAll(Rig rig)
        {
            foreach (var o in rig.observers) TourTargetSimulator.SetStatus(o, Status.NO_POSE, SimDistance, SimWidth);
        }

        static bool InState(Animator animator, int layer, string state)
        {
            if (animator.GetCurrentAnimatorStateInfo(layer).IsName(state)) return true;
            return animator.IsInTransition(layer) && animator.GetNextAnimatorStateInfo(layer).IsName(state);
        }

        /// <summary>第 1 层已经稳定在 state（不在过渡中）。</summary>
        static bool SettledIn(Animator animator, int layer, string state)
        {
            return !animator.IsInTransition(layer) && animator.GetCurrentAnimatorStateInfo(layer).IsName(state);
        }

        static string GestureName(Animator animator)
        {
            return TourDingdongChecks.GestureName(animator);
        }

        /// <summary>叮东吉祥物（2026-10-20）：没有地点时叮东可能在选择卡旁迎接（GreetMode），原来的「隐藏」改为「不在任何目标上」。</summary>
        static bool OnTarget(Rig rig) { return rig.presenter.Shown && !rig.presenter.GreetMode; }

        /// <summary>AvatarRig 收回在 AvatarPresenter 下：直接挂着（隐藏），或挂在它的 GreetAnchor 子物体上（迎接）。</summary>
        static bool AtHome(Rig rig)
        {
            var parent = rig.presenter.rig.parent;
            return parent == rig.presenter.transform || (rig.presenter.GreetMode && parent != null && parent.parent == rig.presenter.transform);
        }

        /// <summary>场景里正在显示的数字人：激活且启用的蒙皮网格，按所属 Animator 归组。</summary>
        static List<Animator> VisibleAvatars()
        {
            return UnityEngine.Object.FindObjectsOfType<SkinnedMeshRenderer>()
                .Where(s => s.enabled && s.gameObject.activeInHierarchy)
                .Select(s => s.GetComponentInParent<Animator>())
                .Where(a => a != null).Distinct().ToList();
        }

        const int SilhouetteLayer = 30;   // 未命名、场景里没有物体用的层（31 是 MRTK 的 Spatial Awareness），只在量剪影的这一瞬间借用
        const int SilhouetteSize = 1024;
        const float SilhouetteFov = 100f;

        /// <summary>
        /// 数字人在相机坐标系里的方位角 / 仰角范围（度），按实际看到的轮廓量：
        /// 把数字人的渲染器临时放到空闲的层上，用与 ARCamera 同位姿、视场角 100° 的相机只渲染这一层，
        /// 取有像素的范围，再按针孔模型换算成角度（像素横坐标 ∝ tan 方位角，与 LandmarkTitleCard.Azimuth 的定义一致）。
        /// 不用包围盒：蒙皮网格的包围盒带余量，在 0.5 m 这么近的距离还会多算出约 3°。
        /// </summary>
        static Rect AvatarAngles(Rig rig)
        {
            var renderers = rig.presenter.bodyRenderers.Where(r => r != null).ToArray();
            var layers = renderers.Select(r => r.gameObject.layer).ToArray();
            var go = new GameObject("Task7SilhouetteCamera") { hideFlags = HideFlags.HideAndDontSave };
            var target = RenderTexture.GetTemporary(SilhouetteSize, SilhouetteSize, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var texture = new Texture2D(SilhouetteSize, SilhouetteSize, TextureFormat.RGBA32, false);
            var active = RenderTexture.active;
            try
            {
                foreach (var r in renderers) r.gameObject.layer = SilhouetteLayer;
                var cam = go.AddComponent<Camera>();
                cam.enabled = false;
                cam.transform.SetPositionAndRotation(rig.head.position, rig.head.rotation);
                cam.fieldOfView = SilhouetteFov;
                cam.aspect = 1f;
                cam.nearClipPlane = 0.01f;
                cam.farClipPlane = 100f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.cullingMask = 1 << SilhouetteLayer;
                cam.stereoTargetEye = StereoTargetEyeMask.None;
                cam.targetTexture = target;
                cam.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, SilhouetteSize, SilhouetteSize), 0, 0);
                cam.targetTexture = null;
            }
            finally
            {
                for (int i = 0; i < renderers.Length; i++) renderers[i].gameObject.layer = layers[i];
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(target);
                UnityEngine.Object.DestroyImmediate(go);
            }
            var pixels = texture.GetPixels32();
            UnityEngine.Object.DestroyImmediate(texture);
            int minX = int.MaxValue, maxX = -1, minY = int.MaxValue, maxY = -1;
            for (int y = 0; y < SilhouetteSize; y++)
                for (int x = 0; x < SilhouetteSize; x++)
                {
                    var c = pixels[y * SilhouetteSize + x];
                    if (c.r + c.g + c.b + c.a <= 4) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            if (maxX < 0) return new Rect(0f, 0f, 0f, 0f);
            float focal = SilhouetteSize * 0.5f / Mathf.Tan(SilhouetteFov * 0.5f * Mathf.Deg2Rad);
            Func<float, float> angle = pixel => Mathf.Atan((pixel - SilhouetteSize * 0.5f) / focal) * Mathf.Rad2Deg;
            return Rect.MinMaxRect(angle(minX), angle(minY), angle(maxX + 1), angle(maxY + 1));
        }

        /// <summary>按锚点缩放算出的数字人身高（度）。</summary>
        static float HeightDegrees(Rig rig)
        {
            var anchor = rig.presenter.rig.parent;
            float worldHeight = anchor.lossyScale.y * rig.presenter.modelHeight;
            Vector3 feet = anchor.position;
            Vector3 middle = feet + rig.head.up * worldHeight * 0.5f;
            float distance = Vector3.Distance(middle, rig.head.position);
            return 2f * Mathf.Atan(worldHeight * 0.5f / distance) * Mathf.Rad2Deg;
        }

        /// <summary>数字人身体朝向与"朝向相机"之间的水平夹角（度）。</summary>
        static float FacingDegrees(Rig rig)
        {
            var anchor = rig.presenter.rig.parent;
            Vector3 up = rig.head.up;
            Vector3 toCamera = Vector3.ProjectOnPlane(rig.head.position - anchor.position, up);
            Vector3 forward = Vector3.ProjectOnPlane(rig.guide.transform.forward, up);
            return Vector3.Angle(forward, toCamera);
        }

        static string F(float v) { return v.ToString("0.0"); }

        // ------------------------------------------------------------------ 主流程

        static IEnumerator Run(List<string> report)
        {
            report.AddRange(StaticLines());
            var rig = FindRig(report);
            if (rig == null) yield break;

            if (PanelManager.Instance != null) PanelManager.Instance.CloseCurrent();
            if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
            LoseAll(rig);
            yield return TourEditorRegression.Seconds(0.4);

            var runtime = new List<string>();
            if (GuideAvatarController.SharedAnimator != rig.animator) runtime.Add("GuideAvatarController.SharedAnimator 不是 AvatarRig 的 Animator");
            if (rig.presenter.ObserverCount != rig.observers.Count) runtime.Add("AvatarPresenter 管理的目标 " + rig.presenter.ObserverCount + " 个，启用的目标 " + rig.observers.Count + " 个");
            if (OnTarget(rig)) runtime.Add("未识别时数字人站在目标上");
            if (!AtHome(rig)) runtime.Add("未识别时 AvatarRig 不在 AvatarPresenter 下（也不在迎接用的 GreetAnchor 下）");
            report.Add(Line(runtime.Count == 0, "运行时：GuideAvatarController 驱动共用数字人；未识别时不显示（管理 " + rig.presenter.ObserverCount + " 个目标）", runtime));

            var steps = new[] { Sequential(report, rig), Switching(report, rig), Narration(report, rig), LookAt(report, rig), Profiles(report, rig), PanelAvoid(report, rig), IdleVariants(report, rig) };
            foreach (var step in steps)
            {
                while (step.MoveNext()) yield return step.Current;
                if (PanelManager.Instance != null) PanelManager.Instance.CloseCurrent();
                if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
                rig.guide.lookAtUser = true;
                LoseAll(rig);
                yield return TourEditorRegression.Seconds(0.3);
            }

            List<string> logs;
            lock (animatorLogs) logs = animatorLogs.Distinct().ToList();
            report.Add(Line(logs.Count == 0, "Play Mode 全程 Console 没有 Animator 相关的警告或错误", logs));
            TargetFoundFeedback.ResetCooldowns();
        }

        // ------------------------------------------------------------------ 静态检查

        public static List<string> StaticLines()
        {
            var lines = new List<string>();

            // 原控制器没被改
            string hash = "";
            try
            {
                using (var sha = SHA256.Create())
                    hash = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(ApplyTourGuideAvatar.SourceControllerPath))).Replace("-", "").ToLowerInvariant();
            }
            catch (Exception e) { hash = "读取失败：" + e.Message; }
            lines.Add(Line(hash == SourceControllerSha256, "FreeAnimations.controller 未被修改（SHA-256 与任务 7 开工前一致）", new[] { hash }));

            // 控制器内容
            var problems = new List<string>();
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ApplyTourGuideAvatar.ControllerPath);
            if (controller == null) problems.Add("没有 " + ApplyTourGuideAvatar.ControllerPath);
            else
            {
                var expected = new Dictionary<string, AnimatorControllerParameterType>
                {
                    { "Wave", AnimatorControllerParameterType.Trigger }, { "Pickup", AnimatorControllerParameterType.Trigger }, { "Win", AnimatorControllerParameterType.Trigger },
                    { "Grounded", AnimatorControllerParameterType.Bool }, { "MoveSpeed", AnimatorControllerParameterType.Float },
                    { TourGuideAvatar.TalkParam, AnimatorControllerParameterType.Bool }, { TourGuideAvatar.PointParam, AnimatorControllerParameterType.Trigger },
                    { TourGuideAvatar.PointMirrorParam, AnimatorControllerParameterType.Bool }, { TourGuideAvatar.IdleVariantParam, AnimatorControllerParameterType.Float },
                };
                foreach (var e in expected)
                {
                    var p = controller.parameters.FirstOrDefault(x => x.name == e.Key);
                    if (p == null || p.type != e.Value) problems.Add("参数 " + e.Key + "(" + e.Value + ") " + (p == null ? "缺失" : "类型=" + p.type));
                }
                if (controller.layers.Length != 2) problems.Add("层数=" + controller.layers.Length);
                else
                {
                    var baseLayer = controller.layers[0].stateMachine;
                    var gesture = controller.layers[1].stateMachine;
                    var baseStates = baseLayer.states.Select(s => s.state.name).ToList();
                    var gestureStates = gesture.states.Select(s => s.state.name).ToList();
                    foreach (var name in new[] { "Movement", "Jump", "Midair", "Land" }) if (!baseStates.Contains(name)) problems.Add("第 0 层缺状态 " + name);
                    foreach (var name in new[] { "Empty", "Wave", "Pickup", "victory", TourGuideAvatar.TalkStateName, TourGuideAvatar.PointStateName }) if (!gestureStates.Contains(name)) problems.Add("第 1 层缺状态 " + name);
                    if (baseLayer.defaultState == null || baseLayer.defaultState.name != "Movement") problems.Add("第 0 层默认状态=" + (baseLayer.defaultState != null ? baseLayer.defaultState.name : "空"));
                    if (!controller.layers[1].iKPass) problems.Add("第 1 层（手势层）没有开 IK Pass");
                    if (controller.layers[0].iKPass) problems.Add("第 0 层也开了 IK Pass（注视会叠加两次）");
                    foreach (var trigger in new[] { "Wave", "Pickup", "Win" })
                        if (!gesture.anyStateTransitions.Any(t => t.conditions.Any(c => c.parameter == trigger && c.mode == AnimatorConditionMode.If))) problems.Add("Any State 上没有 " + trigger + " 触发的转换");
                    var movement = baseLayer.states.Select(s => s.state).FirstOrDefault(s => s.name == "Movement");
                    var tree = movement != null ? movement.motion as BlendTree : null;
                    var idle = tree != null ? tree.children.Where(c => Mathf.Abs(c.threshold) < 1e-4f).Select(c => c.motion).FirstOrDefault() as BlendTree : null;
                    if (idle == null) problems.Add("Movement 混合树里没有 Idle 子混合树");
                    else
                    {
                        var names = idle.children.Select(c => c.motion != null ? c.motion.name : "空").ToArray();
                        if (!names.SequenceEqual(ApplyTourGuideAvatar.LegacyIdleClipNames)) problems.Add("Idle 变体=" + string.Join("、", names));
                        if (idle.blendParameter != TourGuideAvatar.IdleVariantParam) problems.Add("Idle 混合参数=" + idle.blendParameter);
                    }
                    var talk = gesture.states.Select(s => s.state).FirstOrDefault(s => s.name == TourGuideAvatar.TalkStateName);
                    var talkClip = talk != null ? talk.motion as AnimationClip : null;
                    if (talkClip == null || !talkClip.isLooping) problems.Add("Talk 不是循环动作");
                    var point = gesture.states.Select(s => s.state).FirstOrDefault(s => s.name == TourGuideAvatar.PointStateName);
                    if (point == null || !point.mirrorParameterActive || point.mirrorParameter != TourGuideAvatar.PointMirrorParam) problems.Add("Point 没有用 PointMirror 控制镜像");
                    var clips = controller.animationClips;
                    var nonHuman = clips.Where(c => !c.humanMotion).Select(c => c.name).ToList();
                    if (nonHuman.Count > 0) problems.Add("非 Humanoid 动作：" + string.Join("、", nonHuman));
                }
            }
            lines.Add(Line(problems.Count == 0, "TourGuide.controller：保留 Wave / Pickup / Win、Grounded、MoveSpeed 和 Movement 等原有状态，新增 Talk（循环）、Point（可镜像）、3 种 Idle，手势层开 IK Pass", problems));

            // 检查旧版数字人控制器所需的公共依赖包动作。
            problems = new List<string>();
            foreach (var path in new[] { ApplyTourGuideAvatar.IdlePath, ApplyTourGuideAvatar.PointingPath })
            {
                var clip = ApplyTourGuideAvatar.LoadClip(path);
                if (clip == null) problems.Add(path + " 缺失");
                else if (!clip.humanMotion) problems.Add(Path.GetFileName(path) + " 不是 Humanoid");
            }
            lines.Add(Line(problems.Count == 0, "旧版数字人待机和手势片段采用 Humanoid Rig", problems));

            // 场景
            problems = new List<string>();
            var presenters = UnityEngine.Object.FindObjectsOfType<AvatarPresenter>(true);
            if (presenters.Length != 1) problems.Add("AvatarPresenter " + presenters.Length + " 个");
            var characters = UnityEngine.Object.FindObjectsOfType<Animator>(true).Where(a => a.gameObject.name == ApplyTourGuideAvatar.CharacterName).ToList();
            var activeCharacters = characters.Where(a => a.gameObject.activeSelf && a.gameObject.activeInHierarchy).ToList();
            var presenter = presenters.FirstOrDefault();
            // A/C 实验（2026-10-16）：数字人出现时 AvatarRig 挂在目标的 AvatarAnchor 下（设计如此），按「AvatarRig 里的 1 个」检查，
            // 不要求此刻 rig 在 AvatarPresenter 物体下（前一个例程结束时还选着地点、例程顺序变了时会误报）。
            var home = presenter != null && presenter.rig != null ? presenter.rig : (presenter != null ? presenter.transform : null);
            // 叮东吉祥物（2026-10-20）：AvatarRig 里的 Character1 停用（还在），启用的数字人是叮东。
            if (characters.Count != 1 || activeCharacters.Count != 0 || presenter == null || !characters[0].transform.IsChildOf(home))
                problems.Add("Character1 " + characters.Count + " 个、启用 " + activeCharacters.Count + " 个（应为 AvatarRig 里停用的 1 个）");
            var old = characters.Where(a => presenter == null || !a.transform.IsChildOf(home)).ToList();
            // 任务 8 补充（用户 2026-10-04 决定）：任务 7 停用的 22 个旧副本已删除，场景里只剩 AvatarRig 里的那个。
            if (old.Count != 0) problems.Add("还有旧 Character1 " + old.Count + " 个（应已删除）：" + string.Join("、", old.Select(a => TourLandmarkRules.PathOf(a.transform))));
            if (presenter != null)
            {
                if (presenter.rig == null || presenter.dingdong == null || presenter.bubble == null) problems.Add("AvatarPresenter 引用不全");
                else
                {
                    var animator = presenter.dingdong.GetComponent<Animator>();
                    if (animator == null || animator.runtimeAnimatorController == null || animator.runtimeAnimatorController.name != "Dingdong") problems.Add("数字人的控制器不是 Dingdong");
                    if (presenter.rig.GetComponentsInChildren<Canvas>(true).Length > 0) problems.Add("数字人里有 Canvas");
                    var shadow = presenter.rig.GetComponentsInChildren<Renderer>(true).Where(r => r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off).Select(r => r.name).ToList();
                    if (shadow.Count > 0) problems.Add("投射阴影：" + string.Join("、", shadow));
                    if (!Application.isPlaying && PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(presenter.rig.gameObject) != ApplyTourGuideAvatar.RigPrefabPath) problems.Add("AvatarRig 不是预制体实例");
                    if (presenter.bodyRenderers.Length == 0 || presenter.bodyRenderers.Any(r => r == null || r.transform.IsChildOf(presenter.bubble.transform))) problems.Add("bodyRenderers 不对");
                    if (presenter.dingdong.idleVariantCount != 3) problems.Add("idleVariantCount=" + presenter.dingdong.idleVariantCount);
                    if (!presenter.dingdong.lookAtUser) problems.Add("没开看向用户");
                }
            }
            var images = UnityEngine.Object.FindObjectsOfType<ImageTargetBehaviour>(true).Where(o => !string.IsNullOrEmpty(o.TargetName)).ToList();
            var enabled = images.Where(o => o.isActiveAndEnabled).ToList();
            foreach (var image in enabled)
            {
                int anchors = image.transform.Cast<Transform>().Count(c => c.name == AvatarPresenter.AnchorName);
                if (anchors != 1) problems.Add(image.TargetName + " 的 AvatarAnchor " + anchors + " 个");
            }
            lines.Add(Line(problems.Count == 0, "场景：1 个 AvatarPresenter、叮东是启用的数字人、Character1 只剩 AvatarRig 里停用的 1 个，" + enabled.Count + " 个启用目标各有 1 个 AvatarAnchor，数字人里没有 Canvas、不投射阴影", problems));
            return lines;
        }

        // ------------------------------------------------------------------ 依次识别

        static IEnumerator Sequential(List<string> report, Rig rig)
        {
            var problems = new List<string>();
            var waveMissing = new List<string>();
            var placement = new List<string>();
            float minGap = float.MaxValue, minHeight = float.MaxValue, maxHeight = 0f, maxFacing = 0f;
            foreach (var observer in rig.observers)
            {
                TourTargetSimulator.SetStatus(observer, Status.TRACKED, SimDistance, SimWidth);
                bool waved = false;
                for (int i = 0; i < 20 && !waved; i++)
                {
                    yield return TourEditorRegression.Frames(1);
                    waved = InState(rig.animator, DingdongGuide.GestureLayer, "Greet");
                }
                if (!waved) waveMissing.Add(observer.TargetName + "（" + GestureName(rig.animator) + "）");

                var visible = VisibleAvatars();
                var anchor = observer.transform.Find(AvatarPresenter.AnchorName);
                if (visible.Count != 1 || visible[0] != rig.animator) problems.Add(observer.TargetName + " TRACKED：显示中的数字人 " + visible.Count + " 个");
                if (rig.presenter.Current != observer || rig.presenter.rig.parent != anchor) problems.Add(observer.TargetName + " TRACKED：数字人不在它的 AvatarAnchor 上（在 " + TourLandmarkRules.PathOf(rig.presenter.rig.parent) + "）");
                if (rig.presenter.bodyRenderers.Any(r => !r.enabled)) problems.Add(observer.TargetName + "：数字人的渲染器没开");
                if (rig.presenter.FarMode) problems.Add(observer.TargetName + "：屏幕测试档进入了远处模式");

                var angles = AvatarAngles(rig);
                float gap = rig.presenter.LastTargetLeft - angles.xMax;
                minGap = Mathf.Min(minGap, gap);
                float height = HeightDegrees(rig);
                minHeight = Mathf.Min(minHeight, height); maxHeight = Mathf.Max(maxHeight, height);
                float facing = FacingDegrees(rig);
                maxFacing = Mathf.Max(maxFacing, Mathf.Abs(facing - rig.presenter.turnTowardTarget));
                if (gap < 0f) placement.Add(observer.TargetName + " 压住目标图像（数字人右沿 " + F(angles.xMax) + "°，目标左沿 " + F(rig.presenter.LastTargetLeft) + "°）");
                if (rig.presenter.LastElevation >= rig.presenter.LastTargetElevation) placement.Add(observer.TargetName + " 中心不低于目标中心");
                if (Mathf.Abs(height - rig.presenter.heightDegrees) > 0.2f) placement.Add(observer.TargetName + " 身高 " + F(height) + "°");
                if (Mathf.Abs(facing - rig.presenter.turnTowardTarget) > 2f) placement.Add(observer.TargetName + " 朝向偏离 " + F(facing) + "°");

                TourTargetSimulator.SetStatus(observer, Status.EXTENDED_TRACKED, SimDistance, SimWidth);
                yield return TourEditorRegression.Frames(2);
                if (!rig.presenter.Shown || rig.presenter.Current != observer || VisibleAvatars().Count != 1) problems.Add(observer.TargetName + " EXTENDED_TRACKED：数字人没有保持显示");

                TourTargetSimulator.SetStatus(observer, Status.NO_POSE, SimDistance, SimWidth);
                yield return TourEditorRegression.Frames(2);
                if (OnTarget(rig)) problems.Add(observer.TargetName + " NO_POSE：数字人还站在目标上");
                if (!AtHome(rig)) problems.Add(observer.TargetName + " NO_POSE：AvatarRig 没有收回");
                if (anchor != null && anchor.GetComponentsInChildren<Renderer>(false).Any(r => r.enabled)) problems.Add(observer.TargetName + " NO_POSE：锚点下还有显示中的渲染器");
            }
            report.Add(Line(problems.Count == 0, "依次识别 " + rig.observers.Count + " 个目标：数字人始终只有 1 个处于显示状态，挂在当前目标的 AvatarAnchor 上；EXTENDED_TRACKED 保持，NO_POSE 隐藏并收回", problems));
            report.Add(Line(waveMissing.Count == 0, "依次识别：每次出现都打招呼（第 1 层进入 Wave）", waveMissing));
            report.Add(Line(placement.Count == 0, "屏幕测试档站位：在目标左侧、不压目标图像（与目标左沿最小间隔 " + F(minGap) + "°），中心低于目标中心，身高 " + F(minHeight) + "°～" + F(maxHeight)
                + "°，面向用户并朝目标转 " + rig.presenter.turnTowardTarget + "°（偏差 ≤ " + F(maxFacing) + "°）", placement));
        }

        // ------------------------------------------------------------------ 同时识别与切换

        static IEnumerator Switching(List<string> report, Rig rig)
        {
            var a = Target(rig, "door8");
            var b = Target(rig, "hall11");
            if (a == null || b == null) { report.Add(Line(false, "目标切换", new[] { "缺少 door8 / hall11" })); yield break; }
            var problems = new List<string>();
            var anchorA = a.transform.Find(AvatarPresenter.AnchorName);
            var anchorB = b.transform.Find(AvatarPresenter.AnchorName);

            TourTargetSimulator.SetStatus(a, Status.TRACKED, SimDistance, SimWidth);
            yield return TourEditorRegression.Frames(2);
            TourTargetSimulator.SetStatus(b, Status.TRACKED, SimDistance, SimWidth); // door8 仍在识别中
            yield return TourEditorRegression.Frames(2);
            if (rig.presenter.rig.parent != anchorB || VisibleAvatars().Count != 1) problems.Add("door8 识别中再识别 hall11：数字人没有转到 hall11（在 " + TourLandmarkRules.PathOf(rig.presenter.rig.parent) + "，显示 " + VisibleAvatars().Count + " 个）");
            TourTargetSimulator.SetStatus(a, Status.EXTENDED_TRACKED, SimDistance, SimWidth);
            TourTargetSimulator.SetStatus(a, Status.TRACKED, SimDistance, SimWidth); // 旧目标 EXTENDED → TRACKED 不算"新识别"
            yield return TourEditorRegression.Frames(2);
            if (rig.presenter.rig.parent != anchorB) problems.Add("door8 EXTENDED→TRACKED 把数字人抢回去了");
            TourTargetSimulator.SetStatus(b, Status.NO_POSE, SimDistance, SimWidth);
            yield return TourEditorRegression.Frames(2);
            if (rig.presenter.rig.parent != anchorA || !rig.presenter.Shown || VisibleAvatars().Count != 1) problems.Add("hall11 丢失后没有转回仍在识别的 door8");
            if (anchorB.GetComponentsInChildren<Renderer>(false).Any(r => r.enabled)) problems.Add("hall11 的锚点下还有显示中的渲染器");
            TourTargetSimulator.SetStatus(a, Status.NO_POSE, SimDistance, SimWidth);
            yield return TourEditorRegression.Frames(2);
            if (OnTarget(rig)) problems.Add("两个目标都丢失后数字人还站在目标上");
            report.Add(Line(problems.Count == 0, "两个目标同时识别：数字人跟最新识别的目标；它丢失时转回另一个还看得见的目标；都丢失后隐藏；始终只有 1 个在显示", problems));
        }

        // ------------------------------------------------------------------ 讲解：Point → Talk → Idle，字幕气泡

        static IEnumerator Narration(List<string> report, Rig rig)
        {
            var door = Target(rig, "door8");
            var manager = NarrationManager.Instance;
            var track = SubtitleTrack.Instance;
            if (door == null || manager == null || manager.audioSource == null || track == null) { report.Add(Line(false, "讲解动作", new[] { "缺少 door8 / NarrationManager / SubtitleTrack" })); yield break; }
            var animator = rig.animator;
            var source = manager.audioSource;
            const int gesture = DingdongGuide.GestureLayer;

            TourTargetSimulator.SetStatus(door, Status.TRACKED, SimDistance, SimWidth);
            for (int i = 0; i < 60 && !SettledIn(animator, gesture, "Empty"); i++) yield return TourEditorRegression.Seconds(0.1); // 等打招呼结束
            yield return TourEditorRegression.Seconds(0.3);

            var problems = new List<string>();
            int starts = rig.guide.NarrationStarts;
            string shotDir = TourEditorRegression.CurrentShotDir != null ? TourEditorRegression.CurrentShotDir + "/连续截图_door8_讲解" : null;
            int shot = 0;
            if (shotDir != null) report.Add("INFO E4 " + TourScreenshot.Capture(shotDir, (shot++).ToString("00") + "_讲解前", 50f, 1280, 720));

            // 1. 开始讲解：Point（左手，目标在数字人左侧）→ Talk
            PanelManager.Instance.OnNavClicked(PanelManager.NarrationId); // 与用户操作相同：打开讲解面板并播放
            bool pointed = false, mirrored = false, talked = false;
            var timeline = new List<string>();
            string lastState = "";
            double deadline = EditorApplication.timeSinceStartup + 6;
            double nextShot = EditorApplication.timeSinceStartup + 0.4;
            double talkUntil = double.MaxValue; // 带截图时进入 Talk 后再连续截 2 s
            while (EditorApplication.timeSinceStartup < deadline && EditorApplication.timeSinceStartup < talkUntil)
            {
                yield return TourEditorRegression.Frames(1);
                if (InState(animator, gesture, DingdongGuide.PointStateName)) { pointed = true; mirrored = animator.GetBool(DingdongGuide.PointMirrorParam); }
                if (!talked && SettledIn(animator, gesture, DingdongGuide.TalkStateName))
                {
                    talked = true;
                    talkUntil = shotDir != null ? EditorApplication.timeSinceStartup + 2.0 : 0;
                    deadline += 2;
                }
                string state = GestureName(animator);
                if (state != lastState) { timeline.Add(state); lastState = state; }
                if (shotDir != null && EditorApplication.timeSinceStartup >= nextShot)
                {
                    report.Add("INFO E4 " + TourScreenshot.Capture(shotDir, (shot++).ToString("00") + "_" + state.Replace("→…", "过渡") + "_" + source.time.ToString("0.0") + "s", 50f, 1280, 720));
                    nextShot = EditorApplication.timeSinceStartup + 0.4;
                }
            }
            if (rig.guide.NarrationStarts != starts + 1) problems.Add("讲解开始次数 +" + (rig.guide.NarrationStarts - starts));
            if (!pointed) problems.Add("没有进入 Point");
            if (!mirrored) problems.Add("Point 没有镜像成左手（目标在数字人左侧）");
            if (!talked) problems.Add("6 s 内没有进入 Talk");
            if (timeline.Contains("Wave")) problems.Add("讲解开始时还在打招呼（Wave 没有被换成 Point）");
            report.Add(Line(problems.Count == 0, "讲解开始：先 Point 指向地标（朝目标一侧的手），再进入 Talk 循环；状态序列 " + string.Join(" → ", timeline), problems));

            // 2. 字幕气泡
            problems = new List<string>();
            yield return TourEditorRegression.Frames(2);
            var bubble = rig.bubble;
            if (!bubble.Visible) problems.Add("讲解中气泡没有显示");
            if (bubble.ShownText != track.CurrentText || string.IsNullOrEmpty(track.CurrentText)) problems.Add("气泡文字与当前句不一致：「" + bubble.ShownText + "」/「" + track.CurrentText + "」");
            if (bubble.GetComponentsInChildren<Canvas>(true).Length > 0 || bubble.GetComponentInParent<Canvas>() != null) problems.Add("气泡用了 Canvas");
            var avatar = AvatarAngles(rig);
            float headTop = rig.presenter.LastElevation + rig.presenter.heightDegrees * 0.5f;
            if (bubble.LastBottom < headTop) problems.Add("气泡下沿 " + F(bubble.LastBottom) + "° 低于头顶 " + F(headTop) + "°");
            Rect zone;
            if (TourViewZones.PanelArea(rig.head, out zone) && Overlap(bubble, zone)) problems.Add("气泡压住面板区");
            if (TourViewZones.StatusBar(rig.head, out zone) && Overlap(bubble, zone)) problems.Add("气泡压住状态条");
            if (bubble.text.GetComponent<Renderer>() == null || !bubble.text.GetComponent<Renderer>().enabled) problems.Add("气泡文字没有显示");
            if (Mathf.Abs(bubble.LastTailOffsetDegrees - (rig.presenter.LastAzimuth - bubble.LastAzimuth)) > 0.5f && Mathf.Abs(bubble.LastTailOffsetDegrees) < bubble.BodySize.x * 0.5f / 2000f * Mathf.Rad2Deg - 1.5f)
                problems.Add("尖角没有对准数字人");
            report.Add(Line(problems.Count == 0, "字幕气泡：讲解时显示当前句（" + bubble.LineCount + " 行，" + bubble.BodySize.x.ToString("0") + "×" + bubble.BodySize.y.ToString("0") + " 设计单位），3D 文字不用 Canvas，在头顶上方（"
                + F(bubble.LastBottom) + "°～" + F(bubble.LastTop) + "°），不压面板区和状态条", problems));

            // 3. 换句：气泡跟着字幕换
            problems = new List<string>();
            if (track.Cues.Count >= 2)
            {
                source.time = track.Cues[1].start + 0.2f;
                yield return TourEditorRegression.Frames(3);
                if (track.CurrentIndex != 1) problems.Add("拨到第 2 句后当前句下标=" + track.CurrentIndex);
                if (bubble.ShownText != track.Cues[1].text) problems.Add("气泡没有换到第 2 句：「" + bubble.ShownText + "」");
                if (!SettledIn(animator, gesture, DingdongGuide.TalkStateName) && !InState(animator, gesture, DingdongGuide.TalkStateName)) problems.Add("换句时离开了 Talk：" + GestureName(animator));
            }
            else problems.Add("讲解稿不足 2 句");
            report.Add(Line(problems.Count == 0, "字幕换句：气泡显示的句子跟着 SubtitleTrack 的当前句变化", problems));

            // 4. 暂停 → Idle；继续 → Talk（不再 Point）
            problems = new List<string>();
            NarrationPlayback.Pause();
            bool idle = false;
            for (int i = 0; i < 30 && !idle; i++) { yield return TourEditorRegression.Seconds(0.05); idle = SettledIn(animator, gesture, DingdongGuide.EmptyStateName) && animator.GetCurrentAnimatorStateInfo(0).IsName(DingdongGuide.IdleStateName); }
            if (!idle) problems.Add("暂停后 1.5 s 内没有回到 Idle（第 1 层 " + GestureName(animator) + "）");
            if (rig.guide.Talking || animator.GetBool(DingdongGuide.TalkParam)) problems.Add("暂停后 Talk 还开着");
            starts = rig.guide.NarrationStarts;
            NarrationPlayback.PlayOrResume();
            bool back = false, pointedAgain = false;
            for (int i = 0; i < 30 && !back; i++)
            {
                yield return TourEditorRegression.Seconds(0.05);
                if (InState(animator, gesture, DingdongGuide.PointStateName)) pointedAgain = true;
                back = InState(animator, gesture, DingdongGuide.TalkStateName);
            }
            if (!back) problems.Add("继续后没有回到 Talk");
            if (pointedAgain || rig.guide.NarrationStarts != starts) problems.Add("继续播放被当成重新开始（又 Point 了）");
            report.Add(Line(problems.Count == 0, "暂停讲解回到 Idle，继续讲解回到 Talk（不重新 Point）", problems));

            // 5. 播完 → Idle，气泡隐藏
            problems = new List<string>();
            source.time = Mathf.Max(0f, source.clip.length - 0.4f);
            deadline = EditorApplication.timeSinceStartup + 4;
            while (source.isPlaying && EditorApplication.timeSinceStartup < deadline) yield return TourEditorRegression.Seconds(0.05);
            idle = false;
            float waited = 0f;
            for (int i = 0; i < 40 && !idle; i++) { yield return TourEditorRegression.Seconds(0.05); waited += 0.05f; idle = SettledIn(animator, gesture, DingdongGuide.EmptyStateName) && animator.GetCurrentAnimatorStateInfo(0).IsName(DingdongGuide.IdleStateName); }
            if (NarrationPlayback.State != NarrationState.Ready) problems.Add("讲解状态=" + NarrationPlayback.State);
            if (!idle) problems.Add("播完后 2 s 内没有回到 Idle（第 1 层 " + GestureName(animator) + "）");
            if (bubble.Visible) problems.Add("播完后气泡还在");
            report.Add(Line(problems.Count == 0, "讲解播完：Animator 回到 Idle（第 1 层 Empty、第 0 层 Movement，用时约 " + waited.ToString("0.00") + " s），气泡隐藏", problems));
            if (shotDir != null) report.Add("INFO E4 " + TourScreenshot.Capture(shotDir, (shot++).ToString("00") + "_播完回到Idle", 50f, 1280, 720));

            // 6. 重播：再 Point
            problems = new List<string>();
            source.time = 0f; // 清掉测试拨进度留下的起播位置
            starts = rig.guide.NarrationStarts;
            NarrationPlayback.PlayOrResume();
            pointed = false;
            for (int i = 0; i < 20 && !pointed; i++) { yield return TourEditorRegression.Frames(1); pointed = InState(animator, gesture, DingdongGuide.PointStateName); }
            source.time = 2f;
            yield return TourEditorRegression.Seconds(0.3);
            NarrationPlayback.Restart();
            bool pointedOnRestart = false;
            for (int i = 0; i < 20 && !pointedOnRestart; i++) { yield return TourEditorRegression.Frames(1); pointedOnRestart = InState(animator, gesture, DingdongGuide.PointStateName) && rig.guide.NarrationStarts == starts + 2; }
            if (!pointed) problems.Add("播完后再播放没有 Point");
            if (!pointedOnRestart) problems.Add("重播没有重新 Point（开始次数 +" + (rig.guide.NarrationStarts - starts) + "）");
            report.Add(Line(problems.Count == 0, "再次播放、重播：重新 Point 后讲解", problems));

            manager.Stop();
            PanelManager.Instance.CloseCurrent();
            TourTargetSimulator.SetStatus(door, Status.NO_POSE, SimDistance, SimWidth);
            yield return TourEditorRegression.Frames(2);
        }

        static bool Overlap(AvatarSpeechBubble bubble, Rect zone)
        {
            return bubble.LastRight > zone.xMin && bubble.LastLeft < zone.xMax && bubble.LastTop > zone.yMin && bubble.LastBottom < zone.yMax;
        }

        // ------------------------------------------------------------------ 看向用户

        static IEnumerator LookAt(List<string> report, Rig rig)
        {
            var door = Target(rig, "door8");
            if (door == null) yield break;
            var animator = rig.animator;
            TourTargetSimulator.SetStatus(door, Status.TRACKED, SimDistance, SimWidth);
            for (int i = 0; i < 60 && !SettledIn(animator, DingdongGuide.GestureLayer, "Empty"); i++) yield return TourEditorRegression.Seconds(0.1);
            rig.guide.ForceIdleVariant(0);

            // 待机、讲解（Talk）各量一次：关掉 / 打开看向用户，比较头部正前方与「头 → 相机」的夹角（DingdongGuide.HeadLookAngle）。
            var problems = new List<string>();
            var results = new List<string>();
            for (int phase = 0; phase < 2; phase++)
            {
                if (phase == 1)
                {
                    NarrationPlayback.PlayOrResume();
                    for (int i = 0; i < 80 && !SettledIn(animator, DingdongGuide.GestureLayer, DingdongGuide.TalkStateName); i++) yield return TourEditorRegression.Seconds(0.1);
                    if (!SettledIn(animator, DingdongGuide.GestureLayer, DingdongGuide.TalkStateName)) problems.Add("讲解时没有进入 Talk");
                }
                string phaseName = phase == 0 ? "待机" : "讲解";
                rig.guide.lookAtUser = false;
                yield return TourEditorRegression.Seconds(0.6);
                if (rig.guide.CurrentLookAtWeight > 0.001f) problems.Add(phaseName + "：关掉后权重=" + rig.guide.CurrentLookAtWeight.ToString("0.00"));
                float offAngle = rig.guide.HeadLookAngle;
                rig.guide.lookAtUser = true;
                yield return TourEditorRegression.Seconds(0.6);
                float onAngle = rig.guide.HeadLookAngle;
                if (rig.guide.CurrentLookAtWeight < 0.99f) problems.Add(phaseName + "：权重=" + rig.guide.CurrentLookAtWeight.ToString("0.00"));
                if (rig.guide.LookOffsetDegrees > rig.guide.lookAtMaxDegrees + 0.01f) problems.Add(phaseName + "：转了 " + F(rig.guide.LookOffsetDegrees) + "°");
                if (onAngle > offAngle - 3f) problems.Add(phaseName + "：夹角 " + F(offAngle) + "° → " + F(onAngle) + "°，变化不明显");
                results.Add(phaseName + " " + F(offAngle) + "° → " + F(onAngle) + "°");
            }
            NarrationManager.Instance.Stop();
            report.Add(Line(problems.Count == 0, "看向用户：叮东头部转向相机（最多 " + F(rig.guide.lookAtMaxDegrees) + "°）；脸与相机方向的夹角（关 → 开）" + string.Join("，", results), problems));

            // 离开目标后：隐藏时权重归零；在选择卡旁迎接时继续看向用户
            TourTargetSimulator.SetStatus(door, Status.NO_POSE, SimDistance, SimWidth);
            yield return TourEditorRegression.Seconds(0.5);
            bool ok = rig.presenter.Shown ? rig.presenter.GreetMode && rig.guide.CurrentLookAtWeight > 0.99f : rig.guide.CurrentLookAtWeight < 0.001f;
            report.Add(Line(ok, "看向用户：离开目标后隐藏时权重归零、迎接时继续看向用户", new[] { "Shown=" + rig.presenter.Shown + " GreetMode=" + rig.presenter.GreetMode + " 权重=" + rig.guide.CurrentLookAtWeight.ToString("0.00") }));
        }

        // ------------------------------------------------------------------ 两档站位

        static IEnumerator Profiles(List<string> report, Rig rig)
        {
            var near = new List<string>();
            var far = new List<string>();
            var info = new List<string>();
            for (int profile = 0; profile < 2; profile++)
            {
                bool isFar = profile == 1;
                float distance = isFar ? FarSimDistance : SimDistance, width = isFar ? FarSimWidth : SimWidth;
                for (int t = 0; t < ShotTargets.Length; t++)
                {
                    var observer = Target(rig, ShotTargets[t]);
                    if (observer == null) { (isFar ? far : near).Add("缺少 " + ShotTargets[t]); continue; }
                    TourTargetSimulator.SetStatus(observer, Status.TRACKED, distance, width);
                    yield return TourEditorRegression.Frames(3);
                    var p = rig.presenter;
                    var angles = AvatarAngles(rig);
                    float height = HeightDegrees(rig);
                    string who = observer.TargetName;
                    if (!p.Shown || p.Current != observer) (isFar ? far : near).Add(who + " 没有显示");
                    if (p.FarMode != isFar) (isFar ? far : near).Add(who + " 远处模式=" + p.FarMode);
                    if (Mathf.Abs(height - p.heightDegrees) > 0.2f) (isFar ? far : near).Add(who + " 身高 " + F(height) + "°");
                    if (isFar)
                    {
                        float standDistance = Vector3.Distance(rig.head.position, p.rig.parent.position + rig.head.up * p.rig.parent.lossyScale.y * p.modelHeight * 0.5f);
                        if (Mathf.Abs(standDistance - p.farStandDistance) > 0.05f) far.Add(who + " 距离 " + standDistance.ToString("0.00") + " m");
                        if (Mathf.Abs(p.LastAzimuth - p.LastTargetAzimuth) > p.farMaxOffsetDegrees + 0.05f) far.Add(who + " 偏离目标方向 " + F(p.LastAzimuth - p.LastTargetAzimuth) + "°");
                        if (p.LastAzimuth > p.LastTargetAzimuth) far.Add(who + " 不在目标方向的左侧");
                        if (angles.xMax > -10f && angles.xMin < 10f) far.Add(who + " 挡在视野中心 ±10° 里");
                    }
                    else if (angles.xMax > p.LastTargetLeft) near.Add(who + " 压住目标图像");
                    info.Add("INFO 任务7 " + (isFar ? "真实建筑" : "屏幕测试") + " " + who + "：数字人方位 " + F(angles.xMin) + "°～" + F(angles.xMax) + "°、仰角 " + F(angles.yMin) + "°～" + F(angles.yMax)
                        + "°，距离 " + p.LastDistance.ToString("0.00") + " m；目标 " + F(p.LastTargetLeft) + "°～" + F(p.LastTargetRight) + "°、" + p.LastTargetDistance.ToString("0.0") + " m" + (p.FarMode ? "（远处模式）" : ""));

                    if (TourEditorRegression.CurrentShotDir != null)
                    {
                        yield return TourEditorRegression.Seconds(2.6); // 等打招呼结束
                        string name = (71 + t + profile * 4).ToString("00") + "_" + (isFar ? "真实建筑" : "屏幕测试") + "_" + who;
                        report.Add("INFO E4 " + TourScreenshot.Capture(TourEditorRegression.CurrentShotDir, name + "_90度", 90f));
                        if (!isFar) report.Add("INFO E4 " + TourScreenshot.Capture(TourEditorRegression.CurrentShotDir, name + "_界面", 50f, 2560, 1440));
                    }
                    TourTargetSimulator.SetStatus(observer, Status.NO_POSE, distance, width);
                    yield return TourEditorRegression.Frames(2);
                }
            }
            report.AddRange(info);
            report.Add(Line(near.Count == 0, "屏幕测试档（宽 0.283 m、0.5 m）4 个地标：数字人在目标左侧、不压目标图像，身高 " + rig.presenter.heightDegrees + "°", near));
            report.Add(Line(far.Count == 0, "真实建筑档（宽 20 m、15 m）4 个地标：超过 " + rig.presenter.farDistance + " m 改为站在用户前方 " + rig.presenter.farStandDistance + " m、偏向目标（离目标方向 ≤ "
                + rig.presenter.farMaxOffsetDegrees + "°），不挡视野中心 ±10°", far));
        }

        // ------------------------------------------------------------------ 面板打开时让开中央面板区

        static IEnumerator PanelAvoid(List<string> report, Rig rig)
        {
            var hall = Target(rig, "hall11");
            if (hall == null) yield break;
            var problems = new List<string>();
            // 把目标放到视线右侧 8°：数字人站在目标左侧时会落进中央面板区。
            TourTargetSimulator.SetStatus(hall, Status.TRACKED, SimDistance, SimWidth);
            var c = rig.head;
            hall.transform.position = c.position + Quaternion.AngleAxis(8f, c.up) * c.forward * SimDistance;
            yield return TourEditorRegression.Seconds(0.3);
            Rect zone;
            if (!TourViewZones.PanelArea(rig.head, out zone)) { report.Add(Line(false, "让开面板区", new[] { "找不到 PanelArea" })); yield break; }
            var before = AvatarAngles(rig);
            float azimuthBefore = rig.presenter.LastAzimuth;
            bool overlappedBefore = before.xMax > zone.xMin && before.xMin < zone.xMax;
            PanelManager.Instance.OnNavClicked(PanelManager.DetailId);
            yield return TourEditorRegression.Seconds(1.2);
            var during = AvatarAngles(rig);
            float shift = rig.presenter.LastShift;
            if (!overlappedBefore) problems.Add("测试布置不对：面板关着时数字人本来就不在面板区（" + F(before.xMin) + "°～" + F(before.xMax) + "°）");
            if (during.xMax > zone.xMin - rig.presenter.panelMarginDegrees + 0.3f) problems.Add("面板打开后数字人右沿 " + F(during.xMax) + "° 仍在面板区左沿 " + F(zone.xMin) + "° 以内");
            if (TourEditorRegression.CurrentShotDir != null) report.Add("INFO E4 " + TourScreenshot.Capture(TourEditorRegression.CurrentShotDir, "79_面板打开时让开面板区_界面", 50f, 2560, 1440));
            PanelManager.Instance.CloseCurrent();
            // 回位是指数逼近（时间常数 shiftSmoothSeconds = 0.25 s）：从 −6.6° 回到 0.05° 以内约要 1.22 s。
            // 原来固定等 1.2 s，正好卡在临界点上（2026-10-04 任务 8 补充后的一次不截图回归在这里失败，剩 −0.1°）。
            // 改为等到回位为止，最多 3 s，并记下用了多久。
            double closedAt = EditorApplication.timeSinceStartup;
            for (int i = 0; i < 60 && (Mathf.Abs(rig.presenter.LastShift) > 0.05f || Mathf.Abs(rig.presenter.LastAzimuth - azimuthBefore) > 0.05f); i++)
                yield return TourEditorRegression.Seconds(0.05);
            float backSeconds = (float)(EditorApplication.timeSinceStartup - closedAt);
            // 回到原位按站位算出的方位角比较（轮廓会随待机动作变化约 1°）。
            if (Mathf.Abs(rig.presenter.LastShift) > 0.05f || Mathf.Abs(rig.presenter.LastAzimuth - azimuthBefore) > 0.05f)
                problems.Add("面板关上后 3 s 内没有回到原位（中心方位 " + F(azimuthBefore) + "° → " + F(rig.presenter.LastAzimuth) + "°，平移 " + F(rig.presenter.LastShift) + "°）");
            report.Add(Line(problems.Count == 0, "有面板打开时让开中央面板区：数字人右沿 " + F(before.xMax) + "° → " + F(during.xMax) + "°（面板区左沿 " + F(zone.xMin) + "°，平移 " + F(shift) + "°），面板关上后 "
                + backSeconds.ToString("0.00") + " s 回到目标旁", problems));
            TourTargetSimulator.SetStatus(hall, Status.NO_POSE, SimDistance, SimWidth);
        }

        // ------------------------------------------------------------------ 待机变体

        static IEnumerator IdleVariants(List<string> report, Rig rig)
        {
            var door = Target(rig, "door8");
            if (door == null) yield break;
            var problems = new List<string>();
            TourTargetSimulator.SetStatus(door, Status.TRACKED, SimDistance, SimWidth);
            for (int i = 0; i < 60 && !SettledIn(rig.animator, DingdongGuide.GestureLayer, "Empty"); i++) yield return TourEditorRegression.Seconds(0.1);
            var values = new List<string>();
            for (int v = 0; v < rig.guide.idleVariantCount; v++)
            {
                rig.guide.ForceIdleVariant(v);
                yield return TourEditorRegression.Seconds(rig.guide.idleBlendSeconds * 2.2f + 0.1f);
                float value = rig.animator.GetFloat(DingdongGuide.IdleVariantParam);
                values.Add(value.ToString("0.00"));
                if (Mathf.Abs(value - v) > 0.01f) problems.Add("切到第 " + v + " 种后 IdleVariant=" + value.ToString("0.00"));
                if (!rig.animator.GetCurrentAnimatorStateInfo(0).IsName(DingdongGuide.IdleStateName)) problems.Add("第 0 层不在 Movement");
            }
            rig.guide.ForceIdleVariant(0);
            TourTargetSimulator.SetStatus(door, Status.NO_POSE, SimDistance, SimWidth);
            report.Add(Line(problems.Count == 0, "Idle 变体平滑切换（IdleVariant=" + string.Join(" → ", values) + "）", problems));
        }
    }
}
#endif
