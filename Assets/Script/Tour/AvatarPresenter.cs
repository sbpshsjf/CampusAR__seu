using System.Collections.Generic;
using SRTP.Tour.UI;
using UnityEngine;
using Vuforia;

namespace SRTP.Tour
{
    /// <summary>
    /// 数字人导游的显隐与站位（任务 7）。全场景只有 1 个数字人（AvatarRig），由本组件管理：
    ///
    /// - 任何一个目标进入 TRACKED（从看不见变成看见）时，把 AvatarRig 挂到该目标下的 AvatarAnchor 并显示；
    ///   当前目标丢失（NO_POSE）时，如果还有别的目标看得见就转过去，否则隐藏并收回到本物体下面；
    /// - DefaultObserverEventHandler 只开关它自己目标下的渲染器，开关的时机与本组件的事件谁先谁后不确定，
    ///   所以显示期间每帧确认数字人的渲染器是开着的（隐藏时由本组件关掉）；
    /// - Animator 一直保持启用（隐藏时只关渲染器），GuideAvatarController 在识别瞬间触发的 Wave 不会因为顺序而丢失；
    /// - 每帧在 LateUpdate 里（排在识别驱动 PicoNativeTargetDriver 之后）按视角摆放 AvatarAnchor：
    ///   近处目标：站在目标图像左侧、略低于目标中心，面向用户（身体朝目标一侧转 turnTowardTarget），
    ///   看起来高 heightDegrees，不遮挡目标图像；有面板打开时让开中央面板区（数字人比 2 m 外的 Canvas 近，会挡住界面）；
    ///   远处目标（超过 farDistance，例如真实建筑）：改为站在用户前方 farStandDistance、偏向目标的方向（路线第 2.6 节）。
    ///
    /// 任务 D1（2026-10-10）：场景里有 AppContext 时，数字人只跟随"当前地点"所在的目标（AppContext.CurrentOwner，
    /// 由 VuforiaTargetNarrationBinder 和 TourTargetFocus 决定），地点清空就隐藏；上面"进入 TRACKED 就挂过去、
    /// 丢失时转到别的可见目标"的规则只在没有 AppContext 时使用。以前两套规则各管各的，真机上会出现
    /// 状态条是「未识别」、按钮都灰着，数字人和标题牌却还在另一个目标上。
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    public sealed class AvatarPresenter : MonoBehaviour
    {
        public const string AnchorName = "AvatarAnchor";
        public const string RigName = "AvatarRig";

        [Header("数字人（由 ApplyTourGuideAvatar 生成）")]
        public Transform rig;
        public TourGuideAvatar guide;
        public AvatarSpeechBubble bubble;
        [Tooltip("数字人本身的渲染器（不含气泡）")]
        public Renderer[] bodyRenderers = new Renderer[0];

        [Header("叮东吉祥物（2026-10-20，由 ApplyDingdongAvatar 设置）")]
        public DingdongGuide dingdong;
        [Tooltip("迎接站位：叮东中心比面板中心低多少（占身高的比例）")]
        public float greetBelowCenter = 0.10f;
        [Tooltip("迎接站位：比面板近多少米（免得穿进面板）")]
        public float greetForward = 0.15f;

        [Header("尺寸")]
        [Tooltip("模型站立时脚底到头顶的高度（AvatarRig 本地单位）")]
        public float modelHeight = 1.1f;
        [Tooltip("数字人看起来的高度（度）")]
        public float heightDegrees = 16f;
        [Tooltip("左右占的视角 = 高度 × 这个比例（含手臂）")]
        public float widthRatio = 0.55f;

        [Header("近处目标：目标左侧、略低于目标中心")]
        [Tooltip("数字人右沿与目标图像左沿之间的视角（度）")]
        public float gapDegrees = 1.5f;
        [Tooltip("数字人中心比目标中心低多少（占身高的比例）")]
        public float belowCenter = 0.15f;
        [Tooltip("面向用户，身体再朝目标一侧转一点（度）")]
        public float turnTowardTarget = 15f;
        [Tooltip("有面板打开时让开中央面板区，留出的视角（度）")]
        public float panelMarginDegrees = 1f;
        [Tooltip("让开面板最多往左挪多少度；需要挪得更远时不挪（离目标太远反而奇怪）")]
        public float maxPanelShiftDegrees = 20f;
        public float shiftSmoothSeconds = 0.25f;
        [Tooltip("数字人中心离视线最多多少度")]
        public float maxAzimuthDegrees = 45f;

        [Header("远处目标（真实建筑）")]
        public float farDistance = 4f;
        [Tooltip("远近切换的回差（米），避免在 4 m 附近来回跳")]
        public float farHysteresis = 0.3f;
        public float farStandDistance = 2.5f;
        [Tooltip("远处时数字人中心最多偏离目标方向多少度")]
        public float farMaxOffsetDegrees = 22f;
        [Tooltip("远处时数字人中心的仰角范围（度）")]
        public Vector2 farElevationRange = new Vector2(-14f, 2f);

        public static AvatarPresenter Instance { get; private set; }
        /// <summary>影院放映厅模式打开时暂隐数字人与气泡，退出影院自动恢复。</summary>
        public static bool SuppressedByCinema;

        /// <summary>数字人当前所在的目标；隐藏时为空。</summary>
        public ObserverBehaviour Current { get; private set; }
        public bool Shown { get; private set; }
        public bool FarMode { get; private set; }
        /// <summary>叮东吉祥物：没有地点、开始页或选择卡显示时站在面板旁迎接。</summary>
        public bool GreetMode { get; private set; }
        public int PresentCount { get; private set; }

        // 最近一次摆放的结果（相机坐标系里的角度，单位度），给编辑器回归和排查用。
        public float LastAzimuth { get; private set; }
        public float LastElevation { get; private set; }
        public float LastDistance { get; private set; }
        public float LastShift { get; private set; }
        public float LastTargetLeft { get; private set; }
        public float LastTargetRight { get; private set; }
        public float LastTargetBottom { get; private set; }
        public float LastTargetTop { get; private set; }
        public float LastTargetAzimuth { get; private set; }
        public float LastTargetElevation { get; private set; }
        public float LastTargetDistance { get; private set; }
        /// <summary>叮东对话问答：最近一次摆放时看起来的高度（度）。</summary>
        public float LastHeight { get; private set; }

        readonly List<ObserverBehaviour> observers = new List<ObserverBehaviour>();
        readonly Dictionary<ObserverBehaviour, Status> lastStatus = new Dictionary<ObserverBehaviour, Status>();
        readonly List<ObserverBehaviour> visible = new List<ObserverBehaviour>(); // 看得见的目标，最近识别的在最后
        bool modeKnown;
        bool snapShift;
        float shift;

        void Awake()
        {
            if (Instance != null && Instance != this) Debug.LogWarning("[AvatarPresenter] 场景里有多个 AvatarPresenter，使用最后一个。");
            Instance = this;
            if (rig == null)
            {
                var found = transform.Find(RigName);
                if (found != null) rig = found;
            }
            if (rig != null && dingdong == null) dingdong = rig.GetComponentInChildren<DingdongGuide>(false);
            if (rig != null && guide == null && dingdong == null) guide = rig.GetComponentInChildren<TourGuideAvatar>(true);
            if (rig != null && bubble == null) bubble = rig.GetComponentInChildren<AvatarSpeechBubble>(true);
            if (dingdong != null) GuideAvatarController.SharedAnimator = dingdong.GetComponent<Animator>();
            else if (guide != null) GuideAvatarController.SharedAnimator = guide.GetComponent<Animator>();
            Hide();
        }

        void OnEnable()
        {
            observers.Clear();
            foreach (var observer in FindObjectsOfType<ObserverBehaviour>(true))
            {
                if (observer == null || string.IsNullOrEmpty(observer.TargetName) || observer.transform.Find(AnchorName) == null) continue;
                observer.OnTargetStatusChanged += OnTargetStatusChanged;
                observers.Add(observer);
            }
        }

        void OnDisable()
        {
            foreach (var observer in observers)
                if (observer != null) observer.OnTargetStatusChanged -= OnTargetStatusChanged;
            observers.Clear();
            if (guide != null && GuideAvatarController.SharedAnimator == guide.GetComponent<Animator>()) GuideAvatarController.SharedAnimator = null;
            if (dingdong != null && GuideAvatarController.SharedAnimator == dingdong.GetComponent<Animator>()) GuideAvatarController.SharedAnimator = null;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>挂了 AvatarAnchor、由本组件管理的目标数。</summary>
        public int ObserverCount { get { return observers.Count; } }

        static bool IsVisible(Status status)
        {
            return status == Status.TRACKED || status == Status.EXTENDED_TRACKED;
        }

        void OnTargetStatusChanged(ObserverBehaviour observer, TargetStatus status)
        {
            Status before;
            bool wasVisible = lastStatus.TryGetValue(observer, out before) && IsVisible(before);
            lastStatus[observer] = status.Status;
            bool nowVisible = IsVisible(status.Status);
            visible.Remove(observer);
            if (nowVisible) visible.Add(observer);
            if (FollowsLocation || InChat) return; // 任务 D1：由 SyncWithLocation 跟随当前地点；对话中站在中间不动

            if (status.Status == Status.TRACKED && (!wasVisible || !Shown))
            {
                Present(observer);
                return;
            }
            if (observer == Current && !nowVisible)
            {
                ObserverBehaviour next = null;
                for (int i = visible.Count - 1; i >= 0 && next == null; i--)
                    if (visible[i] != null && visible[i].isActiveAndEnabled) next = visible[i];
                if (next != null) Present(next);
                else Hide();
            }
        }

        void Present(ObserverBehaviour observer)
        {
            if (rig == null) return;
            var anchor = observer.transform.Find(AnchorName);
            if (anchor == null)
            {
                Debug.LogWarning("[AvatarPresenter] " + observer.TargetName + " 下没有 " + AnchorName + "，临时新建一个。");
                anchor = new GameObject(AnchorName).transform;
                anchor.SetParent(observer.transform, false);
            }
            rig.SetParent(anchor, false);
            rig.localPosition = Vector3.zero;
            rig.localRotation = Quaternion.identity;
            rig.localScale = Vector3.one;

            Current = observer;
            Shown = true;
            GreetMode = false;
            modeKnown = false;
            snapShift = true;
            PresentCount++;
            SetBodyVisible(true);
            if (guide != null)
            {
                guide.Visible = true;
                guide.PointTarget = observer.transform;
            }
            if (dingdong != null)
            {
                dingdong.Visible = true;
                dingdong.PointTarget = observer.transform;
            }
            Place();
            if (dingdong != null) dingdong.OnPresented();
            Debug.Log("[AvatarPresenter] " + observer.TargetName + "：数字人出现在 " + AnchorName + (FarMode ? "（目标 " + LastTargetDistance.ToString("0.0") + " m，远处模式：站在用户前方 " + farStandDistance + " m）" : ""));
        }

        void Hide()
        {
            Current = null;
            Shown = false;
            GreetMode = false;
            SetBodyVisible(false);
            if (guide != null)
            {
                guide.Visible = false;
                guide.PointTarget = null;
            }
            if (dingdong != null)
            {
                dingdong.Visible = false;
                dingdong.PointTarget = null;
            }
            if (bubble != null) bubble.Hide();
            if (rig != null && rig.parent != transform)
            {
                rig.SetParent(transform, false);
                rig.localPosition = Vector3.zero;
                rig.localRotation = Quaternion.identity;
                rig.localScale = Vector3.one;
            }
        }

        void SetBodyVisible(bool on)
        {
            foreach (var r in bodyRenderers)
                if (r != null && r.enabled != on) r.enabled = on;
        }

        /// <summary>任务 D1：场景里有 AppContext 时，数字人跟随当前地点所在的目标。</summary>
        static bool FollowsLocation { get { return AppContext.I != null; } }

        /// <summary>
        /// 任务 D1：把数字人挂到当前地点所在的目标（AppContext.CurrentOwner）上；它不可见或没有地点时隐藏。
        /// 每帧由 TourTargetFocus（排在前面）和本组件的 LateUpdate 调用，重复调用没有副作用。
        /// </summary>
        public void SyncWithLocation()
        {
            if (!FollowsLocation || InChat) return; // 叮东对话问答：对话中由 UpdateChat 摆放
            var target = LocationTarget();
            if (target != null)
            {
                if (!Shown || Current != target || GreetMode) Present(target);
            }
            else if (dingdong != null && GreetPanel() != null)
            {
                if (!GreetMode) PresentGreet();
            }
            else if (Shown) Hide();
        }

        /// <summary>当前地点所在、而且看得见的目标；没有时为 null。</summary>
        ObserverBehaviour LocationTarget()
        {
            if (!FollowsLocation) return Current != null && Current.isActiveAndEnabled ? Current : null;
            var owner = AppContext.I.CurrentOwner;
            if (owner == null || !owner.isActiveAndEnabled) return null;
            var observer = owner.GetComponent<ObserverBehaviour>();
            Status status;
            if (observer != null && observer.isActiveAndEnabled && observers.Contains(observer)
                && lastStatus.TryGetValue(observer, out status) && IsVisible(status))
                return observer;
            return null;
        }

        void LateUpdate()
        {
            if (SuppressedByCinema)
            {
                SetBodyVisible(false);
                if (bubble != null) bubble.Hide();
                return;
            }
            if (InChat)
            {
                UpdateChat();
                return;
            }
            SyncWithLocation();
            if (!Shown) return;
            if (GreetMode)
            {
                SetBodyVisible(true);
                PlaceGreet();
                return;
            }
            if (Current == null || !Current.isActiveAndEnabled)
            {
                Hide();
                return;
            }
            SetBodyVisible(true); // DefaultObserverEventHandler 可能在本组件之后关过它们（例如数字人移走之前的目标丢失）
            Place();
        }

        /// <summary>按当前相机和目标的位置摆放 AvatarAnchor（数字人的脚底），并更新气泡。</summary>
        public void Place()
        {
            var cam = Camera.main;
            if (cam == null || Current == null || rig == null || rig.parent == null) return;
            var head = cam.transform;
            ChatWalk.Pose pose;
            if (!LandmarkPose(head, out pose)) return;
            PutAnchor(head, pose.azimuth, pose.elevation, pose.distance, Current.transform, pose.height, 0f);
            if (bubble != null) bubble.Place(head, pose.azimuth, pose.elevation + pose.height * 0.5f, pose.distance, true);
        }

        /// <summary>
        /// 地标旁的站位（Place 的计算部分，叮东对话问答从中拆出，结果不变）：近处站在目标图像左侧、有面板时让开，远处站在用户前方。
        /// 同时更新 LastTarget*、FarMode 和让开面板的平滑量。目标在相机后面时返回 false。
        /// </summary>
        bool LandmarkPose(Transform head, out ChatWalk.Pose pose)
        {
            pose = new ChatWalk.Pose { height = heightDegrees };
            var target = Current.transform;
            Vector3 center = head.InverseTransformPoint(target.position);
            if (center.z <= 0.01f) return false; // 目标在相机后面

            // 目标图像四角在相机坐标系里的范围。图片在目标本地 XZ 平面，GetSize() 不含 transform 缩放。
            var image = Current as ImageTargetBehaviour;
            Vector2 size = image != null ? image.GetSize() : Vector2.one;
            float left = float.MaxValue, right = float.MinValue, bottom = float.MaxValue, top = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                var local = new Vector3((i % 2 == 0 ? -0.5f : 0.5f) * size.x, 0f, (i < 2 ? -0.5f : 0.5f) * size.y);
                var p = head.InverseTransformPoint(target.TransformPoint(local));
                float a = LandmarkTitleCard.Azimuth(p), e = LandmarkTitleCard.Elevation(p);
                left = Mathf.Min(left, a); right = Mathf.Max(right, a);
                bottom = Mathf.Min(bottom, e); top = Mathf.Max(top, e);
            }
            float targetDistance = center.magnitude;
            float targetAzimuth = LandmarkTitleCard.Azimuth(center), targetElevation = LandmarkTitleCard.Elevation(center);

            if (!modeKnown) FarMode = targetDistance > farDistance;
            else if (!FarMode && targetDistance > farDistance + farHysteresis) FarMode = true;
            else if (FarMode && targetDistance < farDistance - farHysteresis) FarMode = false;
            modeKnown = true;

            float h = heightDegrees, w = heightDegrees * widthRatio;
            float azimuth = left - gapDegrees - w * 0.5f;
            float elevation = targetElevation - belowCenter * h;
            float distance = targetDistance;
            if (FarMode)
            {
                distance = farStandDistance;
                azimuth = Mathf.Max(azimuth, targetAzimuth - farMaxOffsetDegrees);
                elevation = Mathf.Clamp(elevation, farElevationRange.x, farElevationRange.y);
            }
            azimuth = Mathf.Clamp(azimuth, -maxAzimuthDegrees, maxAzimuthDegrees);

            // 有面板打开时让开中央面板区：只往左挪（往右会挡住目标）。远处模式数字人在 Canvas 后面，不用让。
            float wanted = 0f;
            Rect zone;
            if (!FarMode && PanelOpen() && TourViewZones.PanelArea(head, out zone))
            {
                float margin = panelMarginDegrees;
                bool overlaps = azimuth + w * 0.5f > zone.xMin - margin && azimuth - w * 0.5f < zone.xMax + margin
                    && elevation + h * 0.5f > zone.yMin && elevation - h * 0.5f < zone.yMax;
                float needed = zone.xMin - margin - w * 0.5f - azimuth;
                if (overlaps && needed < 0f && -needed <= maxPanelShiftDegrees) wanted = needed;
            }
            if (snapShift || shiftSmoothSeconds <= 0f) shift = wanted;
            else shift += (wanted - shift) * (1f - Mathf.Exp(-Time.unscaledDeltaTime / shiftSmoothSeconds));
            snapShift = false;
            azimuth = Mathf.Clamp(azimuth + shift, -maxAzimuthDegrees, maxAzimuthDegrees);

            pose = new ChatWalk.Pose { azimuth = azimuth, elevation = elevation, distance = distance, height = h };
            LastShift = shift;
            LastTargetLeft = left;
            LastTargetRight = right;
            LastTargetBottom = bottom;
            LastTargetTop = top;
            LastTargetAzimuth = targetAzimuth;
            LastTargetElevation = targetElevation;
            LastTargetDistance = targetDistance;
            return true;
        }

        /// <summary>
        /// 视角 → 世界：中心点在 distance 处，脚底在中心下方半个身高，面向用户；有 target 时身体再朝它转 turnTowardTarget，再加 extraYaw（走路时侧身）。
        /// 同时记下 LastAzimuth / LastElevation / LastDistance / LastHeight。
        /// </summary>
        void PutAnchor(Transform head, float azimuth, float elevation, float distance, Transform target, float h, float extraYaw)
        {
            LastAzimuth = azimuth;
            LastElevation = elevation;
            LastDistance = distance;
            LastHeight = h;
            var direction = new Vector3(Mathf.Tan(azimuth * Mathf.Deg2Rad), Mathf.Tan(elevation * Mathf.Deg2Rad), 1f).normalized;
            Vector3 middle = head.TransformPoint(direction * distance);
            float worldHeight = 2f * Vector3.Distance(middle, head.position) * Mathf.Tan(h * 0.5f * Mathf.Deg2Rad);
            Vector3 up = head.up;
            Vector3 feet = middle - up * worldHeight * 0.5f;
            Vector3 toCamera = Vector3.ProjectOnPlane(head.position - middle, up);
            if (toCamera.sqrMagnitude < 1e-8f) toCamera = -head.forward;
            var rotation = Quaternion.AngleAxis(extraYaw, up) * Quaternion.LookRotation(toCamera, up);
            if (target != null)
            {
                Vector3 toTarget = Vector3.ProjectOnPlane(target.position - middle, up);
                if (toTarget.sqrMagnitude > 1e-8f)
                {
                    float side = Mathf.Sign(Vector3.Dot(Vector3.Cross(toCamera, toTarget), up));
                    rotation = Quaternion.AngleAxis(side * turnTowardTarget, up) * rotation;
                }
            }

            var anchor = rig.parent;
            anchor.SetPositionAndRotation(feet, rotation);
            float parentScale = anchor.parent != null ? anchor.parent.lossyScale.x : 1f;
            if (parentScale > 1e-6f && modelHeight > 1e-6f) anchor.localScale = Vector3.one * (worldHeight / modelHeight / parentScale);
        }

        // ------------------------------------------------------------------ 叮东吉祥物：迎接站位（2026-10-20）

        Transform greetAnchor;

        /// <summary>没有地点、开始页或选择卡（含练习选择卡）显示时：叮东挂到 GreetAnchor，站在面板左侧迎接。</summary>
        void PresentGreet()
        {
            if (rig == null) return;
            if (greetAnchor == null)
            {
                greetAnchor = new GameObject("GreetAnchor").transform;
                greetAnchor.SetParent(transform, false);
            }
            rig.SetParent(greetAnchor, false);
            rig.localPosition = Vector3.zero;
            rig.localRotation = Quaternion.identity;
            rig.localScale = Vector3.one;
            Current = null;
            Shown = true;
            GreetMode = true;
            PresentCount++;
            SetBodyVisible(true);
            if (guide != null) { guide.Visible = true; guide.PointTarget = null; }
            if (dingdong != null) { dingdong.Visible = true; dingdong.PointTarget = null; }
            if (bubble != null) bubble.Hide();
            PlaceGreet();
            if (dingdong != null) dingdong.OnPresented();
            Debug.Log("[AvatarPresenter] 叮东迎接：站在 " + (GreetPanel() != null ? GreetPanel().name : "?") + " 左侧");
        }

        /// <summary>
        /// 迎接站位：面板左沿外 panelMarginDegrees，中心比面板中心低 greetBelowCenter 个身高，比面板近 greetForward 米；
        /// 左边放不下（被 maxAzimuthDegrees 截断后仍与面板重叠）时改站面板下方左侧。
        /// </summary>
        void PlaceGreet()
        {
            var cam = Camera.main;
            if (cam == null || rig == null || rig.parent == null) return;
            var head = cam.transform;
            float h = heightDegrees, w = heightDegrees * widthRatio;
            float azimuth = -20f, elevation = -6f, distance = 2f;
            Rect zone;
            var panel = GreetPanel();
            if (panel != null && TourViewZones.Angles(panel, head, out zone))
            {
                var center = head.InverseTransformPoint(panel.TransformPoint(panel.rect.center));
                distance = Mathf.Max(0.6f, center.magnitude - greetForward);
                azimuth = zone.xMin - panelMarginDegrees - w * 0.5f;
                elevation = zone.center.y - greetBelowCenter * h;
                if (azimuth < -maxAzimuthDegrees)
                {
                    azimuth = Mathf.Max(zone.xMin + w * 0.5f, -maxAzimuthDegrees + w * 0.5f);
                    elevation = zone.yMin - panelMarginDegrees - h * 0.5f;
                }
            }
            PutAnchor(head, azimuth, elevation, distance, null, heightDegrees, 0f);
            LastShift = 0f;
            // 叮东互动（2026-10-24）：迎接时也能说话（迎接时没有讲解，平时只有叮东自己的话会显示）
            if (bubble != null) bubble.Place(head, azimuth, elevation + h * 0.5f, distance, true);
        }

        // ------------------------------------------------------------------ 叮东对话问答：走到画面中间（2026-10-25）

        public enum ChatPhase { None, WalkingIn, Standing, Farewell, WalkingOut }

        [Header("对话站位（叮东对话问答 2026-10-25）")]
        [Tooltip("对话时叮东看起来的高度（度）")]
        public float chatHeightDegrees = 22f;
        [Tooltip("走进 / 走回用的时间（秒）")]
        public float walkSeconds = 1.5f;
        [Tooltip("结束对话时先原地挥手的时间（秒）")]
        public float farewellSeconds = 0.8f;
        [Tooltip("走路时动画的 MoveSpeed（Locomotion 混合树里 Walk 在 0.35）")]
        public float walkMoveSpeed = 0.35f;

        public ChatPhase Chat { get; private set; }
        public bool InChat { get { return Chat != ChatPhase.None; } }
        /// <summary>进入当前对话阶段多少秒（Time.unscaledTime）。</summary>
        public float ChatPhaseSeconds { get { return Time.unscaledTime - phaseStart; } }
        /// <summary>对话阶段变化时触发（对话界面据此判断叮东到位没有）。订阅方的异常只记日志。</summary>
        public event System.Action<ChatPhase> ChatPhaseChanged;

        RectTransform chatStand;
        Transform chatAnchor;
        ChatWalk.Pose walkFrom, lastPose;
        float phaseStart;

        /// <summary>进入对话：从现在的位置（叮东没显示时从左侧画面外）走到 stand 所在的视角位置。走回途中再次进入时从当前位置转回来。</summary>
        public void EnterChat(RectTransform stand)
        {
            if (rig == null || stand == null) return;
            chatStand = stand;
            if (Chat == ChatPhase.WalkingIn || Chat == ChatPhase.Standing) return;
            var cam = Camera.main;
            ChatWalk.Pose target;
            if (cam == null || !StandPose(cam.transform, out target)) target = new ChatWalk.Pose { azimuth = 0f, elevation = -7f, distance = 1.85f, height = chatHeightDegrees };
            if (InChat) walkFrom = lastPose; // 走回途中被叫回来
            else if (Shown) walkFrom = new ChatWalk.Pose { azimuth = LastAzimuth, elevation = LastElevation, distance = LastDistance, height = heightDegrees };
            else walkFrom = Offscreen(target);
            if (chatAnchor == null)
            {
                chatAnchor = new GameObject("ChatAnchor").transform;
                chatAnchor.SetParent(transform, false);
            }
            if (rig.parent != chatAnchor)
            {
                rig.SetParent(chatAnchor, false);
                rig.localPosition = Vector3.zero;
                rig.localRotation = Quaternion.identity;
                rig.localScale = Vector3.one;
            }
            Shown = true;
            GreetMode = false;
            SetBodyVisible(true);
            if (dingdong != null) { dingdong.Visible = true; dingdong.PointTarget = null; }
            if (guide != null) { guide.Visible = true; guide.PointTarget = null; }
            if (bubble != null) bubble.Hide();
            lastPose = walkFrom;
            SetPhase(ChatPhase.WalkingIn);
            Debug.Log("[AvatarPresenter] 叮东走到对话位置（从方位 " + walkFrom.azimuth.ToString("0.0") + "° 到 " + target.azimuth.ToString("0.0") + "°）");
        }

        /// <summary>结束对话：原地挥手 farewellSeconds，再走回地标旁（没有地点时走出画面隐藏）。走进途中退出时从当前位置开始。</summary>
        public void ExitChat()
        {
            if (Chat == ChatPhase.None || Chat == ChatPhase.Farewell || Chat == ChatPhase.WalkingOut) return;
            if (dingdong != null && dingdong.Animator != null) dingdong.Animator.SetTrigger(DingdongGuide.WaveParam);
            SetPhase(ChatPhase.Farewell);
        }

        /// <summary>立刻结束对话（不挥手、不走）：有地点就回到地标旁，没有就迎接或隐藏。给编辑器回归在两个例程之间用。</summary>
        public void FinishChatNow()
        {
            if (!InChat) return;
            FinishWalkOut(LocationTarget());
        }

        void SetPhase(ChatPhase phase)
        {
            Chat = phase;
            phaseStart = Time.unscaledTime;
            if (dingdong != null) dingdong.SetMoveSpeed(phase == ChatPhase.WalkingIn || phase == ChatPhase.WalkingOut ? walkMoveSpeed : 0f);
            var handler = ChatPhaseChanged;
            if (handler == null) return;
            foreach (System.Action<ChatPhase> h in handler.GetInvocationList())
            {
                try { h(phase); }
                catch (System.Exception e) { Debug.LogException(e); }
            }
        }

        bool StandPose(Transform head, out ChatWalk.Pose pose)
        {
            pose = new ChatWalk.Pose();
            Rect zone;
            if (chatStand == null || !TourViewZones.Angles(chatStand, head, out zone)) return false;
            var center = head.InverseTransformPoint(chatStand.TransformPoint(chatStand.rect.center));
            pose = new ChatWalk.Pose { azimuth = zone.center.x, elevation = zone.center.y, distance = Mathf.Max(0.6f, center.magnitude - greetForward), height = chatHeightDegrees };
            return true;
        }

        ChatWalk.Pose Offscreen(ChatWalk.Pose like)
        {
            return new ChatWalk.Pose { azimuth = -(maxAzimuthDegrees + 15f), elevation = like.elevation, distance = like.distance, height = like.height };
        }

        void UpdateChat()
        {
            var cam = Camera.main;
            if (cam == null || rig == null) return;
            var head = cam.transform;
            SetBodyVisible(true);
            float t = walkSeconds > 0f ? (Time.unscaledTime - phaseStart) / walkSeconds : 1f;
            var target = new ChatWalk.Pose();
            switch (Chat)
            {
                case ChatPhase.WalkingIn:
                    if (!StandPose(head, out target)) target = lastPose;
                    Walk(head, target, t);
                    if (t >= 1f)
                    {
                        if (dingdong != null && dingdong.Animator != null) dingdong.Animator.SetTrigger(DingdongGuide.WaveParam);
                        SetPhase(ChatPhase.Standing);
                    }
                    break;
                case ChatPhase.Standing:
                    if (StandPose(head, out target)) lastPose = target;
                    PutAnchor(head, lastPose.azimuth, lastPose.elevation, lastPose.distance, null, lastPose.height, 0f);
                    break;
                case ChatPhase.Farewell:
                    PutAnchor(head, lastPose.azimuth, lastPose.elevation, lastPose.distance, null, lastPose.height, 0f);
                    if (Time.unscaledTime - phaseStart >= farewellSeconds)
                    {
                        walkFrom = lastPose;
                        SetPhase(ChatPhase.WalkingOut);
                    }
                    break;
                case ChatPhase.WalkingOut:
                    var home = LocationTarget();
                    bool hasHome = home != null;
                    if (hasHome)
                    {
                        Current = home;
                        if (!LandmarkPose(head, out target)) hasHome = false;
                    }
                    if (!hasHome) target = Offscreen(walkFrom);
                    Walk(head, target, t);
                    if (t >= 1f) FinishWalkOut(hasHome ? home : null);
                    break;
            }
        }

        void Walk(Transform head, ChatWalk.Pose target, float t)
        {
            var pose = ChatWalk.Lerp(walkFrom, target, t);
            lastPose = pose;
            PutAnchor(head, pose.azimuth, pose.elevation, pose.distance, null, pose.height, ChatWalk.FacingYaw(t, target.azimuth - walkFrom.azimuth));
        }

        /// <summary>走回结束：有地点就挂回它的 AvatarAnchor（不重新蹦出来）；没有地点时迎接（选择卡等在显示）或隐藏。</summary>
        void FinishWalkOut(ObserverBehaviour home)
        {
            SetPhase(ChatPhase.None);
            if (home != null)
            {
                var anchor = home.transform.Find(AnchorName);
                if (anchor != null)
                {
                    rig.SetParent(anchor, false);
                    rig.localPosition = Vector3.zero;
                    rig.localRotation = Quaternion.identity;
                    rig.localScale = Vector3.one;
                    Current = home;
                    Shown = true;
                    GreetMode = false;
                    if (dingdong != null) dingdong.PointTarget = home.transform;
                    if (guide != null) guide.PointTarget = home.transform;
                    Place();
                    return;
                }
            }
            if (dingdong != null && GreetPanel() != null) PresentGreet();
            else Hide();
        }

        static RectTransform startPanel, hintCard, practiceCard;
        static int greetSearchFrame = -1000;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetGreetStatics()
        {
            startPanel = hintCard = practiceCard = null;
            greetSearchFrame = -1000;
            SuppressedByCinema = false;
        }

        /// <summary>正在显示、叮东要站在旁边迎接的面板：开始页、选择卡、练习选择卡；都不显示时为 null。</summary>
        public static RectTransform GreetPanel()
        {
            if ((startPanel == null || hintCard == null || practiceCard == null) && Time.frameCount - greetSearchFrame >= 60)
            {
                greetSearchFrame = Time.frameCount;
                var start = Object.FindObjectOfType<ResearchStartPanel>(true);
                if (start != null) startPanel = start.transform as RectTransform;
                var hint = Object.FindObjectOfType<SearchHint>(true);
                if (hint != null && hint.card != null) hintCard = hint.card.transform as RectTransform;
                var practice = Object.FindObjectOfType<PracticePicker>(true);
                if (practice != null && practice.card != null) practiceCard = practice.card.transform as RectTransform;
            }
            if (startPanel != null && startPanel.gameObject.activeInHierarchy) return startPanel;
            if (hintCard != null && hintCard.gameObject.activeInHierarchy) return hintCard;
            if (practiceCard != null && practiceCard.gameObject.activeInHierarchy) return practiceCard;
            return null;
        }

        public static bool GreetPanelShowing() { return GreetPanel() != null; }

        static bool PanelOpen()
        {
            var manager = PanelManager.Instance;
            return manager != null && manager.CurrentId.Length > 0;
        }
    }

