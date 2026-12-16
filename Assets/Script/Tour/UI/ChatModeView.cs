using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 叮东对话问答（2026-10-25，设计 §5、草稿 1）：问答面板（Question）打开时是「和叮东面对面聊天」。挂在 Question 上，由 ApplyChatMode 生成和接线。
    /// 回答、思考中、失败、翻页、朗读跟页仍由 QAPanelView 负责（它画在回答气泡里）；这里只管对话模式自己的事：
    /// - 打开：隐藏菜单（NavMenu.Hidden）、顶部状态条、提示行、地标标题牌；没有会话时暂停讲解（会话里由 NarrationPauseCoordinator 暂停）；
    ///   叮东走到 stand 的位置（AvatarPresenter.EnterChat），走到位（Ready）后用龙铃说问候（只有声音，字写在回答气泡里），到位前语音按钮不可点；
    /// - 语音：识别出文字就直接发送（不再经过输入框确认）；没听清时叮东说「我没听清，再说一次吧」；识别结果回来时对话已结束就丢掉；
    /// - 语音不可用：语音按钮换成「打字提问」，点了弹 PICO 键盘，输完自动发送；
    /// - 游客的问题（语音、打字、起始问题卡、追问卡）都显示在右上的游客气泡里；
    /// - 关闭（结束对话、离开地点、结束参观等任何原因）：恢复上面隐藏的东西，取消录音，叮东挥手后走回（AvatarPresenter.ExitChat）。
    /// </summary>
    [DefaultExecutionOrder(100)] // 排在 QAPanelView 之后：它每次重画都会改语音按钮的可点状态
    [DisallowMultipleComponent]
    public sealed class ChatModeView : MonoBehaviour
    {
        public const string GreetLine = "想问我什么呀？", NoSpeechLine = "我没听清，再说一次吧", NoVoiceLine = "我现在听不到声音，可以打字问我哦";
        public const string EndLabel = "结束对话", TypeLabel = "打字提问";
        public const float VisitorFontSize = 38f, VisitorLargeFontSize = 44f;
        public const float VisitorMinWidth = 132f, VisitorMaxWidth = 840f;
        public const float VisitorBottom = 644f, VisitorMinHeight = 72f, VisitorMaxHeight = 350f;
        public const float VisitorPaddingX = 26f, VisitorPaddingY = 12f;

        public static ChatModeView Instance { get; private set; }
        /// <summary>进入 / 退出对话时触发（true = 进入）。订阅方的异常只记日志。</summary>
        public static event Action<bool> ActiveChanged;
        /// <summary>叮东走到位（可以说话了）时触发（2026-10-28：C 组这时出起始问题卡）。订阅方的异常只记日志。</summary>
        public static event Action Arrived;

        [Header("由 ApplyChatMode 接线")]
        public QAPanelView view;
        public QAPanelController controller;
        public QALocalVoiceInput voiceInput;
        [Tooltip("叮东站位：叮东身体所在的视角范围（中心和高度）")]
        public RectTransform stand;
        public GameObject visitorBubble;
        public TMP_Text visitorText;
        [Tooltip("游客气泡的右沿（Question 本地坐标）")]
        public float visitorRight = 420f;
        public Button typeButton;
        [Tooltip("对话时要隐藏的界面（顶部状态条、提示行）")]
        public GameObject[] hideWhileChatting = new GameObject[0];

        public bool Active { get; private set; }
        /// <summary>叮东走到位了（之前语音按钮不可点）。</summary>
        public bool Ready { get; private set; }
        /// <summary>正在用 PICO 键盘打字。</summary>
        public bool Typing { get; private set; }
        public string VisitorQuestion { get { return visitorText != null && visitorBubble != null && visitorBubble.activeSelf ? visitorText.text : ""; } }

        AvatarPresenter presenter;
        bool subscribed;
        bool pausedNarration; // 没有会话时是这里暂停的讲解：结束对话后由「继续讲解」提示条询问
        bool wasRecording;

        void Awake()
        {
            Instance = this;
            if (controller == null) controller = FindObjectOfType<QAPanelController>(true);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnEnable()
        {
            Active = true;
            Ready = false;
            wasRecording = false;
            Typing = false;
            SetVisitor("");
            presenter = AvatarPresenter.Instance;
            if (!subscribed)
            {
                QAPanelController.StateChanged += OnQaState;
                TourSettings.Changed += OnVisitorSettingsChanged;
                if (voiceInput != null) voiceInput.Changed += OnVoice;
                if (presenter != null) presenter.ChatPhaseChanged += OnPhase;
                if (view != null && view.questionInput != null) { view.questionInput.onSubmit.AddListener(OnTyped); view.questionInput.onEndEdit.AddListener(OnTyped); }
                PanelManager.PanelClosed += OnPanelClosed;
                subscribed = true;
            }
            if (NavMenu.Instance != null) NavMenu.Instance.Hidden = true;
            foreach (var go in hideWhileChatting) SetShown(go, false);
            LandmarkTitleCard.SuppressedByChat = true;
            pausedNarration = !SRTP.Tour.Research.ResearchSession.TourRulesActive && NarrationPlayback.State == NarrationState.Playing;
            if (pausedNarration) NarrationPlayback.Pause();
            if (presenter != null && stand != null) presenter.EnterChat(stand);
            if (presenter == null || presenter.Chat == AvatarPresenter.ChatPhase.Standing) OnArrived();
            Raise(true);
        }

        void OnDisable()
        {
            bool was = Active;
            Active = false;
            Ready = false;
            EndTyping();
            if (subscribed)
            {
                QAPanelController.StateChanged -= OnQaState;
                TourSettings.Changed -= OnVisitorSettingsChanged;
                if (voiceInput != null) voiceInput.Changed -= OnVoice;
                if (presenter != null) presenter.ChatPhaseChanged -= OnPhase;
                if (view != null && view.questionInput != null) { view.questionInput.onSubmit.RemoveListener(OnTyped); view.questionInput.onEndEdit.RemoveListener(OnTyped); }
                PanelManager.PanelClosed -= OnPanelClosed;
                subscribed = false;
            }
            if (voiceInput != null) voiceInput.Cancel();
            Hush(); // 问候、「没听清」说到一半结束对话：不再接着说
            if (pausedNarration && !SRTP.Tour.Research.ResearchSession.TourRulesActive && NarrationPlayback.State == NarrationState.Paused)
            {
                var prompt = FindObjectOfType<NarrationResumePrompt>();
                if (prompt != null) prompt.Offer(); // 会话里由 NarrationPauseCoordinator 询问
            }
            pausedNarration = false;
            if (NavMenu.Instance != null) NavMenu.Instance.Hidden = false;
            foreach (var go in hideWhileChatting) SetShown(go, true);
            LandmarkTitleCard.SuppressedByChat = false;
            if (presenter != null) presenter.ExitChat();
            SetVisitor("");
            if (was) Raise(false);
        }

        static void SetShown(GameObject go, bool on)
        {
            if (go == null) return;
            var group = go.GetComponent<CanvasGroup>();
            if (group == null) group = go.AddComponent<CanvasGroup>();
            group.alpha = on ? 1f : 0f;
            group.blocksRaycasts = on;
            group.interactable = on;
        }

        static void Raise(bool active)
        {
            var handler = ActiveChanged;
            if (handler == null) return;
            foreach (Action<bool> h in handler.GetInvocationList())
            {
                try { h(active); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        /// <summary>面板一关（淡出动画开始时）就停止录音和打字：淡出那 0.2 s 里回来的识别结果不再发送。</summary>
        void OnPanelClosed(string id, string reason)
        {
            if (id != PanelManager.QaId) return;
            EndTyping();
            if (voiceInput != null) voiceInput.Cancel();
        }

        /// <summary>问答面板真的开着（不在淡出）。</summary>
        static bool PanelOpen()
        {
            return PanelManager.Instance == null || PanelManager.Instance.IsOpen(PanelManager.QaId);
        }

        void OnPhase(AvatarPresenter.ChatPhase phase)
        {
            if (Active && phase == AvatarPresenter.ChatPhase.Standing) OnArrived();
        }

        void OnArrived()
        {
            if (Ready) return;
            Ready = true;
            if (view != null) view.Render(); // 重新算语音按钮能不能点（走过来时被关掉了）
            Say(QAVoiceAvailability.IsAvailable ? GreetLine : NoVoiceLine);
            var handler = Arrived;
            if (handler != null)
                foreach (Action h in handler.GetInvocationList())
                {
                    try { h(); }
                    catch (Exception e) { Debug.LogException(e); }
                }
        }

        void Say(string line)
        {
            var voice = presenter != null ? presenter.GetComponent<DingdongVoice>() : null;
            if (voice != null) voice.Say(line, 2.5f, false);
        }

        /// <summary>叮东住口（开始录音、结束对话时）：麦克风没有回声消除，会把叮东的声音录进问题里。</summary>
        void Hush()
        {
            var voice = presenter != null ? presenter.GetComponent<DingdongVoice>() : null;
            if (voice != null) voice.Hush();
        }

        // ------------------------------------------------------------ 提问

        void OnQaState(QAPanelController source)
        {
            if (!Active || source != controller) return;
            if (source.State == QAPanelController.QaState.Sending && source.Attempt <= 1) SetVisitor(source.LastQuestion);
        }

        void OnVoice(QALocalVoiceInput source)
        {
            if (!Active || source != voiceInput || !PanelOpen()) return;
            bool recording = source.State == QALocalVoiceInput.VoiceState.Starting || source.State == QALocalVoiceInput.VoiceState.Listening;
            if (recording && !wasRecording) Hush();
            wasRecording = recording;
            if (source.State == QALocalVoiceInput.VoiceState.Recognized && controller != null && controller.State != QAPanelController.QaState.Sending)
                controller.SendQuestion(); // 识别出的文字已由 QALocalVoiceInput 写进输入框
            else if (source.State == QALocalVoiceInput.VoiceState.NoSpeech) Say(NoSpeechLine);
        }

        /// <summary>「打字提问」：显示输入框并选中（弹 PICO 键盘），输完自动发送。</summary>
        public void OnTypeClicked()
        {
            if (!Active || view == null || view.questionInput == null) return;
            Typing = true;
            view.questionInput.text = "";
            view.questionInput.gameObject.SetActive(true);
            view.questionInput.Select();
            view.questionInput.ActivateInputField();
        }

        void OnTyped(string text)
        {
            if (!Active || !Typing || !PanelOpen()) return;
            EndTyping();
            if (string.IsNullOrWhiteSpace(text) || controller == null || controller.State == QAPanelController.QaState.Sending) return;
            controller.SendQuestion();
        }

        void EndTyping()
        {
            if (!Typing) return;
            Typing = false;
            if (view != null && view.questionInput != null) view.questionInput.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------ 游客气泡

        static float VisitorSize { get { return TourSettings.LargeText ? VisitorLargeFontSize : VisitorFontSize; } }

        void OnVisitorSettingsChanged()
        {
            var question = VisitorQuestion;
            if (question.Length > 0 && !Mathf.Approximately(visitorText.fontSize, VisitorSize)) SetVisitor(question);
        }

        void SetVisitor(string text)
        {
            if (visitorBubble == null || visitorText == null) return;
            text = (text ?? "").Trim();
            visitorText.text = text;
            visitorBubble.SetActive(text.Length > 0);
            if (text.Length == 0) return;

            visitorText.enableAutoSizing = false;
            visitorText.fontSize = VisitorSize;
            visitorText.enableWordWrapping = true;
            visitorText.overflowMode = TextOverflowModes.Ellipsis;
            visitorText.richText = false;
            visitorText.parseCtrlCharacters = false;
            visitorText.margin = Vector4.zero;

            const float measureLimit = 100000f;
            Vector2 unwrapped = visitorText.GetPreferredValues(text, measureLimit, measureLimit);
            float width = Mathf.Clamp(Mathf.Ceil(unwrapped.x + 2f * VisitorPaddingX + 2f), VisitorMinWidth, VisitorMaxWidth);
            float innerWidth = width - 2f * VisitorPaddingX;
            float contentHeight = visitorText.GetPreferredValues(text, innerWidth, measureLimit).y;
            visitorText.alignment = unwrapped.x > innerWidth || text.IndexOf('\n') >= 0
                ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Center;

            float height = Mathf.Clamp(Mathf.Ceil(contentHeight) + 2f * VisitorPaddingY + 2f, VisitorMinHeight, VisitorMaxHeight);
            var rect = (RectTransform)visitorBubble.transform;
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(visitorRight - width / 2f, VisitorBottom + height / 2f);
            var label = visitorText.rectTransform;
            var inset = new Vector2(VisitorPaddingX, VisitorPaddingY);
            label.offsetMin = inset;
            label.offsetMax = -inset;
        }

        void LateUpdate()
        {
            if (!Active || view == null) return;
            bool voice = QAVoiceAvailability.IsAvailable;
            if (view.voiceButton != null && !Ready) view.voiceButton.interactable = false;
            if (typeButton != null)
            {
                bool showType = !voice && !Typing;
                if (typeButton.gameObject.activeSelf != showType) typeButton.gameObject.SetActive(showType);
                typeButton.interactable = Ready && (controller == null || controller.State != QAPanelController.QaState.Sending);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            ActiveChanged = null;
        }
    }
}
