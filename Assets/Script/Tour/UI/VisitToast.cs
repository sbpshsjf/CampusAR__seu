using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 到访提示（任务 8）：新点亮一个地标时，在状态条下方弹出「已点亮：大礼堂 2 / 4」和一枚小印章，同时播放音效。
    /// 不接收射线、没有按钮，淡入 → 停留 → 淡出后自动隐藏。挂在常驻的物体上，卡片本身平时停用。
    /// 音效：集章（TourSound.Stamp），由 AudioFeedback 播放。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VisitToast : MonoBehaviour
    {
        public TourRouteConfig route;
        public GameObject card;
        public CanvasGroup group;
        public Image stamp;
        public TMP_Text messageText;
        public float fadeSeconds = 0.25f;
        public float holdSeconds = 3f;

        /// <summary>弹出次数和最后一条文字，给一键回归用。</summary>
        public static int ShownCount { get; private set; }
        public static string LastMessage { get; private set; }
        public static int SoundCount { get; private set; }

        public bool IsShowing { get { return card != null && card.activeSelf; } }

        float shownAt;

        void Awake()
        {
            if (card != null) card.SetActive(false);
        }

        void OnEnable()
        {
            TourProgress.Visited += OnVisited;
        }

        void OnDisable()
        {
            TourProgress.Visited -= OnVisited;
        }

        void OnVisited(string locationId, int count)
        {
            if (TourProgress.SuppressPopups || route == null) return;
            var stop = route.Find(locationId);
            Show("已点亮：" + route.NameOf(locationId) + " " + count + " / " + route.Count, stop != null ? stop.stamp : null);
        }

        public void Show(string message, Sprite stampSprite)
        {
            if (messageText != null) messageText.text = message;
            if (stamp != null && stampSprite != null) stamp.sprite = stampSprite;
            if (card != null) card.SetActive(true);
            shownAt = Time.unscaledTime;
            ShownCount++;
            LastMessage = message;
            if (AudioFeedback.Play(TourSound.Stamp)) SoundCount++; // 任务 12：集章音效统一由 AudioFeedback 播放（主题的 stampClip）
            Apply(0f);
        }

        void Update()
        {
            if (!IsShowing) return;
            float t = Time.unscaledTime - shownAt;
            if (t >= fadeSeconds * 2f + holdSeconds)
            {
                card.SetActive(false);
                return;
            }
            Apply(t);
        }

        void Apply(float t)
        {
            float alpha = t < fadeSeconds ? t / fadeSeconds
                : t < fadeSeconds + holdSeconds ? 1f
                : 1f - (t - fadeSeconds - holdSeconds) / fadeSeconds;
            if (group != null) group.alpha = Mathf.Clamp01(alpha);
            // 印章"盖下去"：从 1.4 倍缩到 1 倍
            if (stamp != null)
            {
                float k = Mathf.Clamp01(t / fadeSeconds);
                stamp.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.4f, 1f, 1f - (1f - k) * (1f - k));
            }
        }
    }
}
