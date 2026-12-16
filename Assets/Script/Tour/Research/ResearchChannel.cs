using System.Collections.Generic;
using SRTP.Tour.UI;
using UnityEngine;

namespace SRTP.Tour.Research
{
    /// <summary>
    /// 通道占用（A/B/C 2026-10-17，方案 §6.4、§9.2 第 4 类「正在输入或播放」）：返回全部占用的细分原因，没有占用时为空列表。
    /// - channel_panel：有面板开着（含新手引导）。例外：问答面板开着、显示的正是 allowAnsweredRequestId 这一轮的回答、朗读停了、
    ///   输入框没在编辑、没在语音输入——这时追问卡可以贴在面板下方；
    /// - channel_prompt：续播提示条；channel_narration：讲解正在播放（暂停不算）；channel_sending：问答发送中；
    /// - channel_tts：朗读中；channel_voice：语音输入忙；channel_typing：问题输入框在编辑。
    /// 已有卡片（channel_card）由 SupportController 自己判断。
    /// </summary>
    public static class ResearchChannel
    {
        /// <summary>推荐问题卡显示中（InvitationCard 设置）。</summary>
        public static bool InvitationCardShowing { get; set; }

        static QAPanelController qa;
        static QAAnswerSpeech speech;
        static QALocalVoiceInput voice;
        static QAPanelView view;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            InvitationCardShowing = false;
            qa = null;
            speech = null;
            voice = null;
            view = null;
        }

        public static List<string> Blockers(int allowAnsweredRequestId)
        {
            var reasons = new List<string>();
            if (qa == null) qa = Object.FindObjectOfType<QAPanelController>(true);
            if (speech == null) speech = Object.FindObjectOfType<QAAnswerSpeech>(true);
            if (voice == null) voice = Object.FindObjectOfType<QALocalVoiceInput>(true);
            if (view == null) view = Object.FindObjectOfType<QAPanelView>(true);
            bool speaking = speech != null && speech.Speaking;
            bool voiceBusy = voice != null && voice.Busy;
            bool typing = view != null && view.questionInput != null && view.questionInput.isFocused;
            var manager = PanelManager.Instance;
            if (manager != null && manager.CurrentId != "")
            {
                bool answerShown = manager.CurrentId == PanelManager.QaId && allowAnsweredRequestId > 0 && view != null
                    && view.RenderedRequestId == allowAnsweredRequestId && view.Mode == QAPanelView.ModeAnswered;
                if (!(answerShown && !speaking && !typing && !voiceBusy)) reasons.Add(SupportRules.ChannelPanel);
            }
            if (NarrationResumePrompt.Showing) reasons.Add(SupportRules.ChannelPrompt);
            if (NarrationPlayback.State == NarrationState.Playing) reasons.Add(SupportRules.ChannelNarration);
            if (qa != null && qa.State == QAPanelController.QaState.Sending) reasons.Add(SupportRules.ChannelSending);
            if (speaking) reasons.Add(SupportRules.ChannelTts);
            if (voiceBusy) reasons.Add(SupportRules.ChannelVoice);
            if (typing) reasons.Add(SupportRules.ChannelTyping);
            return reasons;
        }
    }
}
