using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 任务 11：问答面板的显示。挂在问答面板 Question 上，只订阅 QAPanelController.StateChanged、读它的状态，
    /// 不改它的请求和重试逻辑；原来的 AnswerText 仍由 QAPanelController 写入，只是不再显示（详细错误在日志里）。
    ///
    /// - 空闲：提示可以问什么、怎么输入；
    /// - 思考中：三个金色圆点依次起伏 + 「思考中...」+ 已等待的秒数；自动重试时说明第几次、为什么；发送和录音暂时不可点；
    /// - 失败：按超时 / 连不上 / 服务器出错 / 返回内容无法识别给出提示、地址和尝试次数，以及「重试」；
    /// - 回答：放不下时分页，右侧「上一页 / 下一页」翻页，不滚动；
    /// - 「服务器」：在卡片里显示当前地址、来源、超时和语音状态，再点「返回」；
    /// - 语音不可用（QAVoiceAvailability）：隐藏「开始录音」，输入框加宽，只保留文字输入。
    /// 上线前清理（2026-10-19）：失败和未设置的提示是游客能懂的话；实验会话（A/B/C，含练习）里不显示「服务器」、地址和失败原因，
    /// 普通导览和没有会话时照旧（研究人员在那里查看、改地址）。技术原因照样写日志。
    /// 任务 12：设置里字号选「大」时，回答正文从 32 号放大到 largeAnswerSize（40 号），重新分页并回到第 1 页。
    /// RAGFlow 接入（2026-10-08）：「服务器」信息多一行接口（RAGFlow / 旧接口、Key 是否已设置），右列多一个「改地址」，
    /// 点它打开数字小键盘（QAServerEditor），这时提问输入行隐藏、底部一行换成「测试」「保存」；「返回」不保存，回到服务器信息。
    /// 新增两种失败（Key 无效、服务器返回错误）和"问答服务器未设置"的提示。
    /// D2 追加（2026-10-10，用户确认）：「开始录音」改为「语音输入」，由 QALocalVoiceInput 在头显本地识别（不弹 PICO 键盘）。
    /// 录音时按钮变「结束说话」（金色），卡片显示「正在听」、已录秒数，三个圆点随音量起伏；识别出的文字填进输入框，
    /// 卡片显示「已识别」，用户确认后点「发送」。录音、识别时「发送」和输入框暂时不可点。点输入框仍是 PICO 键盘手动输入。
    /// 回答朗读（2026-10-12，用户确认）：显示回答时右列多一个「停止 / 朗读」（QAAnswerSpeech 把回答念出来；模型加载失败时隐藏）；
    /// 回答有多页时读到哪句就翻到那句所在的页，朗读中用户自己翻过页就不再自动翻；「服务器」信息多一行「朗读」。
    /// A/C 实验（2026-10-16，两组相同）：导览会话里回答后面接「【资料来源】」和逐条来源（RagflowProtocol.SourceBlock），一起分页；
    /// 朗读只读正文（跟读翻页仍按正文对齐：正文是分页文字的前缀）。回答第一次在打开着的面板里显示出来时触发 AnswerRendered。
    /// A/B/C（2026-10-17，方案 Q2）：话题目录（「不知道问什么？看看话题」）已删除，B、C 组都只有自由提问；空出的一行留给 C 组的追问卡。
    /// 叮东对话问答（2026-10-25）：面板改成和叮东对话（ApplyChatMode 重排，ChatModeView 管进入 / 退出和自动发送）。这里画叮东头顶的回答气泡：
    /// 文案换成叮东的口吻；没有「服务器」「改地址」、输入框和「发送」（语音不可用时由 ChatModeView 临时打开输入框）；
    /// 来源不再接在正文后，改成气泡底部一行「资料：…」（sourceLine）；思考中的秒数只在普通导览的补充说明里。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class QAPanelView : MonoBehaviour
    {
        public UITheme theme;
        public QAPanelController controller;

        [Header("回答卡片里的内容区")]
        public RectTransform content;
        public GameObject stateGroup;
        public Image stateIcon;
        public RectTransform thinkingDots;
        public Image[] dots = new Image[0];
        public TMP_Text stateTitle;
        public TMP_Text stateMessage;
        public TMP_Text stateDetail;
        public Button retryButton;
        public TMP_Text answerBody;
        public GameObject serverInfo;
        public TMP_Text serverInfoText;

        [Header("右列")]
        public Button serverButton;
        public Image serverButtonIcon;
        public TMP_Text serverButtonLabel;
        public Button prevButton;
        public Button nextButton;
        public TMP_Text pageText;

        [Header("输入行")]
        public TMP_InputField questionInput;
        public Button voiceButton;
        public Button sendButton;
        [Tooltip("D2 追加：头显本地语音输入（「语音输入」按钮调用它）")]
        public QALocalVoiceInput voiceInput;
        public Vector2 inputPositionWithVoice = new Vector2(-216f, -264f);
        public Vector2 inputSizeWithVoice = new Vector2(620f, 64f);
        public Vector2 inputPositionTextOnly = new Vector2(-108f, -264f);
        public Vector2 inputSizeTextOnly = new Vector2(836f, 64f);

        [Header("任务 12：大字号")]
        public float largeAnswerSize = 40f;

        [Header("RAGFlow 接入：改地址")]
        public Button editButton;
        public QAServerEditor editor;

        [Header("回答朗读（2026-10-12）")]
        [Tooltip("把回答念出来的组件（挂在 Question 上）")]
        public QAAnswerSpeech speech;
        [Tooltip("右列「停止 / 朗读」：只在显示回答时出现，模型加载失败时隐藏")]
        public Button speechButton;

        [Header("叮东对话问答（2026-10-25）")]
        [Tooltip("气泡底部的来源行「资料：…」")]
        public TMP_Text sourceLine;

        [Header("排版与动画")]
        public float stackGap = 14f;
        public float iconSize = 64f;
        public float dotsHeight = 32f;
        [Tooltip("三个圆点起伏一轮的时间（秒）；0.83 Hz，低于路线规定的 3 Hz")]
        public float dotPeriod = 1.2f;
        [Tooltip("「思考中...」的点每隔多少秒多一个")]
        public float titleDotInterval = 0.4f;

        public const string ModeIdle = "idle", ModeSending = "sending", ModeAnswered = "answered", ModeFailed = "failed", ModeRejected = "rejected", ModeServer = "server";
        public const string ModeServerEdit = "serverEdit"; // RAGFlow 接入：改地址
        public const string ModeVoice = "voice"; // D2 追加：语音输入的状态
        public const string VoiceLabel = "点我说话", VoiceStopLabel = "说完了", VoiceWaitLabel = "请稍等", VoiceRecognizingLabel = "识别中";
        public const string ThinkingMessage = "叮东正在想...", RetryLabel = "再试一次";
        public const string EditHint = "IP 变了：点右侧「改地址」直接在头显里改";

        readonly List<string> pages = new List<string>();
        bool dirty;
        string renderedAnswer;
        string renderedKey; // A/C 实验：正文 + 来源（变了才重新分页）
        int renderedSerial = -1; // A/C 实验：已经报告过「实际呈现」的请求编号
        UIPanelAnimator panelAnimator;

        /// <summary>A/C 实验：某次请求的回答第一次在打开着的面板里显示出来（view、请求编号）。</summary>
        public static event Action<QAPanelView, int> AnswerRendered;
        /// <summary>A/B/C（2026-10-17）：已呈现字数变大（view、请求编号、字数、page / tts）：翻到过的最大页末尾，或朗读读到的句子末尾（在正文里的位置）。</summary>
        public static event Action<QAPanelView, int, int, string> AnswerPresented;
        /// <summary>A/B/C：游客点了问题输入框（准备打字）。</summary>
        public static event Action<QAPanelView> InputFocused;

        /// <summary>A/B/C：当前显示的回答是哪一次请求的（还没显示过为 -1）。</summary>
        public int RenderedRequestId { get { return renderedSerial; } }
        /// <summary>A/B/C：面板上显示的回答正文（不含来源）。</summary>
        public string RenderedAnswer { get { return renderedAnswer ?? ""; } }
        int renderedFullLength;
        int presentedSerial = -1;
        int presentedChars;

        /// <summary>第 index 页的末尾在分页文字（正文 + 来源）里的位置；页码越界时为 0。</summary>
        public int PageEnd(int index)
        {
            if (index < 0 || index >= pages.Count) return 0;
            return index + 1 < pageStarts.Length ? pageStarts[index + 1] : renderedFullLength;
        }

        string shownLandmark;
        int shownSeconds = -1;
        int shownTitleDots = -1;
        float nextDotFrame;
        float standardAnswerSize = -1f;
        bool voiceStyleSaved;
        ColorBlock voiceColors;
        Color voiceLabelColor;
        bool voiceHighlighted;
        int[] pageStarts = new int[0];
        int followedStartCount = -1;
        int followedSegment = -1;

        /// <summary>当前显示的是哪一种（回归检查用）。</summary>
        public string Mode { get; private set; } = ModeIdle;
        public bool ServerViewOpen { get; private set; }
        /// <summary>RAGFlow 接入：数字小键盘开着。</summary>
        public bool EditorOpen { get { return editor != null && editor.IsOpen; } }

        /// <summary>上线前清理：实验会话（A/B/C，含练习）里不给游客看技术细节和「服务器」。</summary>
        public static bool HideTechnical { get { return SRTP.Tour.Research.ResearchSession.Logging; } }
        public int PageIndex { get; private set; }
        public int PageCount { get { return pages.Count; } }
        public IList<string> Pages { get { return pages.AsReadOnly(); } }
        /// <summary>回答朗读：读到下一页的内容时自动翻页；本次朗读中用户自己翻过页就为 false，下次开始朗读时恢复。</summary>
        public bool FollowingSpeech { get; private set; } = true;

        void Awake()
        {
            if (controller == null) controller = FindObjectOfType<QAPanelController>(true);
        }

        void OnEnable()
        {
            QAPanelController.StateChanged += OnStateChanged;
            TourSettings.Changed += OnSettingsChanged;
            if (editor != null) editor.Saved += OnEditorSaved;
            if (voiceInput != null) voiceInput.Changed += OnVoiceChanged;
            ApplyTextSize();
            // 现场改了 qa_config.json：重新打开面板即生效（文件没变时不重读）。
            QAServerConfig.Apply(false);
            if (QAVoiceAvailability.Refresh()) QALocalVoiceInput.Preload(); // D2 追加：后台加载识别模型（只加载一次）
            QAAnswerSpeech.Preload(); // 回答朗读：后台加载合成模型（只加载一次，等识别模型加载完再开始）
            if (speech != null)
            {
                speech.Changed += OnSpeechChanged;
                speechCompleted = speech.CompletedCount;
            }
            if (questionInput != null) questionInput.onSelect.AddListener(OnInputSelected);
            ServerViewOpen = false;
            if (editor != null) editor.Close();
            ApplyVoiceLayout();
            dirty = true;
        }

        void OnDisable()
        {
            QAPanelController.StateChanged -= OnStateChanged;
            TourSettings.Changed -= OnSettingsChanged;
            if (editor != null) editor.Saved -= OnEditorSaved;
            if (voiceInput != null) voiceInput.Changed -= OnVoiceChanged;
            if (speech != null) speech.Changed -= OnSpeechChanged;
            if (questionInput != null) questionInput.onSelect.RemoveListener(OnInputSelected);
        }

        void OnInputSelected(string text)
        {
            var handler = InputFocused;
            if (handler == null) return;
            try { handler(this); }
            catch (Exception e) { Debug.LogException(e); }
        }

        int speechCompleted;

        void OnSpeechChanged(QAAnswerSpeech source)
        {
            ApplySpeechButton();
            if (source == null) return;
            // A/B/C（方案 §4.2）：朗读的已呈现位置 = 已经读完的最后一句的末尾（不管是否跟读翻页）。
            // 第 k 句开始播时，前面的句子都读完了 → 算到第 k 句开头；正在读的这句要等下一句开始或整段读完才算。
            bool ours = Mode == ModeAnswered && source.Text == renderedAnswer;
            if (ours && source.Speaking && source.SegmentIndex >= 0 && source.SegmentIndex < source.Segments.Count)
                ReportPresented(source.Segments[source.SegmentIndex].start, "tts");
            if (!source.Speaking && source.CompletedCount != speechCompleted)
            {
                speechCompleted = source.CompletedCount;
                if (ours) ReportPresented((renderedAnswer ?? "").Length, "tts"); // 整段读完
            }
        }

        /// <summary>A/B/C：已呈现字数只增不减；只报告当前显示的这次请求，面板开着、没在淡出时才算。</summary>
        void ReportPresented(int chars, string by)
        {
            if (controller == null || renderedSerial != controller.RequestSerial || !isActiveAndEnabled) return;
            if (panelAnimator == null) panelAnimator = GetComponent<UIPanelAnimator>();
            if (panelAnimator != null && panelAnimator.IsHiding) return;
            chars = Mathf.Clamp(chars, 0, (renderedAnswer ?? "").Length);
            if (presentedSerial != renderedSerial) { presentedSerial = renderedSerial; presentedChars = 0; }
            if (chars <= presentedChars) return;
            presentedChars = chars;
            var handler = AnswerPresented;
            if (handler == null) return;
            try { handler(this, renderedSerial, chars, by); }
            catch (Exception e) { Debug.LogException(e); }
        }

        void OnVoiceChanged(QALocalVoiceInput source)
        {
            if (source.ShowsCard) ServerViewOpen = false; // 语音的状态显示在卡片上
            dirty = true;
        }

        void OnSettingsChanged()
        {
            if (ApplyTextSize()) dirty = true;
        }

        /// <summary>按设置里的字号设置回答正文的字号；变了就清掉分页，下次重画时按新排版分页（回到第 1 页）。</summary>
        bool ApplyTextSize()
        {
            if (answerBody == null) return false;
            if (standardAnswerSize < 0f) standardAnswerSize = answerBody.fontSize;
            float size = TourSettings.LargeText ? largeAnswerSize : standardAnswerSize;
            if (Mathf.Approximately(answerBody.fontSize, size)) return false;
            answerBody.fontSize = size;
            renderedAnswer = null;
            renderedKey = null;
            return true;
        }

        void OnStateChanged(QAPanelController source)
        {
            if (source != controller) return;
            ServerViewOpen = false; // 有新结果时回到回答
            if (EditorOpen) editor.Close();
            if (voiceInput != null) voiceInput.Dismiss(); // 点了「发送」：卡片显示提问的状态
            dirty = true;
        }

        // ------------------------------------------------------------ 按钮

        public void OnRetryClicked()
        {
            if (controller != null) controller.Retry();
        }

        /// <summary>
        /// 叮东对话问答（2026-10-25）：对话里没有「服务器」，点了什么也不做（RAGFlow 备用时改地址用电脑窗口 + adb）。
        /// 原来的服务器信息页 / 改地址逻辑见备份 叮东对话问答_20261025_144105 里的 QAPanelView.cs；按钮和 QAServerEditor 还在场景里（隐藏）。
        /// </summary>
        public void OnServerClicked()
        {
        }

        /// <summary>RAGFlow 接入：服务器信息页的「改地址」。</summary>
        public void OnEditClicked()
        {
            if (editor == null || !ServerViewOpen) return;
            editor.Open();
            Render();
        }

        void OnEditorSaved(QAServerEditor source)
        {
            ServerViewOpen = true; // 保存后回到服务器信息，显示新地址和来源
            Render();
        }

        public void OnPrevClicked()
        {
            StopFollowing();
            SetPage(PageIndex - 1);
        }

        public void OnNextClicked()
        {
            StopFollowing();
            SetPage(PageIndex + 1);
        }

        /// <summary>回答朗读：朗读中用户自己翻页，本次朗读不再自动翻页。</summary>
        void StopFollowing()
        {
            if (speech != null && speech.Speaking) FollowingSpeech = false;
        }

        // ------------------------------------------------------------ 每帧

        void Update()
        {
            UpdateSpeechFollow();
            var state = controller != null ? controller.State : QAPanelController.QaState.Idle;
            if (state == QAPanelController.QaState.Idle && !ServerViewOpen && Mode != ModeVoice && LandmarkName() != shownLandmark) dirty = true;
            if (Mode == ModeVoice)
            {
                UpdateVoice();
                return;
            }
            if (Mode != ModeSending) return;

            float t = Time.unscaledTime;
            AnimateDots(t);
            AnimateTitle(t, "思考中");
            int seconds = controller != null ? Mathf.Max(0, Mathf.FloorToInt(Time.realtimeSinceStartup - controller.RequestStartTime)) : 0;
            if (seconds != shownSeconds)
            {
                shownSeconds = seconds;
                if (sendingShowsSeconds && stateDetail != null) stateDetail.text = WaitDetail(seconds); // 只在普通导览里显示秒数
            }
        }

        /// <summary>
        /// 圆点依次起伏。场景里只有一个 Canvas：圆点 20 Hz 更新就够平滑，透明度用 CanvasRenderer.SetAlpha（不重建网格），
        /// 减少整个 Canvas 的重建。level ≥ 0 时（语音「正在听」）起伏幅度跟着音量走。
        /// </summary>
        void AnimateDots(float t, float level = -1f)
        {
            if (t < nextDotFrame) return;
            nextDotFrame = t + 0.05f;
            for (int i = 0; i < dots.Length; i++)
            {
                if (dots[i] == null) continue;
                float phase = t / Mathf.Max(0.1f, dotPeriod) - i * 0.18f;
                float v = 0.5f + 0.5f * Mathf.Sin(phase * 2f * Mathf.PI);
                if (level >= 0f) v = Mathf.Clamp01(level * (0.6f + 0.4f * v));
                dots[i].rectTransform.localScale = Vector3.one * (0.75f + 0.35f * v);
                dots[i].canvasRenderer.SetAlpha(0.35f + 0.65f * v);
            }
        }

        void AnimateTitle(float t, string title)
        {
            int titleDots = 1 + (int)(t / Mathf.Max(0.1f, titleDotInterval)) % 3;
            if (titleDots == shownTitleDots) return;
            shownTitleDots = titleDots;
            // 用透明的点占位，标题宽度不变，居中的文字不会左右跳。
            if (stateTitle != null) stateTitle.text = title + new string('.', titleDots) + "<alpha=#00>" + new string('.', 3 - titleDots);
        }

        /// <summary>D2 追加：语音的「正在打开麦克风 / 正在听 / 识别中」每帧更新圆点、标题和已录秒数。</summary>
        void UpdateVoice()
        {
            if (voiceInput == null) return;
            float t = Time.unscaledTime;
            switch (voiceInput.State)
            {
                case QALocalVoiceInput.VoiceState.Listening:
                    AnimateDots(t, voiceInput.Level);
                    AnimateTitle(t, "正在听");
                    int seconds = Mathf.FloorToInt(voiceInput.ListenSeconds);
                    if (seconds != shownSeconds)
                    {
                        shownSeconds = seconds;
                        if (stateDetail != null) stateDetail.text = ListenDetail(seconds, voiceInput.maxSeconds);
                    }
                    break;
                case QALocalVoiceInput.VoiceState.Starting:
                    AnimateDots(t);
                    AnimateTitle(t, "正在打开麦克风");
                    break;
                case QALocalVoiceInput.VoiceState.Recognizing:
                    AnimateDots(t);
                    AnimateTitle(t, "识别中");
                    break;
            }
        }

        static string ListenDetail(int seconds, float maxSeconds)
        {
            return "已录 " + seconds + " 秒（最长 " + Mathf.RoundToInt(maxSeconds) + " 秒）";
        }

        /// <summary>回答朗读：每开始一次朗读恢复跟随；读到的句子换了，就翻到这句所在的页（读的文字和显示的回答相同时）。</summary>
        void UpdateSpeechFollow()
        {
            if (speech == null) return;
            if (speech.StartCount != followedStartCount)
            {
                followedStartCount = speech.StartCount;
                followedSegment = -1;
                FollowingSpeech = true;
            }
            if (Mode != ModeAnswered || !FollowingSpeech || !speech.Speaking) return;
            int segment = speech.SegmentIndex;
            if (segment < 0 || segment == followedSegment) return;
            followedSegment = segment;
            if (speech.Text != renderedAnswer) return;
            var segments = speech.Segments;
            if (segment >= segments.Count) return;
            int page = PageOf(pageStarts, segments[segment].start);
            if (page != PageIndex) SetPage(page);
        }

        void LateUpdate()
        {
            // 量文字排版要等 TMP 自己初始化好：面板第一次打开时 OnEnable 早于子物体 TMP 的 Awake。
            if (dirty)
            {
                dirty = false;
                Render();
            }
        }

        // ------------------------------------------------------------ 显示

        /// <summary>按当前状态重画（回归检查也可以直接调用）。</summary>
        public void Render()
        {
            RenderContent();
            ApplySpeechButton();
        }

        void RenderContent()
        {
            dirty = false;
            var state = controller != null ? controller.State : QAPanelController.QaState.Idle;
            bool busy = state == QAPanelController.QaState.Sending;
            bool voiceBusy = voiceInput != null && voiceInput.Busy;
            if (sendButton != null) sendButton.interactable = !busy && !voiceBusy;
            if (voiceButton != null) voiceButton.interactable = !busy && (voiceInput == null || voiceInput.CanClick);
            if (questionInput != null) questionInput.interactable = !voiceBusy; // 录音、识别时不弹键盘
            ApplyVoiceButton();
            if (ServerViewOpen || EditorOpen) // 叮东对话问答：对话里没有服务器信息和改地址
            {
                if (EditorOpen) editor.Close();
                ServerViewOpen = false;
            }
            if (serverButton != null && serverButton.gameObject.activeSelf) serverButton.gameObject.SetActive(false);
            SetServerButton(ServerViewOpen || EditorOpen);
            SetInputRow(!EditorOpen);
            if (editButton != null) editButton.gameObject.SetActive(ServerViewOpen && !EditorOpen && editor != null);

            if (EditorOpen)
            {
                Mode = ModeServerEdit;
                ShowParts(false, false, false);
                SetPager(false);
                return;
            }

            if (ServerViewOpen)
            {
                Mode = ModeServer;
                ShowParts(false, false, true);
                if (serverInfoText != null) serverInfoText.text = ServerInfo();
                SetPager(false);
                return;
            }

            if (voiceInput != null && voiceInput.ShowsCard && !busy)
            {
                ShowVoice();
                return;
            }

            switch (state)
            {
                case QAPanelController.QaState.Sending: ShowSending(); break;
                case QAPanelController.QaState.Answered: ShowAnswer(controller.LastAnswer); break;
                case QAPanelController.QaState.Failed: ShowFailed(); break;
                case QAPanelController.QaState.Rejected: ShowRejected(controller.RejectReason); break;
                default: ShowIdle(); break;
            }
        }

        void ShowIdle()
        {
            Mode = ModeIdle;
            shownLandmark = LandmarkName();
            Stack("question_answer", theme != null ? theme.accentColor : Color.white, false, ChatModeView.GreetLine, IdleMessage(QAVoiceAvailability.IsAvailable), "", false, false);
        }

        /// <summary>叮东对话问答：空闲时气泡里的说明。</summary>
        public static string IdleMessage(bool voice)
        {
            return voice ? "点下面的「" + VoiceLabel + "」，说出你的问题" : "点下面的「" + ChatModeView.TypeLabel + "」，输入你的问题";
        }

        bool sendingShowsSeconds;

        static string WaitDetail(int seconds) { return "已等待 " + seconds + " 秒"; }

        /// <summary>
        /// 没有识别到地标时的提示。任务 D1（2026-10-10）：RAGFlow 接口不识别地标也能提问（助手查全部知识库，含 seu_global）；
        /// 旧接口仍要先对准地标。
        /// </summary>
        string NoLandmarkHint()
        {
            return controller != null && controller.protocol == QAPanelController.QaProtocol.Ragflow
                ? "没有选择地标时，可以问关于四牌楼校区的问题；选择地标后问得更准"
                : "先选择一个地标，再问我关于它的问题";
        }

        void ShowSending()
        {
            Mode = ModeSending;
            shownSeconds = -1;
            shownTitleDots = -1;
            nextDotFrame = 0f;
            string note = "";
            if (controller != null && controller.LastFailedAttempt > 0)
                note = RetryNote(HideTechnical, controller.LastFailedAttempt, controller.Attempt, ShortReason(controller.LastFailureKind, controller.LastHttpCode));
            sendingShowsSeconds = note.Length == 0 && !HideTechnical;
            Stack(null, Color.white, true, "思考中...", ThinkingMessage, sendingShowsSeconds ? WaitDetail(0) : note, false, true);
            Update(); // 立刻写入圆点、标题和秒数
        }

        /// <summary>D2 追加：语音输入的各个状态。</summary>
        void ShowVoice()
        {
            Mode = ModeVoice;
            shownSeconds = -1;
            shownTitleDots = -1;
            nextDotFrame = 0f;
            Color gold = theme != null ? theme.accentColor : Color.white;
            switch (voiceInput.State)
            {
                case QALocalVoiceInput.VoiceState.Starting:
                    Stack(null, gold, true, "正在打开麦克风...", "第一次使用时，请在弹出的窗口里允许使用麦克风", "", false, true);
                    break;
                case QALocalVoiceInput.VoiceState.Listening:
                    Stack(null, gold, true, "正在听...", "说完点下面的「" + VoiceStopLabel + "」", ListenDetail(0, voiceInput.maxSeconds), false, true);
                    break;
                case QALocalVoiceInput.VoiceState.Recognizing:
                    Stack(null, gold, true, "识别中...", "正在把语音转成文字", "", false, true);
                    break;
                case QALocalVoiceInput.VoiceState.Recognized: // 叮东对话问答：识别出来就直接发送（ChatModeView），这里只闪一下
                    Stack(null, gold, true, "识别中...", "正在把语音转成文字", "", false, true);
                    break;
                case QALocalVoiceInput.VoiceState.NoSpeech:
                    Stack("mic_off", gold, false, "没听清", "再说一次吧", "", false, false);
                    break;
                case QALocalVoiceInput.VoiceState.PermissionDenied:
                    Stack("mic_off", gold, false, "需要麦克风权限", "请在头显的系统设置里允许本应用使用麦克风", "", false, false);
                    break;
                default:
                    Stack("error_outline", theme != null ? theme.errorColor : Color.red, false, "语音输入出错了", voiceInput.FailureMessage, "请再点一次「" + VoiceLabel + "」", false, false);
                    break;
            }
            if (voiceInput.Busy) Update(); // 立刻写入圆点和标题
        }

        /// <summary>D2 追加：按钮文字跟着语音状态变；录音时换成金色（主按钮配色），其他时候恢复原来的配色。</summary>
        void ApplyVoiceButton()
        {
            if (voiceButton == null) return;
            var state = voiceInput != null ? voiceInput.State : QALocalVoiceInput.VoiceState.Idle;
            var label = voiceButton.GetComponentInChildren<TMP_Text>(true);
            string text = state == QALocalVoiceInput.VoiceState.Listening ? VoiceStopLabel
                : state == QALocalVoiceInput.VoiceState.Starting ? VoiceWaitLabel
                : state == QALocalVoiceInput.VoiceState.Recognizing ? VoiceRecognizingLabel
                : VoiceLabel;
            if (label != null && label.text != text) label.text = text;

            bool highlight = state == QALocalVoiceInput.VoiceState.Listening && theme != null;
            var voiceIcon = voiceButton.transform.Find("Icon"); // 叮东对话问答：图标跟着变（话筒 / 停止）
            var voiceImage = voiceIcon != null ? voiceIcon.GetComponent<Image>() : null;
            if (voiceImage != null && theme != null)
            {
                var sprite = theme.FindIcon(state == QALocalVoiceInput.VoiceState.Listening ? "stop" : "mic");
                if (sprite != null && voiceImage.sprite != sprite) voiceImage.sprite = sprite;
                voiceImage.color = highlight ? theme.primaryButton.label : theme.secondaryButton.label;
            }
            if (highlight == voiceHighlighted) return;
            if (!voiceStyleSaved)
            {
                voiceStyleSaved = true;
                voiceColors = voiceButton.colors;
                voiceLabelColor = label != null ? label.color : Color.white;
            }
            voiceHighlighted = highlight;
            voiceButton.colors = highlight ? theme.MakeColorBlock(theme.primaryButton, voiceColors) : voiceColors;
            if (label != null) label.color = highlight ? theme.primaryButton.label : voiceLabelColor;
        }

        /// <summary>录音时「语音输入」按钮是不是金色（回归检查用）。</summary>
        public bool VoiceButtonHighlighted { get { return voiceHighlighted; } }

        /// <summary>回答朗读：「停止 / 朗读」只在显示回答时出现（模型加载失败时隐藏）；朗读中（含等待）是「停止」，否则「朗读」。</summary>
        void ApplySpeechButton()
        {
            if (speechButton == null) return;
            bool visible = Mode == ModeAnswered && speech != null && QAAnswerSpeech.CanSpeak; // 龙铃音色：龙铃或离线模型可用就显示
            if (speechButton.gameObject.activeSelf != visible) speechButton.gameObject.SetActive(visible);
            if (!visible) return;
            bool speaking = speech.Speaking;
            var label = speechButton.transform.Find("Label");
            var text = label != null ? label.GetComponent<TMP_Text>() : null;
            string wanted = speaking ? QAAnswerSpeech.StopLabel : QAAnswerSpeech.SpeakLabel;
            if (text != null && text.text != wanted) text.text = wanted;
            var icon = speechButton.transform.Find("Icon");
            var image = icon != null ? icon.GetComponent<Image>() : null;
            var sprite = theme != null ? theme.FindIcon(speaking ? QAAnswerSpeech.StopIcon : QAAnswerSpeech.SpeakIcon) : null;
            if (image != null && sprite != null && image.sprite != sprite) image.sprite = sprite;
        }

        void ShowFailed()
        {
            Mode = ModeFailed;
            string title, message, reason;
            FailureCopy(controller.LastFailureKind, controller.LastHttpCode, out title, out message, out reason);
            string detail = FailureDetail(HideTechnical, QAServerConfig.HostAndPort(controller.qaApiUrl), reason, Mathf.Max(1, controller.Attempt));
            Stack("error_outline", theme != null ? theme.errorColor : Color.red, false, title, message, detail, true, false);
        }

        void ShowRejected(string reason)
        {
            Mode = ModeRejected;
            reason = reason ?? "";
            Color gold = theme != null ? theme.accentColor : Color.white;
            if (reason.StartsWith("请先识别"))
                Stack("place", gold, false, "请先选择一个地标", "问答会按当前地标查找资料，选择地标后再提问", "", false, false);
            else if (reason.StartsWith("还没有设置"))
            {
                string title, message, detail;
                UnsetCopy(reason, HideTechnical, out title, out message, out detail);
                Stack("settings", gold, false, title, message, detail, false, false); // RAGFlow 接入；上线前清理：原因只在普通导览里给出
            }
            else if (reason.StartsWith("请输入"))
                Stack("info", gold, false, "请先输入问题", InputHint(), "", false, false);
            else
                Stack("info", gold, false, "暂时无法提问", reason, "", false, false);
        }

        void ShowAnswer(string answer)
        {
            Mode = ModeAnswered;
            ShowParts(false, true, false);
            var font = answerBody != null ? answerBody.font : null;
            string text = Sanitize(answer, font);
            // A/C 实验：导览会话里来源接在正文后面一起分页（正文仍是分页文字的前缀，跟读翻页的下标不变）。
            // 叮东对话问答：来源不再接在正文后，改成气泡底部一行「资料：…」
            string full = text;
            string key = text;
            if (sourceLine != null)
            {
                string line = controller != null ? Sanitize(SourceLine(controller.LastSources), font) : "";
                if (line == "暂无回答") line = "";
                sourceLine.text = line;
                if (sourceLine.gameObject.activeSelf != (line.Length > 0)) sourceLine.gameObject.SetActive(line.Length > 0);
            }
            if (key != renderedKey)
            {
                renderedKey = key;
                renderedAnswer = text;
                pages.Clear();
                pages.AddRange(Paginate(full, Fits));
                pageStarts = PageStarts(full, pages);
                renderedFullLength = full.Length;
                PageIndex = 0;
            }
            SetPage(PageIndex);
            ReportRendered();
            ReportPresented(PageEnd(PageIndex), "page");
        }

        /// <summary>A/C 实验：面板开着、没在淡出时，第一次显示某次请求的回答就报告一次。</summary>
        void ReportRendered()
        {
            if (controller == null || controller.RequestSerial == renderedSerial || !isActiveAndEnabled) return;
            if (panelAnimator == null) panelAnimator = GetComponent<UIPanelAnimator>();
            if (panelAnimator != null && panelAnimator.IsHiding) return;
            renderedSerial = controller.RequestSerial;
            var handler = AnswerRendered;
            if (handler == null) return;
            try { handler(this, renderedSerial); }
            catch (Exception e) { Debug.LogException(e); }
        }

        void SetPage(int index)
        {
            if (pages.Count == 0 || Mode != ModeAnswered) return;
            PageIndex = Mathf.Clamp(index, 0, pages.Count - 1);
            if (answerBody != null) answerBody.text = pages[PageIndex];
            if (pageText != null) pageText.text = (PageIndex + 1) + " / " + pages.Count;
            if (prevButton != null) prevButton.interactable = PageIndex > 0;
            if (nextButton != null) nextButton.interactable = PageIndex < pages.Count - 1;
            SetPager(pages.Count > 1);
            if (controller != null && renderedSerial == controller.RequestSerial) ReportPresented(PageEnd(PageIndex), "page");
        }

        void SetPager(bool visible)
        {
            if (prevButton != null) prevButton.gameObject.SetActive(visible);
            if (nextButton != null) nextButton.gameObject.SetActive(visible);
            if (pageText != null) pageText.gameObject.SetActive(visible);
        }

        void ShowParts(bool state, bool answer, bool server)
        {
            if (!answer && sourceLine != null && sourceLine.gameObject.activeSelf) sourceLine.gameObject.SetActive(false);
            if (stateGroup != null) stateGroup.SetActive(state);
            if (answerBody != null) answerBody.gameObject.SetActive(answer);
            if (serverInfo != null) serverInfo.SetActive(server);
        }

        void SetServerButton(bool open)
        {
            if (serverButtonLabel != null) serverButtonLabel.text = open ? "返回" : "服务器";
            if (serverButtonIcon != null && theme != null)
            {
                var sprite = theme.FindIcon(open ? "arrow_back" : "settings");
                if (sprite != null) serverButtonIcon.sprite = sprite;
            }
        }

        /// <summary>
        /// 把图标（或思考中的圆点）、标题、说明、补充说明、「重试」从上到下排好，整体在内容区里垂直居中。
        /// 说明和补充说明可能折行：按排版后的实际高度排。
        /// </summary>
        void Stack(string icon, Color iconColor, bool thinking, string title, string message, string detail, bool retry, bool detailIsAccent)
        {
            ShowParts(true, false, false);
            SetPager(false);
            if (stateIcon != null)
            {
                stateIcon.gameObject.SetActive(!thinking && icon != null);
                if (icon != null && theme != null) stateIcon.sprite = theme.FindIcon(icon);
                stateIcon.color = iconColor;
            }
            if (thinkingDots != null) thinkingDots.gameObject.SetActive(thinking);
            SetText(stateTitle, title);
            SetText(stateMessage, message);
            SetText(stateDetail, detail);
            if (stateDetail != null && theme != null) stateDetail.color = detailIsAccent ? theme.accentColor : theme.secondaryTextColor;
            if (retryButton != null) retryButton.gameObject.SetActive(retry);

            var items = new List<KeyValuePair<RectTransform, float>>();
            if (thinking && thinkingDots != null) items.Add(Item(thinkingDots, dotsHeight));
            else if (icon != null && stateIcon != null) items.Add(Item(stateIcon.rectTransform, iconSize));
            AddText(items, stateTitle);
            AddText(items, stateMessage);
            AddText(items, stateDetail);
            if (retry && retryButton != null) items.Add(Item((RectTransform)retryButton.transform, ((RectTransform)retryButton.transform).rect.height));

            float total = 0f;
            foreach (var item in items) total += item.Value;
            total += stackGap * Mathf.Max(0, items.Count - 1);
            // 叮东对话问答：气泡内容区矮（236），带补充说明时放不下就不要图标（标题本身已说明是出错）
            if (content != null && total > content.rect.height && stateIcon != null && items.Count > 1 && items[0].Key == stateIcon.rectTransform)
            {
                total -= items[0].Value + stackGap;
                items.RemoveAt(0);
                stateIcon.gameObject.SetActive(false);
            }
            float y = total / 2f;
            foreach (var item in items)
            {
                var rect = item.Key;
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = new Vector2(0f, y - item.Value / 2f);
                y -= item.Value + stackGap;
            }
        }

        static KeyValuePair<RectTransform, float> Item(RectTransform rect, float height)
        {
            return new KeyValuePair<RectTransform, float>(rect, height);
        }

        void AddText(List<KeyValuePair<RectTransform, float>> items, TMP_Text text)
        {
            if (text == null || string.IsNullOrEmpty(text.text)) return;
            float width = content != null ? content.rect.width : text.rectTransform.rect.width;
            float height = Mathf.Ceil(text.GetPreferredValues(text.text, width, 0f).y);
            text.rectTransform.sizeDelta = new Vector2(width, height);
            items.Add(Item(text.rectTransform, height));
        }

        static void SetText(TMP_Text text, string value)
        {
            if (text == null) return;
            text.text = value ?? "";
            text.gameObject.SetActive(!string.IsNullOrEmpty(value));
        }

        /// <summary>RAGFlow 接入：键盘开着时隐藏提问输入行（输入框、「开始录音」「发送」），底部一行给「测试」「保存」。</summary>
        void SetInputRow(bool visible)
        {
            // 叮东对话问答：输入框只在「打字提问」时出现，「发送」不再出现（说完、输完都自动发送）
            bool typing = visible && ChatModeView.Instance != null && ChatModeView.Instance.Typing;
            if (questionInput != null && questionInput.gameObject.activeSelf != typing) questionInput.gameObject.SetActive(typing);
            if (sendButton != null && sendButton.gameObject.activeSelf) sendButton.gameObject.SetActive(false);
            bool voice = visible && QAVoiceAvailability.IsAvailable;
            if (voiceButton != null && voiceButton.gameObject.activeSelf != voice) voiceButton.gameObject.SetActive(voice);
        }

        /// <summary>语音可用时显示「语音输入」；不可用时隐藏它并把输入框加宽到按钮原来的位置。</summary>
        public void ApplyVoiceLayout()
        {
            bool voice = QAVoiceAvailability.IsAvailable;
            if (voiceButton != null) voiceButton.gameObject.SetActive(voice && !EditorOpen);
            if (!voice && voiceInput != null && voiceInput.State != QALocalVoiceInput.VoiceState.Idle) voiceInput.Cancel();
            if (questionInput != null && questionInput.gameObject.activeSelf && (ChatModeView.Instance == null || !ChatModeView.Instance.Typing)) questionInput.gameObject.SetActive(false);
            if (questionInput != null)
            {
                var rect = (RectTransform)questionInput.transform;
                rect.anchoredPosition = voice ? inputPositionWithVoice : inputPositionTextOnly;
                rect.sizeDelta = voice ? inputSizeWithVoice : inputSizeTextOnly;
                // D2 追加：占位文字说明点输入框是手动输入（弹 PICO 键盘）
                var placeholder = questionInput.placeholder as TMP_Text;
                if (placeholder != null) placeholder.text = voice ? PlaceholderWithVoice : PlaceholderTextOnly;
            }
            if (Mode == ModeIdle || Mode == ModeRejected) dirty = true;
        }

        public const string PlaceholderWithVoice = "点这里手动输入", PlaceholderTextOnly = "点这里输入问题";

        string InputHint()
        {
            return QAVoiceAvailability.IsAvailable ? "点「" + VoiceLabel + "」说出问题，或点输入框手动输入" : "点输入框输入问题，再点「发送」";
        }

        static string LandmarkName()
        {
            var context = AppContext.I;
            return context != null && !string.IsNullOrEmpty(context.CurrentLandmarkName) ? context.CurrentLandmarkName : "";
        }

        string ServerInfo()
        {
            var config = QAServerConfig.Current;
            string url = controller != null ? controller.qaApiUrl : config != null ? config.url : "";
            int timeout = controller != null ? controller.timeoutSeconds : config != null ? config.timeoutSeconds : 0;
            int retry = controller != null ? controller.retryCount : config != null ? config.retryCount : 0;
            string gold = theme != null ? "#" + ColorUtility.ToHtmlStringRGB(theme.accentColor) : "#D9A441";
            string grey = theme != null ? "#" + ColorUtility.ToHtmlStringRGB(theme.secondaryTextColor) : "#A9B8C9";
            var sb = new StringBuilder();
            sb.Append("<size=40><color=").Append(gold).Append(">问答服务器</color></size>\n");
            Row(sb, gold, "地址", "<noparse>" + url + "</noparse>");
            // RAGFlow 接入：接口一行；Key 只说是否已设置
            Row(sb, gold, "接口", controller != null ? QAServerConfig.DescribeProtocol(controller.protocol, controller.ragflowChatId, controller.ApiKey) : QAServerConfig.DescribeProtocol(config));
            Row(sb, gold, "来源", QAServerConfig.Describe(config));
            Row(sb, gold, "超时", timeout + " 秒，" + (retry > 0 ? "失败后自动重试 " + retry + " 次" : "失败后不自动重试"));
            Row(sb, gold, "语音", QAVoiceAvailability.Description);
            Row(sb, gold, "朗读", QAAnswerSpeech.Description); // 回答朗读
            sb.Append("<color=").Append(grey).Append(">").Append(editor != null ? EditHint : "换地址：改应用数据目录里的 qa_config.json，重新打开问答面板即可生效").Append("</color>");
            return sb.ToString();
        }

        static void Row(StringBuilder sb, string gold, string label, string value)
        {
            sb.Append("<color=").Append(gold).Append("><b>").Append(label).Append("</b></color>　").Append(value).Append('\n');
        }

        /// <summary>这段文字按回答区的宽度排版后，高度放得进回答区。</summary>
        public bool Fits(string text)
        {
            if (answerBody == null) return true;
            var rect = answerBody.rectTransform.rect;
            var margin = answerBody.margin;
            float width = rect.width - margin.x - margin.z;
            float height = rect.height - margin.y - margin.w;
            return answerBody.GetPreferredValues(text, width, 0f).y <= height + 0.5f;
        }

        // ------------------------------------------------------------ 文字处理（纯函数，回归检查直接调用）

        public static void FailureCopy(QAPanelController.QaFailureKind kind, long httpCode, out string title, out string message, out string reason)
        {
            switch (kind)
            {
                // 上线前清理（2026-10-19）：标题和说明是游客能懂的话；reason 只用在普通导览的补充说明里
                // 叮东对话问答（2026-10-25）：叮东的口吻；reason 只用在普通导览的补充说明里
                case QAPanelController.QaFailureKind.Timeout:
                    title = "哎呀，我想得太久了"; message = "等一下再问我一次吧"; reason = "等待超时"; break;
                case QAPanelController.QaFailureKind.Network:
                    title = "哎呀，我暂时连不上网络"; message = "等一下再问我吧"; reason = "无法连接"; break;
                case QAPanelController.QaFailureKind.Auth:
                    title = "我的钥匙好像不对"; message = "请告诉工作人员检查设置"; reason = "Key 无效"; break;
                case QAPanelController.QaFailureKind.Balance:
                    title = "我今天说得太多啦"; message = "请告诉工作人员检查账户余额"; reason = "余额不足"; break;
                case QAPanelController.QaFailureKind.RateLimit:
                    title = "问的人太多啦"; message = "稍等几秒再问我吧"; reason = "请求太频繁"; break;
                case QAPanelController.QaFailureKind.Http:
                    title = "哎呀，我刚才走神了"; message = "再问我一次吧"; reason = "HTTP " + httpCode; break;
                case QAPanelController.QaFailureKind.EmptyResponse:
                case QAPanelController.QaFailureKind.ParseError:
                    title = "哎呀，我刚才走神了"; message = "再问我一次吧"; reason = "返回内容无法识别"; break;
                case QAPanelController.QaFailureKind.ServerError:
                    title = "哎呀，我刚才走神了"; message = "再问我一次吧"; reason = "服务器返回错误"; break;
                default:
                    title = "哎呀，我刚才走神了"; message = "再问我一次吧"; reason = "请求失败"; break;
            }
        }

        /// <summary>失败卡片的补充说明：实验会话里为空；普通导览里给出地址、原因和尝试次数（现场排查用）。</summary>
        public static string FailureDetail(bool hideTechnical, string hostPort, string reason, int attempts)
        {
            return hideTechnical ? "" : "地址 " + hostPort + "，" + reason + "，已尝试 " + attempts + " 次";
        }

        /// <summary>问答服务器没设置好（缺地址、助手 ID 或 Key）时的提示：游客只看到「暂时不可用」；普通导览里补充说明给出原因和「服务器」。</summary>
        public static void UnsetCopy(string reason, bool hideTechnical, out string title, out string message, out string detail)
        {
            title = "我现在还不能回答问题";
            message = "请告诉工作人员检查设置";
            detail = hideTechnical ? "" : reason ?? "";
        }

        /// <summary>自动重试时「思考中」下面的说明：实验会话里为空（只显示已等待的秒数）。</summary>
        public static string RetryNote(bool hideTechnical, int lastFailedAttempt, int attempt, string reason)
        {
            if (hideTechnical || lastFailedAttempt <= 0) return "";
            return lastFailedAttempt == attempt
                ? "第 " + attempt + " 次" + reason + "，马上自动重试"
                : "第 " + lastFailedAttempt + " 次" + reason + "，正在自动重试（第 " + attempt + " 次）";
        }

        public static string ShortReason(QAPanelController.QaFailureKind kind, long httpCode)
        {
            switch (kind)
            {
                case QAPanelController.QaFailureKind.Timeout: return "请求超时";
                case QAPanelController.QaFailureKind.Network: return "连接失败";
                case QAPanelController.QaFailureKind.Http: return "服务器出错（HTTP " + httpCode + "）";
                case QAPanelController.QaFailureKind.EmptyResponse:
                case QAPanelController.QaFailureKind.ParseError: return "回答无法识别";
                case QAPanelController.QaFailureKind.Auth: return "Key 无效";
                case QAPanelController.QaFailureKind.Balance: return "余额不足";
                case QAPanelController.QaFailureKind.RateLimit: return "请求太频繁";
                case QAPanelController.QaFailureKind.ServerError: return "服务器返回错误";
                default: return "请求失败";
            }
        }

        /// <summary>界面上会出现的全部固定文字和拼接模板（回归检查缺字用）。</summary>
        public static IEnumerable<string> FixedTexts()
        {
            yield return "有什么想了解的？可以问我关于「四牌楼大门」「大礼堂」「梅庵」「前工院」的历史、建筑和故事";
            yield return "先选择一个地标，再问我关于它的问题";
            yield return "没有选择地标时，可以问关于四牌楼校区的问题；选择地标后问得更准";
            yield return "点「语音输入」说出问题，或点输入框手动输入点输入框输入问题，再点「发送」";
            // D2 追加：语音输入
            yield return VoiceLabel + VoiceStopLabel + VoiceWaitLabel + VoiceRecognizingLabel + PlaceholderWithVoice + PlaceholderTextOnly;
            yield return "正在打开麦克风...第一次使用时，请在弹出的窗口里允许使用麦克风正在听...请说出你的问题，说完点「结束说话」已录 0123456789 秒（最长 20 秒）";
            yield return "识别中...正在把语音转成文字已识别「」已填进下方输入框，确认无误点「发送」；不对可以再点「语音输入」重说，或点输入框手动修改";
            yield return "没听清请靠近一点、大声一点再说一次点「语音输入」重新开始，也可以点输入框手动输入";
            yield return "需要麦克风权限请在头显的系统设置里允许本应用使用麦克风也可以点输入框手动输入";
            yield return "语音输入出错了麦克风没有启动识别没有成功（）请再点一次「语音输入」，或点输入框手动输入";
            yield return "思考中...正在请求问答服务器，已等待 0123456789 秒";
            yield return "第 次，马上自动重试正在自动重试（第 次）";
            yield return "请先选择一个地标问答会按当前地标查找资料，选择地标后再提问请先输入问题暂时无法提问";
            yield return "地址 ，已尝试 次";
            yield return "问答服务器地址来源超时语音　秒，失败后自动重试 次失败后不自动重试换地址：改应用数据目录里的 qa_config.json，重新打开问答面板即可生效";
            yield return "场景默认值（没有找到 qa_config.json）（写法不对，已忽略）（部分项不合法，已忽略）";
            yield return "可用（编辑器模拟）不可用（编辑器模拟）不可用：安装包没有麦克风权限不可用：识别模型加载失败（）不可用：检测出错（）不可用：当前平台没有语音识别";
            yield return QAVoiceAvailability.Describe(false) + "可用（头显本地识别，模型已加载模型加载中）";
            yield return "服务器返回上一页下一页重试1 / 2";
            foreach (QAPanelController.QaFailureKind kind in Enum.GetValues(typeof(QAPanelController.QaFailureKind)))
            {
                string title, message, reason;
                FailureCopy(kind, 502, out title, out message, out reason);
                yield return title + message + reason + ShortReason(kind, 502);
            }
            // RAGFlow 接入
            yield return "接口" + QAServerConfig.DescribeProtocol(QAPanelController.QaProtocol.Ragflow, "example-assistant", "")
                + QAServerConfig.DescribeProtocol(QAPanelController.QaProtocol.Ragflow, "", "key") + QAServerConfig.DescribeProtocol(QAPanelController.QaProtocol.Legacy, "", "");
            yield return EditHint;
            yield return "问答暂时不可用请告诉工作人员；点右侧「服务器」查看当前设置";
            yield return "还没有设置问答服务器地址还没有设置 RAGFlow 助手 ID（chatId）还没有设置 RAGFlow API Key";
            foreach (string text in QAServerEditor.FixedTexts()) yield return text;
            // 回答朗读：按钮和「服务器」信息里的「朗读」一行
            yield return QAAnswerSpeech.SpeakLabel + QAAnswerSpeech.StopLabel + "朗读";
            yield return "可用（编辑器模拟）加载中（编辑器模拟）不可用（编辑器模拟）可用（模型已加载）加载中未加载不可用（当前平台没有语音合成库）";
            // 叮东对话问答（2026-10-25）
            yield return ChatModeView.GreetLine + IdleMessage(true) + IdleMessage(false) + ThinkingMessage + RetryLabel + WaitDetail(0123456789);
            yield return "说完点下面的「" + VoiceStopLabel + "」没听清再说一次吧请再点一次「" + VoiceLabel + "」资料：、";
            yield return "我现在还不能回答问题请告诉工作人员检查设置还没有设置 DeepSeek 地址还没有设置 DeepSeek API Key";
        }

        /// <summary>叮东对话问答：气泡底部的来源行「资料：A、B」（最多 maxDocs 个文档，同名只写一次）；没有来源时为空串。</summary>
        public static string SourceLine(RagflowProtocol.Source[] sources, int maxDocs = 2)
        {
            if (sources == null) return "";
            var titles = new List<string>();
            foreach (var s in sources)
            {
                string title = DocTitle(s != null ? s.document_name : "");
                if (title.Length == 0 || titles.Contains(title)) continue;
                titles.Add(title);
                if (titles.Count >= maxDocs) break;
            }
            return titles.Count == 0 ? "" : "资料：" + string.Join("、", titles.ToArray());
        }

        static readonly System.Text.RegularExpressions.Regex DocPrefix = new System.Text.RegularExpressions.Regex(@"^[A-Za-z]+_\d+_");

        /// <summary>文档名 → 给游客看的标题：去掉扩展名和开头的「字母_数字_」，例如 gate_04_特别之处.md → 特别之处。</summary>
        public static string DocTitle(string documentName)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension((documentName ?? "").Trim());
            return DocPrefix.Replace(name, "").Trim();
        }

        /// <summary>
        /// 把回答整理成 Full 字体能显示的样子：统一换行；去掉 Markdown 的 **、__、`、行首的 #；
        /// 中文弯引号换成「」『』，省略号换成 ...；字体（含后备字体）里没有的字（例如 emoji）去掉，免得显示成 □。
        /// 回答区关掉了富文本，回答里的 &lt;…&gt; 原样显示。
        /// </summary>
        public static string Sanitize(string text, TMP_FontAsset font)
        {
            if (string.IsNullOrEmpty(text)) return "暂无回答";
            text = text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("**", "").Replace("__", "").Replace("`", "");
            var lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd();
                string trimmed = line.TrimStart();
                if (trimmed.StartsWith("#")) line = trimmed.TrimStart('#').TrimStart();
                lines[i] = line;
            }
            text = string.Join("\n", lines).Trim('\n', ' ');

            var sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                switch (c)
                {
                    case '“': sb.Append('「'); continue;
                    case '”': sb.Append('」'); continue;
                    case '‘': sb.Append('『'); continue;
                    case '’':
                        // 夹在两个字母之间的是英文撇号（don't），其余按中文单引号处理。
                        bool apostrophe = i > 0 && i + 1 < text.Length && char.IsLetter(text[i - 1]) && text[i - 1] < 128 && char.IsLetter(text[i + 1]) && text[i + 1] < 128;
                        sb.Append(apostrophe ? '\'' : '』');
                        continue;
                    case '…': sb.Append("..."); continue;
                }
                if (char.IsHighSurrogate(c))
                {
                    i++; // emoji 等增补平面字符：Full 没有，跳过这一对
                    continue;
                }
                if (c == '\n' || c == ' ' || font == null || font.HasCharacter(c, true)) sb.Append(c);
            }
            string result = sb.ToString().Trim();
            return result.Length > 0 ? result : "暂无回答";
        }

        /// <summary>
        /// 分页：段落之间换行；段落里按句子（。！？；!?; 以及后面跟空白的 .）往当前页里放，放不下另起一页；
        /// 单独一句也放不下时按字切开（每页至少 1 个字，不会死循环）。各页依次拼起来就是原文（只去掉页首页尾的空白）。
        /// </summary>
        public static List<string> Paginate(string text, Func<string, bool> fits)
        {
            var paginator = new Paginator(fits);
            foreach (string rawParagraph in (text ?? "").Replace("\r", "").Split('\n'))
            {
                string paragraph = rawParagraph.Trim();
                if (paragraph.Length == 0) continue;
                bool first = true;
                foreach (string chunk in SplitChunks(paragraph))
                {
                    paginator.Add(chunk, first ? "\n" : "");
                    first = false;
                }
            }
            return paginator.Finish();
        }

        sealed class Paginator
        {
            readonly Func<string, bool> fits;
            readonly List<string> pages = new List<string>();
            string page = "";

            public Paginator(Func<string, bool> fits) { this.fits = fits; }

            public void Add(string chunk, string joiner)
            {
                string candidate = page.Length == 0 ? chunk.TrimStart() : page + joiner + chunk;
                if (fits(candidate))
                {
                    page = candidate;
                    return;
                }
                if (page.Length > 0) pages.Add(page.TrimEnd());
                string rest = chunk.Trim();
                while (rest.Length > 0 && !fits(rest))
                {
                    int n = LongestFittingPrefix(rest);
                    pages.Add(rest.Substring(0, n).TrimEnd());
                    rest = rest.Substring(n).TrimStart();
                }
                page = rest;
            }

            int LongestFittingPrefix(string text)
            {
                int lo = 1, hi = text.Length;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    if (fits(text.Substring(0, mid))) lo = mid;
                    else hi = mid - 1;
                }
                if (lo > 1 && lo < text.Length && char.IsHighSurrogate(text[lo - 1])) lo--; // 不切开代理对
                return lo;
            }

            public List<string> Finish()
            {
                if (page.Length > 0) pages.Add(page.TrimEnd());
                if (pages.Count == 0) pages.Add("");
                return pages;
            }
        }

        /// <summary>
        /// 回答朗读：每页第一个非空白字符在原文里的下标。分页只去掉空白、合并空行，非空白字符的顺序不变，
        /// 所以按页里的非空白字符依次在原文里往后找。
        /// </summary>
        public static int[] PageStarts(string text, IList<string> pages)
        {
            text = text ?? "";
            var starts = new int[pages != null ? pages.Count : 0];
            int pos = 0;
            for (int p = 0; p < starts.Length; p++)
            {
                while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++;
                starts[p] = pos;
                string page = pages[p] ?? "";
                foreach (char c in page)
                {
                    if (char.IsWhiteSpace(c)) continue;
                    int found = text.IndexOf(c, pos);
                    if (found < 0) break;
                    pos = found + 1;
                }
            }
            return starts;
        }

        /// <summary>回答朗读：原文下标 offset 所在的页（起点不大于它的最后一页），没有时为 0。</summary>
        public static int PageOf(int[] starts, int offset)
        {
            int page = 0;
            if (starts == null) return page;
            for (int i = 1; i < starts.Length && starts[i] <= offset; i++) page = i;
            return page;
        }

        const string SentenceEnds = "。！？；!?;";
        const string Closers = "」』）)\"'”’》】";

        /// <summary>把一段文字切成句子，保留原有的字符（含句间空白），拼起来就是原文。</summary>
        public static List<string> SplitChunks(string paragraph)
        {
            var chunks = new List<string>();
            int start = 0;
            for (int i = 0; i < paragraph.Length; i++)
            {
                char c = paragraph[i];
                bool end = SentenceEnds.IndexOf(c) >= 0 || (c == '.' && (i + 1 == paragraph.Length || char.IsWhiteSpace(paragraph[i + 1])));
                if (!end) continue;
                int j = i + 1;
                while (j < paragraph.Length && (SentenceEnds.IndexOf(paragraph[j]) >= 0 || Closers.IndexOf(paragraph[j]) >= 0)) j++;
                while (j < paragraph.Length && paragraph[j] == ' ') j++;
                chunks.Add(paragraph.Substring(start, j - start));
                start = j;
                i = j - 1;
            }
            if (start < paragraph.Length) chunks.Add(paragraph.Substring(start));
            return chunks;
        }
    }
}
