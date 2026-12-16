using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 讲解面板：地标标题、播放 / 暂停 / 继续、重播、进度条（只显示）、"已播 / 总时长"和字幕。
    /// 挂在讲解面板的根物体上，面板由导航栏的"讲解"按钮通过 PanelManager 打开。
    ///
    /// 控制一律走 NarrationManager.Instance 的 Play / Pause / Resume / Restart（经 NarrationPlayback），
    /// 显示来自 audioSource.time、clip.length 和 SubtitleTrack；每帧刷新，所以地点切换、
    /// 讲解播完、被别处暂停（例如打开影像）都会自动反映出来，这里不保存任何播放状态。
    /// 任务 12：设置里关掉字幕时，播放或暂停中不显示字幕，改为显示 subtitleOff（图标 +「字幕已关闭」）；
    /// 字号「大」时字幕从 36 号（长句缩到 32）放大到 44 号（长句缩到 36）。
    /// 任务 D1（2026-10-10，用户要求）：离开讲解面板就停止讲解——点「关闭」、再点导航栏「讲解」、切到别的任何面板
    /// （包括「影像」）都算；面板开始关闭（淡出）的那一帧就停，下次打开从头播。以前关掉面板后讲解照常在后台播。
    /// 「识别后自动讲解」不打开面板，不受影响；影像面板的「继续讲解」提示条只对这种情况还有用。
    /// A/C 实验（2026-10-16，用户确认 Q1）：导览会话里选中地点就在后台播讲解，关掉讲解面板不再停讲解（停用状态条「停止」）；
    /// 从讲解面板切到问答时由 NarrationPauseCoordinator 按 D01 暂停。没有会话时仍是上面的「离开即停」。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NarrationPlayerUI : MonoBehaviour
    {
        const string PlayIconName = "play_arrow";
        const string PauseIconName = "pause";
        const float ProgressStep = 0.002f;

        public UITheme theme;

        [Header("显示")]
        public TMP_Text titleText;
        public TMP_Text subtitleText;
        public TMP_Text timeText;
        [Tooltip("进度条的填充部分：左端固定，anchorMax.x = 进度（0～1）")]
        public RectTransform progressFill;

        [Header("按钮")]
        public Button playButton;
        public Image playIcon;
        public TMP_Text playLabel;
        public Button replayButton;
        public Image replayIcon;
        public TMP_Text replayLabel;

        [Header("行为")]
        [Tooltip("打开面板时，如果讲解还没开始，就直接播放；暂停过的讲解不会被自动续播")]
        public bool playOnOpen = true;
        [Tooltip("任务 D1：离开讲解面板（关闭、切到别的面板）时停止讲解")]
        public bool stopOnLeave = true;

        [Header("文字")]
        public string playText = "播放";
        public string pauseText = "暂停";
        public string resumeText = "继续";
        public string idleHint = "点击「播放」收听讲解";
        public string noNarrationTitle = "暂无讲解";
        public string noNarrationHint = "当前没有可播放的讲解";

        [Header("任务 12：字幕开关和字号")]
        [Tooltip("字幕关闭时代替字幕显示（图标 + 文字），平时停用")]
        public GameObject subtitleOff;
        public float largeSubtitleSize = 44f;
        public float largeSubtitleMinSize = 36f;

        Sprite playSprite;
        Sprite pauseSprite;
        bool buttonsShown;
        NarrationState shownState;
        int shownElapsed = -1;
        int shownTotal = -1;
        float standardMax = -1f, standardMin = -1f;
        int appliedLarge = -1;
        UIPanelAnimator animator;
        bool stoppedOnLeave;

        /// <summary>离开讲解面板时停掉讲解的次数，给一键回归用。</summary>
        public static int StopOnLeaveCount { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            StopOnLeaveCount = 0;
        }

        /// <summary>进度条当前显示的进度（0～1）。</summary>
        public float Progress { get; private set; }

        void OnEnable()
        {
            if (theme != null)
            {
                playSprite = theme.FindIcon(PlayIconName);
                pauseSprite = theme.FindIcon(PauseIconName);
            }
            buttonsShown = false;
            shownElapsed = shownTotal = -1;
            if (animator != null) animator.HideStarted -= StopOnLeave;
            animator = GetComponent<UIPanelAnimator>();
            if (animator != null) animator.HideStarted += StopOnLeave; // 关闭开始的同一刻就停（早于接着打开的影像面板）
            stoppedOnLeave = false;

            if (playOnOpen && NarrationPlayback.State == NarrationState.Ready) NarrationPlayback.PlayOrResume();
            Refresh();
        }

        void LateUpdate()
        {
            // 任务 D1：面板开始淡出（PanelManager 关闭它）就停止讲解。
            // 淡出还没结束就又被打开（快速连点）：面板一直是启用的，OnEnable 不会再来，这里按"重新打开"处理。
            if (animator != null)
            {
                if (animator.IsHiding) StopOnLeave();
                else if (stoppedOnLeave)
                {
                    stoppedOnLeave = false;
                    if (playOnOpen && NarrationPlayback.State == NarrationState.Ready) NarrationPlayback.PlayOrResume();
                }
            }
            Refresh();
        }

        void OnDisable()
        {
            StopOnLeave(); // 没有淡出动画、直接停用面板时
            if (animator != null) animator.HideStarted -= StopOnLeave;
        }

        /// <summary>任务 D1：离开讲解面板时停止正在播放或暂停着的讲解（每次离开只做一次）。</summary>
        void StopOnLeave()
        {
            if (!stopOnLeave || stoppedOnLeave) return;
            stoppedOnLeave = true;
            if (SRTP.Tour.Research.ResearchSession.TourRulesActive) return; // A/C 实验 Q1：导览会话里不停讲解
            var manager = NarrationManager.Instance;
            if (manager == null) return;
            var state = NarrationPlayback.GetState(manager);
            if (state != NarrationState.Playing && state != NarrationState.Paused) return;
            manager.Stop();
            StopOnLeaveCount++;
            Debug.Log("[NarrationPlayerUI] 离开讲解面板：停止讲解（" + manager.currentLandmarkName + "，原来" + (state == NarrationState.Playing ? "在播放" : "已暂停") + "）");
        }

        /// <summary>"播放 / 暂停 / 继续"按钮的 onClick。</summary>
        public void OnPlayClicked()
        {
            if (NarrationPlayback.State == NarrationState.Playing) NarrationPlayback.Pause();
            else NarrationPlayback.PlayOrResume();
            Refresh();
        }

        /// <summary>"重播"按钮的 onClick。</summary>
        public void OnReplayClicked()
        {
            NarrationPlayback.Restart();
            Refresh();
        }

        void Refresh()
        {
            var manager = NarrationManager.Instance;
            var track = SubtitleTrack.Instance;
            if (track != null) track.Refresh(); // 讲解可能在这一帧里刚换过，先让字幕跟上
            var state = NarrationPlayback.GetState(manager);
            bool active = state == NarrationState.Playing || state == NarrationState.Paused;

            SetText(titleText, state == NarrationState.None ? noNarrationTitle : manager.currentLandmarkName ?? "");

            // 进度条和时间
            float length = state == NarrationState.None ? 0f : manager.audioSource.clip.length;
            float time = active ? manager.audioSource.time : 0f;
            // 进度条不必每帧都动：每改一次 RectTransform，整个 Canvas 都要重新合批。
            // 变化超过 ProgressStep（820 宽的进度条上约 1.6 个单位）才更新；归零时立即更新。
            float progress = length > 0f ? Mathf.Clamp01(time / length) : 0f;
            if (progress <= 0f || Mathf.Abs(progress - Progress) >= ProgressStep) Progress = progress;
            if (progressFill != null && !Mathf.Approximately(progressFill.anchorMax.x, Progress))
                progressFill.anchorMax = new Vector2(Progress, progressFill.anchorMax.y);
            int elapsed = Mathf.FloorToInt(time);
            int total = Mathf.FloorToInt(length);
            if (timeText != null && (elapsed != shownElapsed || total != shownTotal))
            {
                shownElapsed = elapsed;
                shownTotal = total;
                timeText.text = Clock(elapsed) + " / " + Clock(total);
            }

            // 字幕：播放或暂停时显示当前句，否则显示一句提示；设置里关掉字幕时，播放或暂停中显示 subtitleOff。
            ApplyTextSize();
            bool hidden = active && !TourSettings.SubtitlesOn;
            if (subtitleOff != null && subtitleOff.activeSelf != hidden) subtitleOff.SetActive(hidden);
            if (subtitleText != null && subtitleText.gameObject.activeSelf == hidden) subtitleText.gameObject.SetActive(!hidden);
            if (subtitleText != null && !hidden)
            {
                string subtitle = active ? (track != null ? track.CurrentText : "")
                    : state == NarrationState.None ? noNarrationHint : idleHint;
                SetText(subtitleText, subtitle);
                if (theme != null)
                {
                    Color color = active ? theme.textColor : theme.secondaryTextColor;
                    if (subtitleText.color != color) subtitleText.color = color;
                }
            }

            if (!buttonsShown || state != shownState)
            {
                buttonsShown = true;
                shownState = state;
                ShowButtons(state);
            }
        }

        void ShowButtons(NarrationState state)
        {
            bool playable = state != NarrationState.None;
            if (playButton != null) playButton.interactable = playable;
            if (replayButton != null) replayButton.interactable = playable;

            SetText(playLabel, state == NarrationState.Playing ? pauseText : state == NarrationState.Paused ? resumeText : playText);
            var sprite = state == NarrationState.Playing ? pauseSprite : playSprite;
            if (playIcon != null && sprite != null) playIcon.sprite = sprite;

            if (theme == null) return;
            // 禁用态：文字和图标变淡，与导航栏的禁用按钮一致；底色由 Button 的 ColorTint 给出。
            Color disabled = theme.secondaryTextColor;
            disabled.a = 0.45f;
            SetContentColor(playLabel, playIcon, playable ? theme.primaryButton.label : disabled);
            SetContentColor(replayLabel, replayIcon, playable ? theme.secondaryButton.label : disabled);
        }

        /// <summary>按设置里的字号调整字幕的自动缩放范围（标准 36→32，大 44→36）。</summary>
        void ApplyTextSize()
        {
            if (subtitleText == null) return;
            int large = TourSettings.LargeText ? 1 : 0;
            if (large == appliedLarge) return;
            if (standardMax < 0f)
            {
                standardMax = subtitleText.fontSizeMax;
                standardMin = subtitleText.fontSizeMin;
            }
            appliedLarge = large;
            subtitleText.fontSizeMax = large == 1 ? largeSubtitleSize : standardMax;
            subtitleText.fontSizeMin = large == 1 ? largeSubtitleMinSize : standardMin;
            subtitleText.fontSize = subtitleText.fontSizeMax;
        }

        static void SetContentColor(TMP_Text label, Graphic icon, Color color)
        {
            if (label != null) label.color = color;
            if (icon != null) icon.color = color;
        }

        static void SetText(TMP_Text target, string value)
        {
            if (target != null && target.text != value) target.text = value;
        }

        /// <summary>"分:秒"。</summary>
        static string Clock(int seconds)
        {
            return (seconds / 60) + ":" + (seconds % 60).ToString("00");
        }
    }
}
