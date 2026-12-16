using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 识别成功的特效（任务 6）：金色四角框把识别到的图片框住（放大收拢、停留、淡出），
    /// 同时播放 Cartoon FX「Hit Light B」改成金色的光环和星光。
    ///
    /// 作为停用的子物体放在 ImageTarget 下，由 TargetFoundFeedback 调用 Play，播完自己停用。
    /// 坐标沿用 ImageTarget 的约定：图片在本地 XZ 平面，+Y 朝向相机；目标本地单位里图片宽 1。
    /// 粒子用 Hierarchy 缩放，跟着目标一起缩放，所以框和光环在任何距离都与图片大小相称。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TargetFoundEffect : MonoBehaviour
    {
        public SpriteRenderer frame;
        [Tooltip("光环和星光的粒子系统根物体（子系统一起播放）")]
        public ParticleSystem burst;

        [Header("四角框")]
        [Tooltip("四角框比图片每边多出的距离（目标本地单位，图片宽 1）")]
        public float frameMargin = 0.05f;
        public float frameStartScale = 1.15f;
        public float frameInSeconds = 0.25f;
        public float frameHoldSeconds = 0.45f;
        public float frameOutSeconds = 0.35f;
        [Tooltip("超过这个时间无论粒子是否播完都停用")]
        public float maxSeconds = 2.5f;

        /// <summary>正在播放的特效个数。编辑器回归在记录性能快照前等它归零。</summary>
        public static int ActiveCount { get; private set; }

        float startTime = -1f;
        Color frameColor = Color.white;
        bool colorCaptured;
        bool counted;

        public bool IsPlaying { get { return isActiveAndEnabled && startTime >= 0f; } }

        public float Elapsed { get { return startTime >= 0f ? Time.unscaledTime - startTime : -1f; } }

        float FrameSeconds { get { return frameInSeconds + frameHoldSeconds + frameOutSeconds; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            ActiveCount = 0;
        }

        /// <summary>从头播放一次。imageSize 是图片在目标本地单位里的宽高（ImageTargetBehaviour.GetSize()）。</summary>
        public void Play(Vector2 imageSize)
        {
            if (!colorCaptured && frame != null)
            {
                frameColor = frame.color;
                colorCaptured = true;
            }
            gameObject.SetActive(true);
            if (!counted)
            {
                counted = true;
                ActiveCount++;
            }
            startTime = Time.unscaledTime;

            // 渲染器的开关平时归 DefaultObserverEventHandler 管；这里只在目标已经 TRACKED 时打开自己的渲染器，
            // 免得上一次 NO_POSE 时被关掉的状态留下来（两边订阅同一个事件，先后顺序不确定）。
            foreach (var renderer in GetComponentsInChildren<Renderer>(true)) renderer.enabled = true;

            if (frame != null)
            {
                frame.size = imageSize + Vector2.one * (2f * frameMargin);
                ApplyFrame(0f);
            }
            if (burst != null)
            {
                burst.Clear(true);
                burst.Play(true);
            }
        }

        public void Stop()
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        void Update()
        {
            if (startTime < 0f) return;
            float t = Time.unscaledTime - startTime;
            ApplyFrame(t);
            bool particlesDone = burst == null || !burst.IsAlive(true);
            if ((t >= FrameSeconds && particlesDone) || t >= maxSeconds) Stop();
        }

        void OnDisable()
        {
            startTime = -1f;
            if (counted)
            {
                counted = false;
                ActiveCount = Mathf.Max(0, ActiveCount - 1);
            }
            if (burst != null) burst.Clear(true);
        }

        void ApplyFrame(float t)
        {
            if (frame == null) return;
            float alpha, scale;
            if (t < frameInSeconds)
            {
                float k = frameInSeconds > 0f ? t / frameInSeconds : 1f;
                float ease = 1f - (1f - k) * (1f - k) * (1f - k); // OutCubic
                alpha = ease;
                scale = Mathf.LerpUnclamped(frameStartScale, 1f, ease);
            }
            else if (t < frameInSeconds + frameHoldSeconds)
            {
                alpha = 1f;
                scale = 1f;
            }
            else
            {
                float k = frameOutSeconds > 0f ? (t - frameInSeconds - frameHoldSeconds) / frameOutSeconds : 1f;
                alpha = 1f - Mathf.Clamp01(k);
                scale = 1f;
            }
            var color = frameColor;
            color.a *= alpha;
            frame.color = color;
            frame.transform.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
