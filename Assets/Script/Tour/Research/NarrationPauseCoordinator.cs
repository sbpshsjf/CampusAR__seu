using SRTP.Tour.UI;
using UnityEngine;

namespace SRTP.Tour.Research
{
    /// <summary>
    /// 固定语音和第二层之间的切换（A/C 实验，2026-10-16，两组相同）：
    /// - D01：导览会话里打开问答面板（含目录视图）、互动展台（2026-10-19，展品有声音）或开始语音输入时，讲解正在播就暂停；问答面板（或之后打开的别的面板）关闭、
    ///   讲解还停在这次暂停时，显示原有的「讲解已暂停［继续讲解］［不用了］」提示条（8 s，不自动续播）。离开地点、结束参观时不提示。
    ///   进后台暂停的讲解（任务 13）回到前台后也走这里。
    /// - O1：固定语音自然播完时讲解面板开着，系统收起它（关闭原因 auto_narration_end，不算游客主动关闭）。
    /// - 续播提示条的出现和结果写进研究日志。
    /// 没有会话时什么都不做。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NarrationPauseCoordinator : MonoBehaviour
    {
        public const string PausedByQa = "qa_panel", PausedByVoice = "voice_input", PausedByApp = "app_paused", PausedByExhibit = "exhibit_panel";

        public NarrationResumePrompt resumePrompt;
        public QALocalVoiceInput voiceInput;

        bool voiceBusy;

        void OnEnable()
        {
            PanelManager.PanelOpened += OnPanelOpened;
            PanelManager.PanelClosed += OnPanelClosed;
            NarrationResumePrompt.Outcome += OnPromptOutcome;
            if (voiceInput != null) voiceInput.Changed += OnVoiceChanged;
        }

        void OnDisable()
        {
            PanelManager.PanelOpened -= OnPanelOpened;
            PanelManager.PanelClosed -= OnPanelClosed;
            NarrationResumePrompt.Outcome -= OnPromptOutcome;
            if (voiceInput != null) voiceInput.Changed -= OnVoiceChanged;
            if (NarrationTracker.Instance != null) NarrationTracker.Instance.NaturalEnd -= OnNaturalEnd;
        }

        void Start()
        {
            if (resumePrompt == null) resumePrompt = FindObjectOfType<NarrationResumePrompt>();
            if (NarrationTracker.Instance != null) NarrationTracker.Instance.NaturalEnd += OnNaturalEnd;
        }

        static bool PausedBySecondLayer(NarrationTracker tracker)
        {
            return tracker != null && tracker.State == NarrationTracker.StatePaused
                && (tracker.PausedBy == PausedByQa || tracker.PausedBy == PausedByVoice || tracker.PausedBy == PausedByApp || tracker.PausedBy == PausedByExhibit);
        }

        void OnPanelOpened(string id)
        {
            if (!ResearchSession.TourRulesActive || (id != PanelManager.QaId && id != PanelManager.ExhibitId)) return;
            var tracker = NarrationTracker.Instance;
            if (tracker != null && tracker.State == NarrationTracker.StatePlaying) tracker.PauseFor(id == PanelManager.ExhibitId ? PausedByExhibit : PausedByQa);
        }

        void OnPanelClosed(string id, string reason)
        {
            if (!ResearchSession.TourRulesActive || reason == "leave" || reason == "end_session") return;
            OfferIfPaused();
        }

        /// <summary>讲解停在第二层（问答、语音、后台）造成的暂停：交给提示条（它在本帧末尾、没有面板开着时才出现）。</summary>
        public void OfferIfPaused()
        {
            if (resumePrompt != null && resumePrompt.isActiveAndEnabled && PausedBySecondLayer(NarrationTracker.Instance)) resumePrompt.Offer();
        }

        void OnVoiceChanged(QALocalVoiceInput source)
        {
            bool busy = source != null && source.Busy;
            bool started = busy && !voiceBusy;
            voiceBusy = busy;
            if (!started || !ResearchSession.TourRulesActive) return;
            ResearchLog.Write("voice_input_start");
            var tracker = NarrationTracker.Instance;
            if (tracker != null && tracker.State == NarrationTracker.StatePlaying) tracker.PauseFor(PausedByVoice);
        }

        void OnNaturalEnd(int playbackId)
        {
            if (!ResearchSession.TourRulesActive || PanelManager.Instance == null || PanelManager.Instance.CurrentId != PanelManager.NarrationId) return;
            PanelManager.Instance.CloseCurrentFor("auto_narration_end");
            ResearchLog.Write("narration_panel_auto_closed", "playbackId", playbackId.ToString());
        }

        void OnPromptOutcome(string outcome)
        {
            if (!ResearchSession.TourRulesActive) return;
            var tracker = NarrationTracker.Instance;
            ResearchLog.Write("resume_prompt_" + outcome, "playbackId", tracker != null ? tracker.PlaybackId.ToString() : "0");
        }
    }
}
