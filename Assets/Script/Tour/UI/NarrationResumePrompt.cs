using UnityEngine;
using UnityEngine.UI;
using TMPro;
using SRTP.Tour.Research;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 「继续讲解」提示条（任务 10，用户 2026-10-06 选定）：打开影像时视频暂停了正在播放的讲解，关闭影像面板后，
    /// 在面板区下沿出现「讲解已暂停　[继续讲解] [不用了]」，holdSeconds 秒不操作自动消失。
    ///
    /// - 由 MediaPanel 在面板关闭时调用 <see cref="Offer"/>；要不要显示放到 LateUpdate 里决定：关闭影像是因为打开了别的面板时
    ///   （例如点了「讲解」「问答」），同一帧里那个面板已经打开，就不显示。
    /// - 显示期间：打开任何面板、讲解不再是"暂停"（继续了、停了、换了地标）都会让它消失。
    /// - 「继续讲解」只让讲解从暂停处接着播，不打开讲解面板。
    /// 挂在常驻的物体上，卡片本身平时停用；按钮平贴在 Canvas 上。
    /// A/C 实验（2026-10-16，D01）：导览会话里问答（含目录）、语音输入、进后台暂停了讲解时，由 NarrationPauseCoordinator 调 Offer（两组相同）；
    /// 每次出现和收起都触发 Outcome（shown / resume / dismiss / timeout / hidden），研究日志据此记录。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NarrationResumePrompt : MonoBehaviour
    {
        public GameObject card;
        public CanvasGroup group;
        public Button resumeButton;
        public Button dismissButton;
        public float holdSeconds = 8f;
        public float fadeSeconds = 0.25f;

        /// <summary>提示条正在显示。寻找提示（任务 8）在它显示期间不出现，两者在同一块区域。</summary>
        public static bool Showing { get; private set; }

        /// <summary>出现、继续讲解、不用了、超时消失的次数，给一键回归用。</summary>
        public static int ShownCount { get; private set; }
        public static int ResumeCount { get; private set; }
        public static int DismissCount { get; private set; }
        public static int TimeoutCount { get; private set; }

        public bool IsShowing { get { return card != null && card.activeSelf; } }

        /// <summary>A/C 实验：shown / resume / dismiss / timeout / hidden（被别的原因收起）。</summary>
        public static event System.Action<string> Outcome;

        static void Raise(string outcome)
        {
            var handler = Outcome;
            if (handler == null) return;
            try { handler(outcome); }
            catch (System.Exception e) { Debug.LogException(e); }
        }

        bool pending;
        int stopPlaybackId;
        TMP_Text message, actionLabel;
        Image actionIcon;
        Sprite resumeIcon;
        float shownAt;

        void Awake()
        {
            if (card != null) card.SetActive(false);
            if (card != null) message = card.transform.Find("ResumeText")?.GetComponent<TMP_Text>();
            if (resumeButton != null)
            {
                actionLabel = resumeButton.transform.Find("Label")?.GetComponent<TMP_Text>();
                actionIcon = resumeButton.transform.Find("Icon")?.GetComponent<Image>();
                if (actionIcon != null) resumeIcon = actionIcon.sprite;
            }
        }

        public void OfferStop(int playbackId)
        {
            Cancel();
            stopPlaybackId = playbackId;
            if (Wanted()) Show();
            else stopPlaybackId = 0;
        }

        void OnDisable()
        {
            pending = false;
            Hide();
        }

        /// <summary>影像面板关闭了、讲解是被视频暂停的：本帧末尾再判断要不要显示。</summary>
        public void Offer()
        {
            if (stopPlaybackId != 0) Cancel();
            pending = true;
        }

        /// <summary>收回提示（例如又打开了影像面板）。</summary>
        public void Cancel()
        {
            pending = false;
            Hide();
        }

        public void OnResumeClicked()
        {
            if (!IsShowing || !Wanted()) { Cancel(); return; }
            if (stopPlaybackId != 0)
            {
                Hide("stop");
                NarrationTracker.Instance.Stop("user_stop");
                return;
            }
            ResumeCount++;
            Hide("resume");
            NarrationPlayback.PlayOrResume();
        }

        public void OnDismissClicked()
        {
            if (stopPlaybackId == 0) DismissCount++;
            Hide("dismiss");
        }

        void LateUpdate()
        {
            if (pending)
            {
                pending = false;
                if (Wanted()) Show();
            }
            if (!IsShowing) return;
            if (!Wanted())
            {
                Hide();
                return;
            }
            float t = Time.unscaledTime - shownAt;
            if (t >= holdSeconds)
            {
                if (stopPlaybackId == 0) TimeoutCount++;
                Hide("timeout");
                return;
            }
            if (group != null) group.alpha = fadeSeconds > 0f ? Mathf.Clamp01(t / fadeSeconds) : 1f;
        }

        /// <summary>讲解还停在暂停处，而且没有面板开着。</summary>
        bool Wanted()
        {
            var manager = PanelManager.Instance;
            if (manager != null && manager.CurrentId != "") return false;
            if (stopPlaybackId == 0) return NarrationPlayback.State == NarrationState.Paused;
            var tracker = NarrationTracker.Instance;
            return tracker != null && tracker.PlaybackId == stopPlaybackId && NarrationPlayback.State == NarrationState.Playing;
        }

        void Show()
        {
            if (card == null) return;
            bool stopping = stopPlaybackId != 0;
            if (message != null) message.text = stopping ? "正在讲解" : "讲解已暂停";
            if (actionLabel != null) actionLabel.text = stopping ? "停止讲解" : "继续讲解";
            if (actionIcon != null)
            {
                var theme = PanelManager.Instance != null ? PanelManager.Instance.theme : null;
                actionIcon.sprite = stopping && theme != null ? theme.FindIcon("stop") : resumeIcon;
                actionIcon.enabled = actionIcon.sprite != null;
            }
            card.SetActive(true);
            shownAt = Time.unscaledTime;
            if (group != null) group.alpha = 0f;
            Showing = true;
            if (stopping) ResearchLog.Write("stop_prompt_shown", "playbackId", stopPlaybackId.ToString());
            else { ShownCount++; Raise("shown"); }
        }

        void Hide()
        {
            Hide("hidden");
        }

        void Hide(string outcome)
        {
            bool was = card != null && card.activeSelf;
            if (was) card.SetActive(false);
            Showing = false;
            if (was && stopPlaybackId != 0) ResearchLog.Write("stop_prompt_" + outcome, "playbackId", stopPlaybackId.ToString());
            else if (was) Raise(outcome);
            stopPlaybackId = 0;
        }
    }
}
