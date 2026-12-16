using DG.Tweening;
using UnityEngine;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 面板开合动效：Show 时缩放 0.92→1、透明度 0→1；Hide 反向播放，结束后 SetActive(false)。
    /// 透明度用 CanvasGroup（不是 Canvas：场景里只能有一个 Canvas）。
    ///
    /// 既有脚本直接用 SetActive(true) 打开面板时，只做淡入、不动缩放：
    /// GuideQuizFeedback.Pulse 会在同一帧记下并恢复面板的 localScale，两边同时改缩放会互相覆盖。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CanvasGroup))]
    public sealed class UIPanelAnimator : MonoBehaviour
    {
        public UITheme theme;
        [Tooltip("被别的脚本用 SetActive(true) 打开时也淡入（只改透明度）")]
        public bool fadeInOnEnable = true;
        [Tooltip("Show / Hide 时播放主题里的面板音效。任务 12 起「打开面板」音效由 PanelManager 统一播放，这里保持关闭，免得重复")]
        public bool playSounds;

        CanvasGroup group;
        Vector3 baseScale = Vector3.one;
        bool initialized;
        bool showRequested;
        bool scaleChanged;
        Tween tween;

        /// <summary>正在播放 Hide 动画（结束后会停用物体）。</summary>
        public bool IsHiding { get; private set; }

        /// <summary>
        /// 开始播放 Hide 动画的那一刻（同步触发，早于同一调用里接着打开的别的面板）。任务 D1：讲解面板据此立即停止讲解，
        /// 否则从讲解面板切到「影像」时，影像面板会先把讲解记成"被视频暂停"。
        /// </summary>
        public event System.Action HideStarted;

        /// <summary>面板已打开，且没有在关闭途中。</summary>
        public bool IsShown { get { return gameObject.activeSelf && !IsHiding; } }

        float Duration { get { return theme != null ? theme.panelDuration : 0.2f; } }
        float StartScale { get { return theme != null ? theme.panelStartScale : 0.92f; } }

        void Init()
        {
            if (initialized) return;
            initialized = true;
            group = GetComponent<CanvasGroup>();
            baseScale = transform.localScale;
        }

        void Awake() { Init(); }

        void OnEnable()
        {
            Init();
            if (showRequested) PlayShow(true);
            else if (fadeInOnEnable) PlayShow(false);
            showRequested = false;
        }

        void OnDisable()
        {
            // 无论是 Hide 结束还是别的脚本直接 SetActive(false)，都恢复成"完全显示"的状态，下次打开不会残留半透明。
            Kill();
            IsHiding = false;
            if (group != null) group.alpha = 1f;
            if (scaleChanged) transform.localScale = baseScale;
            scaleChanged = false;
        }

        public void Show()
        {
            Init();
            if (gameObject.activeSelf && !IsHiding) return;
            if (playSounds && theme != null) AudioFeedback.Play(TourSound.PanelOpen);
            if (gameObject.activeInHierarchy)
            {
                PlayShow(true); // 关闭途中又被打开
                return;
            }
            showRequested = true;
            gameObject.SetActive(true);
            // 父物体未激活时 OnEnable 不会执行，标记留到真正启用时再用。
        }

        public void Hide()
        {
            Init();
            if (!gameObject.activeInHierarchy)
            {
                showRequested = false;
                gameObject.SetActive(false);
                return;
            }
            if (IsHiding) return;
            if (playSounds && theme != null) AudioFeedback.PlayClip(theme.panelCloseClip, theme.feedbackVolume);
            Kill();
            IsHiding = true;
            var hideStarted = HideStarted;
            if (hideStarted != null) hideStarted();
            scaleChanged = true;
            tween = DOTween.Sequence()
                .Join(DOTween.To(() => group.alpha, a => group.alpha = a, 0f, Duration))
                .Join(transform.DOScale(baseScale * StartScale, Duration))
                .SetEase(Ease.InQuad)
                .SetUpdate(true)
                .OnComplete(() =>
                {
                    tween = null;
                    gameObject.SetActive(false); // OnDisable 里恢复透明度和缩放
                });
        }

        public void HideImmediate()
        {
            showRequested = false;
            gameObject.SetActive(false);
        }

        void PlayShow(bool withScale)
        {
            Kill();
            IsHiding = false;
            group.alpha = 0f;
            var sequence = DOTween.Sequence().Join(DOTween.To(() => group.alpha, a => group.alpha = a, 1f, Duration));
            if (withScale)
            {
                scaleChanged = true;
                transform.localScale = baseScale * StartScale;
                sequence.Join(transform.DOScale(baseScale, Duration));
            }
            tween = sequence.SetEase(Ease.OutQuad).SetUpdate(true).OnComplete(() => tween = null);
        }

        void Kill()
        {
            if (tween != null && tween.IsActive()) tween.Kill();
            tween = null;
        }
    }
}
