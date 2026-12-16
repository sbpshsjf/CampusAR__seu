using System;
using SRTP.Tour.Research;
using UnityEngine;

namespace SRTP.Tour.Recognition
{
    /// <summary>
    /// 世界锁定的金色描边（方案 §3、§6.3）：识别确认并拟合成功后，把轮廓按估计距离投到抓拍时的头部前方、换到跟踪空间（世界）里固定，
    /// 每帧按当前头部位姿换算到 Camera.main 下（Camera.main 不随头动，见 OutlineProjection）。
    /// 描一圈 0.6 s → 保持 8 s → 淡出 0.5 s；离开地标、离抓拍点超过 3 m、进后台时提前淡出。线宽 = 距离 × tan(0.15°)，看上去粗细一致。
    /// 颜色与识别金框相同（UITheme 金色 #D9A441）。运行时创建，不改场景。时间按 ResearchClock（回归检查用假时钟）。
    /// </summary>
    public sealed class OutlinePresenter : MonoBehaviour
    {
        public const float DrawSeconds = 0.6f, HoldSeconds = 8f, FadeSeconds = 0.5f, LeaveMeters = 3f, WidthDegrees = 0.15f;
        public static readonly Color Gold = new Color32(0xD9, 0xA4, 0x41, 0xFF);
        const string Tag = "[Recognition]";

        public static OutlinePresenter Instance { get; private set; }
        /// <summary>回归检查：替代 qa_config.json 的 outlineDistance（null = 用配置）。</summary>
        public static float? ForcedDistanceForTests;

        /// <summary>回归检查：固定当前头部位姿（null = 读 XR）。</summary>
        public Pose? HeadOverride;
        /// <summary>回归检查：替代相机模型（null = 头显上读 PXR，读不到用实测值）。</summary>
        public CameraModel ModelOverride;

        public bool Showing { get; private set; }
        public float CurrentDistance { get; private set; }
        public float LineWidth { get; private set; }
        public Vector3[] WorldPoints { get; private set; }
        public string PlaceId { get; private set; }
        /// <summary>当前透明度（0–1），测试读。</summary>
        public float Alpha { get; private set; }
        /// <summary>已经描出的比例（0–1），测试读。</summary>
        public float Drawn { get; private set; }

