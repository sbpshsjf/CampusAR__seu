using SRTP.Tour.UI;
using TMPro;
using UnityEngine;
using Vuforia;

namespace SRTP.Tour
{
    /// <summary>
    /// 地标标题牌（任务 6）：半透明圆角底板 + 3D 文字（TextMeshPro，不用 Canvas），放在 ImageTarget 下。
    ///
    /// 每帧在 LateUpdate 里（排在识别驱动 PicoNativeTargetDriver 之后，用的是本帧的目标位置）：
    /// - 朝向 Camera.main；
    /// - 按"看起来的大小"缩放（路线第 2.6 节"内容尺寸策略"）：设计单位是"designDistance 外的 1 mm"，与 Canvas 单位相同，
    ///   所以底板宽 492 单位时始终约 14.0° 宽，不随目标的实际大小和距离变化；字号也与 Canvas 上的同号字看起来一样大；
    /// - 摆在目标图像上沿的上方（按相机视角计算），不遮挡目标；与顶部状态条重叠时抬到状态条上方；
    ///   底板上沿最高不超过视线上方 maxTopDegrees，目标太高时宁可压住目标上部，也不跑出视野。
    ///
    /// 显隐仍由 DefaultObserverEventHandler 开关渲染器决定，这里不碰 renderer.enabled：
    /// 检测到底板的渲染器被它打开之后，才开始 fadeSeconds 的淡入；渲染器关闭时透明度归零，下次出现重新淡入。
    ///
    /// 同一时间只显示一块（任务 D1，2026-10-10）：只有数字人所在的目标（AvatarPresenter.Current）的标题牌显示，
    /// 其余透明度归零。真机上切换目标时旧目标还要在 EXTENDED_TRACKED 停约 3 s，同一栋楼的相似照片（hall11 / hall22、
    /// mei11 / mei22）会被同时识别，以前每个看得见的目标各显示一块，叠在一起。
    /// </summary>
    [DefaultExecutionOrder(1000)]
    [DisallowMultipleComponent]
    public sealed class LandmarkTitleCard : MonoBehaviour
    {
        /// <summary>1 设计单位 = designDistance 处的 1 mm。</summary>
        public const float UnitsPerMeter = 1000f;

        [Header("内容（由 ApplyLandmarkContent 生成）")]
        public SpriteRenderer plate;
        public TMP_Text titleText;
        public TMP_Text bodyText;
        [Tooltip("底板尺寸（设计单位：designDistance 外的 1 mm，与 Canvas 单位相同）")]
        public Vector2 size = new Vector2(492f, 360f);

        [Header("尺寸与位置")]
        [Tooltip("设计单位按这个距离换算（米）。Canvas 在头前 2 m，所以取 2")]
        public float designDistance = 2f;
        [Tooltip("底板下沿与目标上沿之间的视角间隔（度）")]
        public float gapDegrees = 1.5f;
        [Tooltip("底板上沿最高在视线上方多少度")]
        public float maxTopDegrees = 40f;
        [Tooltip("避开顶部状态条时上下留出的视角（度）")]
        public float hudMarginDegrees = 0.8f;

        [Header("淡入")]
        public float fadeSeconds = 0.3f;

        // 最近一次摆放的结果，供编辑器回归和排查读取（单位：度，相机坐标系里的仰角）。
        public float LastTargetTop { get; private set; }
        public float LastBottom { get; private set; }
        public float LastTop { get; private set; }
        public bool LastClamped { get; private set; }
        public bool LastAvoidedHud { get; private set; }
        public float Alpha { get { return alpha; } }
        /// <summary>本次淡入开始的时刻（Time.unscaledTime）；渲染器关着时为 -1。</summary>
        public float FadeStartedAt { get { return fadeStart; } }
        public bool Visible { get { return plate != null && plate.enabled && plate.gameObject.activeInHierarchy; } }

        /// <summary>
        /// 是不是当前展示的目标：数字人所在的目标（AvatarPresenter.Current）。
        /// 场景里没有启用的 AvatarPresenter 时按原来的规则（渲染器开着就显示）。
        /// </summary>
        public bool Focused
        {
            get
            {
                var presenter = AvatarPresenter.Instance;
                if (presenter == null || !presenter.isActiveAndEnabled) return true;
                return image != null && presenter.Current == image;
            }
        }

        /// <summary>叮东对话问答（2026-10-25）：和叮东对话时标题牌都不显示（ChatModeView 设置）。</summary>
        public static bool SuppressedByChat;
        /// <summary>影院放映厅（影像面板打开时）：隐藏 AR 标题牌。</summary>
        public static bool SuppressedByCinema;

        static Transform hud;
        static bool hudSearched;
        static readonly Vector3[] Corners = new Vector3[4];

        ImageTargetBehaviour image;
        Color plateColor = Color.white;
        float fadeStart = -1f;
        float alpha = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            hud = null;
            hudSearched = false;
            SuppressedByChat = false;
            SuppressedByCinema = false;
        }

        void Awake()
        {
            image = GetComponentInParent<ImageTargetBehaviour>(true);
            if (plate != null) plateColor = plate.color;
            SetAlpha(0f);
        }

        void LateUpdate()
        {
            if (!Visible || !Focused || SuppressedByChat || SuppressedByCinema)
            {
                if (fadeStart >= 0f || alpha != 0f)
                {
                    fadeStart = -1f;
                    SetAlpha(0f);
                }
                return;
            }
            if (fadeStart < 0f) fadeStart = Time.unscaledTime;
            Place();
            float a = fadeSeconds > 0f ? Mathf.Clamp01((Time.unscaledTime - fadeStart) / fadeSeconds) : 1f;
            if (a != alpha) SetAlpha(a);
        }