    /// <summary>界面上不希望被 3D 内容挡住的区域（相机坐标系里的方位角 / 仰角，单位度）：中央面板区和顶部状态条。</summary>
    public static class TourViewZones
    {
        public const string PanelAreaName = "PanelArea";

        static RectTransform panelArea;
        static RectTransform statusBar;
        static int searchedFrame = -1000;
        static readonly Vector3[] Corners = new Vector3[4];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            panelArea = null;
            statusBar = null;
            searchedFrame = -1000;
        }

        static void Search()
        {
            if ((panelArea != null && statusBar != null) || Time.frameCount - searchedFrame < 60) return;
            searchedFrame = Time.frameCount;
            var canvas = Object.FindObjectOfType<Canvas>();
            var area = canvas != null ? canvas.transform.Find(PanelAreaName) : null;
            panelArea = area as RectTransform;
            var bar = Object.FindObjectOfType<TourStatusBar>();
            statusBar = bar != null ? bar.transform as RectTransform : null;
        }

        /// <summary>中央面板区（所有面板的最大范围）。x = 方位角，y = 仰角。</summary>
        public static bool PanelArea(Transform head, out Rect zone)
        {
            Search();
            return Angles(panelArea, head, out zone);
        }

        /// <summary>顶部状态条。</summary>
        public static bool StatusBar(Transform head, out Rect zone)
        {
            Search();
            return Angles(statusBar, head, out zone);
        }

        public static bool Angles(RectTransform rect, Transform head, out Rect zone)
        {
            zone = new Rect();
            if (rect == null || !rect.gameObject.activeInHierarchy) return false;
            rect.GetWorldCorners(Corners);
            float left = float.MaxValue, right = float.MinValue, bottom = float.MaxValue, top = float.MinValue;
            foreach (var corner in Corners)
            {
                var p = head.InverseTransformPoint(corner);
                if (p.z <= 0.01f) return false;
                float a = LandmarkTitleCard.Azimuth(p), e = LandmarkTitleCard.Elevation(p);
                left = Mathf.Min(left, a); right = Mathf.Max(right, a);
                bottom = Mathf.Min(bottom, e); top = Mathf.Max(top, e);
            }
            zone = Rect.MinMaxRect(left, bottom, right, top);
            return true;
        }
    }
}