        LineRenderer line;
        Vector3[] cameraPoints = new Vector3[0];
        Vector3 capturePosition;
        double shownAt;
        double fadeFrom = double.NaN;
        CameraModel model;
        RecognitionController subscribed;
        bool paused;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Instance != null) return;
            var go = new GameObject("Recognition Outline");
            DontDestroyOnLoad(go);
            go.AddComponent<OutlinePresenter>();
        }

        void Awake()
        {
            Instance = this;
            line = gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = false;
            line.positionCount = 0;
            line.numCornerVertices = 2;
            line.numCapVertices = 2;
            line.alignment = LineAlignment.View;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;   // 任务 13：Play Mode 里不许有投射阴影的渲染器
            line.receiveShadows = false;
            var material = Resources.Load<Material>("Recognition/OutlineLine");
            line.sharedMaterial = material != null ? material : new Material(Shader.Find("Sprites/Default"));
            line.enabled = false;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (subscribed != null) subscribed.Confirmed -= OnConfirmed;
        }

        void OnApplicationPause(bool pausedNow)
        {
            paused = pausedNow;
            if (pausedNow && Showing) Hide("background");
        }

        void OnConfirmed(string landmarkId, OutlineFit fit, FrameSnapshot snap)
        {
            if (fit != null) Show(landmarkId, fit, snap);
        }

        CameraModel Model
        {
            get
            {
                if (ModelOverride != null) return ModelOverride;
                if (model == null)
                    model = Application.platform == RuntimePlatform.Android
                        ? CameraModel.Load(Unity.XR.PXR.XrCameraIdPICO.XR_CAMERA_ID_RGB_LEFT_PICO) : CameraModel.Fallback();
                return model;
            }
        }

        static float ForcedDistance
        {
            get
            {
                if (ForcedDistanceForTests.HasValue) return ForcedDistanceForTests.Value;
                var c = QAServerConfig.Current;
                return c != null ? c.outlineDistance : 0f;
            }
        }

        /// <summary>显示一条轮廓：快照像素 → 相机原图像素 → 估计距离 → 头部 → 世界（抓拍时的头部位姿）。</summary>
        public void Show(string landmarkId, OutlineFit fit, FrameSnapshot snap)
        {
            var cam = Model;
            var template = OutlineTemplates.Find(fit.TemplateId);
            float sx = snap.SourceWidth / (float)snap.Width, sy = snap.SourceHeight / (float)snap.Height;
            float distance = OutlineProjection.EstimateDistance(template != null ? template.RealWidthMeters : 0f, fit.PixelWidth * sx, cam.Fx, ForcedDistance);
            var points = new Vector3[fit.Contour.Length];
            for (int i = 0; i < points.Length; i++)
            {
                var src = new Vector2((fit.Contour[i].x + 0.5f) * sx - 0.5f, (fit.Contour[i].y + 0.5f) * sy - 0.5f);
                points[i] = OutlineProjection.HeadToWorld(OutlineProjection.SourcePixelToHead(src, cam, distance), snap.HeadPosition, snap.HeadRotation);
            }
            WorldPoints = points;
            cameraPoints = new Vector3[points.Length + 1];
            CurrentDistance = distance;
            LineWidth = distance * Mathf.Tan(WidthDegrees * Mathf.Deg2Rad);
            line.startWidth = line.endWidth = LineWidth;
            capturePosition = snap.HeadPosition;
            PlaceId = RecognitionProtocol.PlaceIdOf(landmarkId);
            shownAt = ResearchClock.Now;
            fadeFrom = double.NaN;
            Showing = true;
            EnsureFarClip(distance);
            ResearchLog.Write("outline_shown", "landmark", landmarkId, "view", fit.TemplateId, "distanceM", distance.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture),
                "fitMs", ((long)Math.Round(fit.ElapsedMs)).ToString(), "edgeSupport", fit.EdgeSupport.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
            Debug.Log(Tag + " outline_shown landmark=" + landmarkId + " view=" + fit.TemplateId + " distanceM=" + distance.ToString("0.##") + " camera=" + cam.Source);
            Render();
        }

        /// <summary>提前淡出（离开地标、走远、后台）。没有显示时什么都不做。</summary>
        public void Hide(string reason)
        {
            if (!Showing || !double.IsNaN(fadeFrom)) return;
            fadeFrom = ResearchClock.Now;
            Debug.Log(Tag + " outline hide reason=" + reason);
        }

        /// <summary>立即隐藏（不淡出），回归检查收尾用。</summary>
        public void Clear()
        {
            Showing = false;
            Alpha = 0f;
            fadeFrom = double.NaN;
            line.enabled = false;
        }

        /// <summary>远裁剪面不够远时（运行时）调远，不改场景。</summary>
        static void EnsureFarClip(float distance)
        {
            var cam = Camera.main;
            if (cam != null && cam.farClipPlane < distance + 5f) cam.farClipPlane = distance + 10f;
        }

        void LateUpdate()
        {
            if (subscribed == null && RecognitionController.Instance != null)
            {
                subscribed = RecognitionController.Instance;
                subscribed.Confirmed += OnConfirmed;
            }
            if (!Showing) return;
            Pose head;
            bool hasHead = TryHead(out head);
            if (CurrentPlace() != PlaceId) Hide("leave");
            else if (paused) Hide("background");
            else if (hasHead && (head.position - capturePosition).magnitude > LeaveMeters) Hide("walked_away");
            Render();
        }

        bool TryHead(out Pose head)
        {
            if (HeadOverride.HasValue) { head = HeadOverride.Value; return true; }
            Vector3 p;
            Quaternion r;
            bool ok = HeadPose.TryGet(out p, out r);
            head = new Pose(p, r);
            return ok;
        }

        static string CurrentPlace()
        {
            var region = RegionController.Instance;
            if (ResearchSession.TourRulesActive && region != null) return region.CurrentPlaceId ?? "";
            return LandmarkSelector.Instance != null ? LandmarkSelector.Instance.SelectedLocationId ?? "" : "";
        }

        void Render()
        {
            double t = ResearchClock.Now - shownAt;
            double fadeStart = double.IsNaN(fadeFrom) ? shownAt + DrawSeconds + HoldSeconds : Math.Min(fadeFrom, shownAt + DrawSeconds + HoldSeconds);
            double now = ResearchClock.Now;
            Alpha = now < fadeStart ? 1f : Mathf.Clamp01(1f - (float)((now - fadeStart) / FadeSeconds));
            if (Alpha <= 0f)
            {
                Showing = false;
                line.enabled = false;
                return;
            }
            Drawn = Mathf.Clamp01((float)(t / DrawSeconds));
            var camera = Camera.main;
            Pose head;
            if (camera == null || WorldPoints == null || WorldPoints.Length < 2 || !TryHead(out head)) { line.enabled = false; return; }
            // 闭合轮廓：最后接回第一个点；按描出的比例截取
            int total = WorldPoints.Length;
            float along = Drawn * total;
            int whole = Mathf.Min(total, Mathf.FloorToInt(along));
            int count = 0;
            for (int i = 0; i <= whole && i <= total; i++)
                cameraPoints[count++] = OutlineProjection.WorldToCameraSpace(WorldPoints[i % total], head.position, head.rotation, camera.transform);
            if (whole < total && count < cameraPoints.Length)
            {
                var a = WorldPoints[whole % total];
                var b = WorldPoints[(whole + 1) % total];
                cameraPoints[count++] = OutlineProjection.WorldToCameraSpace(Vector3.Lerp(a, b, along - whole), head.position, head.rotation, camera.transform);
            }
            line.positionCount = count;
            line.SetPositions(cameraPoints);
            var color = Gold;
            color.a = Alpha;
            line.startColor = line.endColor = color;
            line.enabled = count >= 2;
        }
    }
}