        void SetAlpha(float value)
        {
            alpha = value;
            if (plate != null)
            {
                var color = plateColor;
                color.a *= value;
                plate.color = color;
            }
            if (titleText != null) titleText.alpha = value;
            if (bodyText != null) bodyText.alpha = value;
        }

        /// <summary>按当前相机和目标的位置摆放、朝向、缩放。</summary>
        public void Place()
        {
            var cam = Camera.main;
            if (cam == null || image == null) return;
            var head = cam.transform;
            var target = image.transform;

            Vector3 center = head.InverseTransformPoint(target.position);
            if (center.z <= 0.01f) return; // 目标在相机后面

            // 目标图像四角在相机坐标系里的最高仰角。图片在目标本地 XZ 平面，GetSize() 不含 transform 缩放。
            Vector2 imageSize = image.GetSize();
            float targetTop = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                var local = new Vector3((i % 2 == 0 ? -0.5f : 0.5f) * imageSize.x, 0f, (i < 2 ? -0.5f : 0.5f) * imageSize.y);
                targetTop = Mathf.Max(targetTop, Elevation(head.InverseTransformPoint(target.TransformPoint(local))));
            }

            float scaleBase = designDistance * UnitsPerMeter;
            float halfHeight = Mathf.Atan(size.y * 0.5f / scaleBase) * Mathf.Rad2Deg;
            float halfWidth = Mathf.Atan(size.x * 0.5f / scaleBase) * Mathf.Rad2Deg;
            float azimuth = Mathf.Atan2(center.x, center.z) * Mathf.Rad2Deg;
            float elevation = targetTop + gapDegrees + halfHeight;

            bool avoided = false;
            float hudBottom, hudTop, hudLeft, hudRight;
            if (HudRange(head, out hudBottom, out hudTop, out hudLeft, out hudRight)
                && azimuth + halfWidth > hudLeft && azimuth - halfWidth < hudRight
                && elevation + halfHeight > hudBottom - hudMarginDegrees && elevation - halfHeight < hudTop + hudMarginDegrees)
            {
                elevation = hudTop + hudMarginDegrees + halfHeight;
                avoided = true;
            }

            bool clamped = false;
            if (elevation + halfHeight > maxTopDegrees)
            {
                elevation = maxTopDegrees - halfHeight;
                clamped = true;
            }

            float distance = center.magnitude;
            Apply(head, azimuth, elevation, distance, scaleBase);
            // 底板正对相机，左右偏离视线时下沿的仰角与中心仰角差一点点：按实际下沿修正一次。
            float bottom = Elevation(head.InverseTransformPoint(transform.TransformPoint(new Vector3(0f, -size.y * 0.5f, 0f))));
            float wantedBottom = elevation - halfHeight;
            if (Mathf.Abs(bottom - wantedBottom) > 0.01f) Apply(head, azimuth, elevation + (wantedBottom - bottom), distance, scaleBase);

            LastTargetTop = targetTop;
            LastBottom = Elevation(head.InverseTransformPoint(transform.TransformPoint(new Vector3(0f, -size.y * 0.5f, 0f))));
            LastTop = Elevation(head.InverseTransformPoint(transform.TransformPoint(new Vector3(0f, size.y * 0.5f, 0f))));
            LastClamped = clamped;
            LastAvoidedHud = avoided;
        }

        void Apply(Transform head, float azimuth, float elevation, float distance, float scaleBase)
        {
            var direction = new Vector3(Mathf.Tan(azimuth * Mathf.Deg2Rad), Mathf.Tan(elevation * Mathf.Deg2Rad), 1f).normalized;
            Vector3 position = head.TransformPoint(direction * distance);
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(position - head.position, head.up));
            // 1 设计单位在这个距离上的世界尺寸；除以父物体（目标）的缩放，得到本地缩放。
            float unit = Vector3.Distance(position, head.position) / scaleBase;
            float parentScale = transform.parent != null ? transform.parent.lossyScale.x : 1f;
            if (parentScale > 1e-6f) transform.localScale = Vector3.one * (unit / parentScale);
        }

        /// <summary>相机坐标系里的仰角（度）：在相机竖直平面上的投影角，向上为正。</summary>
        public static float Elevation(Vector3 cameraSpacePoint)
        {
            return Mathf.Atan2(cameraSpacePoint.y, Mathf.Max(cameraSpacePoint.z, 1e-4f)) * Mathf.Rad2Deg;
        }

        public static float Azimuth(Vector3 cameraSpacePoint)
        {
            return Mathf.Atan2(cameraSpacePoint.x, Mathf.Max(cameraSpacePoint.z, 1e-4f)) * Mathf.Rad2Deg;
        }

        /// <summary>顶部状态条在相机坐标系里的仰角和方位范围（度）。界面跟着头走，范围基本不变。</summary>
        static bool HudRange(Transform head, out float bottom, out float top, out float left, out float right)
        {
            bottom = top = left = right = 0f;
            if (!hudSearched || hud == null)
            {
                if (!hudSearched || Time.frameCount % 60 == 0)
                {
                    var bar = FindObjectOfType<TourStatusBar>();
                    hud = bar != null ? bar.transform : null;
                }
                hudSearched = true;
            }
            var rect = hud as RectTransform;
            if (rect == null || !rect.gameObject.activeInHierarchy) return false;
            rect.GetWorldCorners(Corners);
            bottom = left = float.MaxValue;
            top = right = float.MinValue;
            foreach (var corner in Corners)
            {
                var p = head.InverseTransformPoint(corner);
                if (p.z <= 0.01f) return false;
                float e = Elevation(p), a = Azimuth(p);
                bottom = Mathf.Min(bottom, e);
                top = Mathf.Max(top, e);
                left = Mathf.Min(left, a);
                right = Mathf.Max(right, a);
            }
            return true;
        }
    }
}
