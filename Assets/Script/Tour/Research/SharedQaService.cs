using System;
using System.Collections.Generic;
using SRTP.Tour.UI;
using UnityEngine;

namespace SRTP.Tour.Research
{
    /// <summary>问答请求从哪条路径来（只记日志，不改变服务、提示或预算）：自由提问、C 组起始问题、C 组 AI 追问。</summary>
    public enum QaOrigin { FreeQuestion, Starter, Followup }

    /// <summary>一次问答请求的记录：编号、来源、入口 / 追问准备、本站轮次、绑定的上下文，以及回答、呈现、朗读、本轮结束的进度。</summary>
    public sealed class RequestRecord
    {
        public int RequestId;
        public QaOrigin Origin;
        public string EntryId = "";
        public string PrepId = "";
        /// <summary>本站对话里的轮次（T1、T2……）；没有地点时为空串。</summary>
        public string TurnId = "";
        public OperationContext Context;
        /// <summary>pending / answered / failed / rejected / cancelled / dropped</summary>
        public string Outcome = "pending";
        public bool Rendered;
        /// <summary>回答第一次实际显示的时刻（ResearchClock）；还没显示时为 NaN。</summary>
        public double RenderedAt = double.NaN;
        /// <summary>已呈现字数（翻页看到的和朗读读到的较大者，只增不减）。</summary>
        public int PresentedChars;
        public bool TtsStarted;
        public bool TtsFinished;
        public string TtsStopReason = "";
        /// <summary>龙铃音色（2026-10-23）：朗读实际用的声音 longling / fallback / offline；没读过为空串。</summary>
        public string TtsEngine = "";
        /// <summary>中途退回离线的原因（Timeout / Connect / Unauthorized / TaskFailed / Closed / Empty）；没退回为空串。</summary>
        public string TtsFallbackReason = "";
        /// <summary>应用进过后台（D09）：这一轮不算结束。</summary>
        public bool Interrupted;
        /// <summary>停止、离开、结束会话作废了这一轮：不算结束。</summary>
        public bool Suppressed;
        public bool RoundEnded;
        public string RoundEndReason = "";
        public double SentAt;
    }

    /// <summary>
    /// 共享问答（A/C 实验 2026-10-16；A/B/C 2026-10-17 方案 §4、§6.3.1）：自由提问、起始问题、AI 追问都走同一个 QAPanelController
    /// （同一服务、同一「当前地标：X。用户问题：Q」拼接、同一超时和重试、同一朗读和来源）。这里只负责：
    /// - 给每次请求编号并绑定当前上下文；在当前地点的 PlaceState 记一轮对话（已问：提交就算，失败、取消也保留）；
    /// - 已呈现字数（QAPanelView 报告翻页和朗读的进度）、回答第一次实际显示（已展开）；
    /// - 「本轮内容结束」（每个请求最多一次，round_end）：朗读读完、按停止、主动关面板、被别的面板挤掉、没有朗读时显示后 silentRoundSeconds；
    ///   新提问、离开、停止、结束会话、进后台都不算结束；
    /// - 离开地点、停止、结束参观时取消在途请求；回答回来时上下文已经变了就丢弃（qa_late_drop）。
    /// 没有会话时什么都不做（问答照旧）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SharedQaService : MonoBehaviour
    {
        public const string RoundTtsFinished = "tts_finished", RoundTtsStopped = "tts_stopped", RoundPanelClosed = "panel_closed",
            RoundPanelSwitched = "panel_switched", RoundSilent = "silent";

        public static SharedQaService Instance { get; private set; }

        public QAPanelController controller;
        public QAAnswerSpeech speech;

        readonly List<RequestRecord> records = new List<RequestRecord>();
        RequestRecord pendingAsk;

        /// <summary>最近一次请求；还没有请求时为 null。</summary>
        public RequestRecord Current { get; private set; }

        /// <summary>回答第一次实际呈现（已展开）时触发。</summary>
        public event Action<RequestRecord> Expanded;
        /// <summary>开始一次提问（自由提问、起始问题、追问都算）：C 组用它作废卡片和追问准备。</summary>
        public event Action<RequestRecord> RequestStarted;
        /// <summary>本轮内容结束（请求、原因）：C 组用它准备追问。</summary>
        public event Action<RequestRecord, string> RoundEnded;

        int seenStarts = -1, seenCompleted = -1;

        void Awake()
        {
            if (Instance != null && Instance != this) Debug.LogWarning("[Research] 场景里有多个 SharedQaService，使用最后一个。");
            Instance = this;
            if (controller == null) controller = FindObjectOfType<QAPanelController>(true);
            if (speech == null) speech = FindObjectOfType<QAAnswerSpeech>(true);
            // 叮东对话问答（终审）：和叮东对话时没有会话也只暂停讲解，结束对话后由「继续讲解」提示条询问
            QAPanelController.PauseNarrationInsteadOfStop = () => ResearchSession.TourRulesActive || (ChatModeView.Instance != null && ChatModeView.Instance.Active);
            QAPanelController.RagflowBodyOverride = BuildRagflowBody;
            QAPanelController.DeepseekRequestOverride = BuildDeepseekRequest; // 叮东对话问答（2026-10-25）
        }

        /// <summary>
        /// 叮东对话问答（2026-10-25）：DeepSeek 问答带上下文，规则与 BuildRagflowBody 相同（本站最近 historyTurns 轮、回答截到 historyAnswerChars 字），
        /// 再加本站资料片段（QaDeepseekProtocol.Build）。没有会话、没有问答或没有地点时返回 null，照旧单轮。
        /// </summary>
        QaDeepseekProtocol.Request BuildDeepseekRequest(string landmark, string question, string locationId)
        {
            var place = CurrentPlace();
            if (!ResearchSession.QaEnabled || place == null) return null;
            var config = QAServerConfig.Current;
            string model = config != null && !string.IsNullOrEmpty(config.deepseekModel) ? config.deepseekModel : QAServerConfig.DefaultDeepseekModel;
            return QaDeepseekProtocol.Build(model, locationId, landmark, question, HistoryOf(place, landmark));
        }

        /// <summary>
        /// 带上下文提问（方案 §4.3，B / C / 演示相同）：有会话、有问答、有地点时，带上本站最近 historyTurns 轮（成功且已呈现的，回答截到 historyAnswerChars 字）。
        /// 没有会话（旧行为）时返回 null，照旧单轮。
        /// </summary>
        string BuildRagflowBody(string landmark, string question)
        {
            var place = CurrentPlace();
            if (!ResearchSession.QaEnabled || place == null) return null;
            var messages = HistoryOf(place, landmark);
            messages.Add(new KeyValuePair<string, string>("user", RagflowProtocol.Question(landmark, question)));
            return RagflowProtocol.RequestJson(messages);
        }

        static List<KeyValuePair<string, string>> HistoryOf(PlaceState place, string landmark)
        {
            var config = ResearchConfig.Load();
            var p = config != null ? config.Data.parameters : new ResearchParameters();
            return DialogRules.History(place.Turns, landmark, p.historyTurns, p.historyAnswerChars);
        }

        static PlaceState CurrentPlace()
        {
            var session = ResearchSession.Current;
            var region = RegionController.Instance;
            return session != null && region != null && region.CurrentPlaceId.Length > 0 ? session.Places.Get(region.CurrentPlaceId) : null;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (QAPanelController.RagflowBodyOverride == (Func<string, string, string>)BuildRagflowBody) QAPanelController.RagflowBodyOverride = null;
            if (QAPanelController.DeepseekRequestOverride == (Func<string, string, string, QaDeepseekProtocol.Request>)BuildDeepseekRequest) QAPanelController.DeepseekRequestOverride = null;
        }

        void OnEnable()
        {
            QAPanelController.StateChanged += OnStateChanged;
            QAPanelView.AnswerRendered += OnAnswerRendered;
            QAPanelView.AnswerPresented += OnAnswerPresented;
            PanelManager.PanelClosed += OnPanelClosed;
            ResearchSession.Ending += OnSessionEnding;
            SubscribeLeaving();
            if (speech != null)
            {
                speech.Changed += OnSpeechChanged;
                // 基线在订阅时就对上：开机后第一次朗读的第一个事件里 StartCount 已经加过 1，不能拿它当基线（终审修复）
                seenStarts = speech.StartCount;
                seenCompleted = speech.CompletedCount;
            }
        }

        void OnDisable()
        {
            QAPanelController.StateChanged -= OnStateChanged;
            QAPanelView.AnswerRendered -= OnAnswerRendered;
            QAPanelView.AnswerPresented -= OnAnswerPresented;
            PanelManager.PanelClosed -= OnPanelClosed;
            ResearchSession.Ending -= OnSessionEnding;
            if (speech != null) speech.Changed -= OnSpeechChanged;
            if (RegionController.Instance != null) RegionController.Instance.Leaving -= OnLeaving;
        }

        void Start()
        {
            SubscribeLeaving(); // OnEnable 时 RegionController 可能还没有 Instance（Awake 顺序不定），这里再订一次
        }

        /// <summary>
        /// 订阅「离开地点」（先退订再订阅，重复调用只挂一次）。以前只在 Start() 里订阅、OnDisable() 退订，
        /// 组件关了再开之后离开就不再取消问答（2026-10-19 回归里「ABC 终审修复」关开组件后 A/C 检查暴露）。
        /// </summary>
        void SubscribeLeaving()
        {
            var region = RegionController.Instance;
            if (region == null) return;
            region.Leaving -= OnLeaving;
            region.Leaving += OnLeaving;
        }

        void Update()
        {
            // 没有朗读（朗读引擎不可用）：回答显示后 silentRoundSeconds 算本轮结束。
            var record = Current;
            if (record == null || !record.Rendered || record.RoundEnded || record.TtsStarted || double.IsNaN(record.RenderedAt)) return;
            var config = ResearchConfig.Load();
            double wait = config != null ? config.Data.parameters.silentRoundSeconds : 10.0;
            if (ResearchClock.Now - record.RenderedAt >= wait) EndRound(record, RoundSilent);
        }

        public RequestRecord Find(int requestId)
        {
            for (int i = records.Count - 1; i >= 0; i--)
                if (records[i].RequestId == requestId) return records[i];
            return null;
        }

        static PlaceState PlaceOf(RequestRecord record)
        {
            var session = ResearchSession.Current;
            return session != null && record != null && record.Context.PlaceId.Length > 0 ? session.Places.Get(record.Context.PlaceId) : null;
        }

        static DialogTurn TurnOf(RequestRecord record)
        {
            var place = PlaceOf(record);
            return place != null ? place.TurnOfRequest(record.RequestId) : null;
        }

        // ------------------------------------------------------------ 提问

        public int Ask(string question, QaOrigin origin, string entryId)
        {
            return Ask(question, origin, entryId, "");
        }

        /// <summary>
        /// 用共享问答问一个问题（起始问题、追问用；自由提问是用户自己点「发送」）。把问题写进输入框后调用 QAPanelController.SendQuestion。
        /// 没有会话、没有地点或正在发送时返回 0。
        /// </summary>
        public int Ask(string question, QaOrigin origin, string entryId, string prepId)
        {
            var region = RegionController.Instance;
            if (!ResearchSession.TourRulesActive || controller == null || region == null || region.CurrentPlaceId.Length == 0) return 0;
            if (controller.State == QAPanelController.QaState.Sending || string.IsNullOrWhiteSpace(question)) return 0;
            pendingAsk = new RequestRecord { Origin = origin, EntryId = entryId ?? "", PrepId = prepId ?? "" };
            if (controller.questionInput != null) controller.questionInput.text = question;
            int before = controller.RequestSerial;
            controller.SendQuestion();
            pendingAsk = null;
            return controller.RequestSerial != before ? controller.RequestSerial : 0;
        }

        /// <summary>D09：进后台时，当前请求（发送中或已回答、还没结束）这一轮以后不算结束。返回它的 requestId，没有时为空串。</summary>
        public string MarkInterrupted()
        {
            var record = Current;
            if (record == null || record.RoundEnded || (record.Outcome != "pending" && record.Outcome != "answered")) return "";
            record.Interrupted = true;
            return record.RequestId.ToString();
        }

        /// <summary>「停止」等操作作废当前这一轮：之后不会再记本轮结束。</summary>
        public void SuppressRound(string reason)
        {
            var record = Current;
            if (record == null || record.RoundEnded || record.Suppressed) return;
            record.Suppressed = true;
        }

        /// <summary>取消在途的请求（停止、离开、结束参观）。没有在途请求时什么都不做。</summary>
        public void CancelActive(string reason)
        {
            if (controller == null || controller.State != QAPanelController.QaState.Sending) return;
            var record = Find(controller.RequestSerial);
            if (record != null && record.Outcome == "pending")
            {
                record.Outcome = "cancelled";
                var turn = TurnOf(record);
                if (turn != null) turn.Outcome = "cancelled";
            }
            ResearchLog.Write("qa_cancelled", "requestId", controller.RequestSerial.ToString(), "reason", reason ?? "");
            controller.Cancel(reason);
        }

        void OnLeaving(string placeId, string reason)
        {
            SuppressRound(reason);
            ResetForLeave(reason);
        }

        void OnSessionEnding(ResearchSession session)
        {
            SuppressRound("end_session");
            ResetForLeave("end_session");
        }

        /// <summary>D04：离开时问答复位为空闲——取消在途请求、清输入框、停止朗读。</summary>
        void ResetForLeave(string reason)
        {
            if (controller == null) return;
            CancelActive(reason);
            if (controller.State != QAPanelController.QaState.Idle) controller.ResetToIdle();
            if (controller.questionInput != null) controller.questionInput.text = "";
            if (speech != null) speech.Stop("离开");
        }

        // ------------------------------------------------------------ 状态

        void OnStateChanged(QAPanelController source)
        {
            if (source != controller || !ResearchSession.TourRulesActive) return;
            switch (source.State)
            {
                case QAPanelController.QaState.Sending:
                    if (Find(source.RequestSerial) == null) Register(source);
                    break;
                case QAPanelController.QaState.Answered:
                case QAPanelController.QaState.Failed:
                    Complete(source);
                    break;
                case QAPanelController.QaState.Rejected:
                    var rejected = Find(source.RequestSerial);
                    if (rejected != null && rejected.Outcome == "pending")
                    {
                        rejected.Outcome = "rejected";
                        var turn = TurnOf(rejected);
                        if (turn != null) turn.Outcome = "rejected";
                    }
                    ResearchLog.Write("qa_rejected", "requestId", source.RequestSerial.ToString(), "reason", source.RejectReason ?? "");
                    break;
            }
        }

        void Register(QAPanelController source)
        {
            var region = RegionController.Instance;
            var record = pendingAsk ?? new RequestRecord { Origin = QaOrigin.FreeQuestion };
            record.RequestId = source.RequestSerial;
            record.Context = region != null ? region.Context : new OperationContext();
            record.SentAt = ResearchClock.Now;
            records.Add(record);
            if (records.Count > 200) records.RemoveAt(0);
            Current = record;
            string question = source.LastQuestion ?? "";
            var place = PlaceOf(record);
            int historyTurns = 0;
            string matched = "";
            var config = ResearchConfig.Load();
            if (place != null)
            {
                if (ResearchSession.QaEnabled) historyTurns = HistoryOf(place, AppContext.I != null ? AppContext.I.CurrentLandmarkName : "").Count / 2;
                if (record.Origin == QaOrigin.FreeQuestion && config != null)
                {
                    matched = SupportRules.MatchStarter(question, config.StartersOf(place.PlaceId), config.Data.parameters.duplicateThreshold);
                    if (matched.Length > 0) place.Add(place.StarterAsked, matched);
                }
                var turn = place.AddTurn(record.RequestId, OriginName(record.Origin), question, record.EntryId, record.PrepId);
                record.TurnId = turn.TurnId;
                if (record.Origin == QaOrigin.Starter) place.Add(place.StarterAsked, record.EntryId);
            }
            if (RequestStarted != null)
            {
                try { RequestStarted(record); }
                catch (Exception e) { Debug.LogException(e); }
            }

            var fields = new List<string>
            {
                "requestId", record.RequestId.ToString(), "turnId", record.TurnId, "origin", OriginName(record.Origin), "entryId", record.EntryId, "prepId", record.PrepId,
                "qLen", question.Length.ToString(), "historyTurns", historyTurns.ToString(), "matchedEntryId", matched,
            };
            // 方案 §9.4：问句原文（自由提问、接受的追问）只在「额外内容保存」同意时记；起始问题的问句在配置里，只记 entryId。
            var session = ResearchSession.Current;
            if (record.Origin != QaOrigin.Starter && session != null && session.ExtraConsent) { fields.Add("text"); fields.Add(question); }
            ResearchLog.Write("qa_request", fields.ToArray());
        }

        void Complete(QAPanelController source)
        {
            var record = Find(source.RequestSerial);
            if (record == null || record.Outcome != "pending") return;
            var region = RegionController.Instance;
            var turn = TurnOf(record);
            if (region == null || !region.IsCurrent(record.Context))
            {
                record.Outcome = "dropped";
                if (turn != null) turn.Outcome = "dropped";
                ResearchLog.Write("qa_late_drop", "requestId", record.RequestId.ToString(), "boundTo", record.Context.ToString());
                Debug.Log("[Research] 丢弃过期的问答结果 " + record.RequestId + "（" + record.Context + "）");
                source.ResetToIdle();
                return;
            }
            long ms = (long)Math.Round((ResearchClock.Now - record.SentAt) * 1000.0);
            if (source.State == QAPanelController.QaState.Answered)
            {
                record.Outcome = "answered";
                var sources = RagflowProtocol.Distinct(source.LastSources ?? new RagflowProtocol.Source[0]);
                if (turn != null)
                {
                    turn.Outcome = "answered";
                    turn.Answer = source.LastAnswer ?? "";
                    var docs = new List<string>();
                    var chunks = new List<string>();
                    foreach (var s in sources)
                    {
                        if (!string.IsNullOrEmpty(s.document_name) && !docs.Contains(s.document_name)) docs.Add(s.document_name);
                        if (!string.IsNullOrEmpty(s.id)) chunks.Add(s.id);
                    }
                    turn.SourceDocs = docs.ToArray();
                    turn.SourceChunks = chunks.ToArray();
                }
                var fields = new List<string> { "requestId", record.RequestId.ToString(), "turnId", record.TurnId, "ms", ms.ToString(),
                    "answerLen", (source.LastAnswer ?? "").Length.ToString(), "sources", (source.LastSources ?? new RagflowProtocol.Source[0]).Length.ToString(),
                    "docs", RagflowProtocol.SourceNames(sources) };
                var ds = source.protocol == QAPanelController.QaProtocol.Deepseek ? source.LastDeepseek : null;
                if (ds != null) // 叮东对话问答：DeepSeek 后端多记提示词版本、依据、是否截断和用量；「没找到」= 回答里说了不太清楚
                {
                    fields.AddRange(new[] { "notFound", (source.LastAnswer ?? "").Contains("不太清楚") ? "1" : "0", "backend", "deepseek", "promptVersion", QaDeepseekProtocol.PromptVersion,
                        "basis", ds.basis, "trimmed", ds.trimmed ? "1" : "0", "promptTokens", ds.promptTokens.ToString(), "completionTokens", ds.completionTokens.ToString(),
                        "cacheHitTokens", ds.cacheHitTokens.ToString() });
                }
                else fields.AddRange(new[] { "notFound", RagflowProtocol.IsNotFound(source.LastAnswer) ? "1" : "0", "backend", "ragflow" });
                ResearchLog.Write("qa_answer_returned", fields.ToArray());
            }
            else
            {
                record.Outcome = "failed";
                if (turn != null) turn.Outcome = "failed";
                ResearchLog.Write("qa_failed", "requestId", record.RequestId.ToString(), "turnId", record.TurnId, "ms", ms.ToString(), "kind", source.LastFailureKind.ToString(),
                    "http", source.LastHttpCode.ToString());
            }
        }

        /// <summary>回答第一次在打开着的面板里显示：记实际呈现（已展开）；本站对话的回答换成面板上显示的正文。</summary>
        void OnAnswerRendered(QAPanelView view, int requestId)
        {
            if (!ResearchSession.TourRulesActive) return;
            var record = Find(requestId);
            var region = RegionController.Instance;
            if (record == null || record.Outcome != "answered" || record.Rendered || region == null || !region.IsCurrent(record.Context)) return;
            record.Rendered = true;
            record.RenderedAt = ResearchClock.Now;
            var turn = TurnOf(record);
            if (turn != null)
            {
                turn.Answer = view != null ? view.RenderedAnswer : turn.Answer;
                turn.Expanded = true;
            }
            ResearchLog.Write("qa_answer_rendered", "requestId", record.RequestId.ToString(), "turnId", record.TurnId, "origin", OriginName(record.Origin), "entryId", record.EntryId);
            var place = PlaceOf(record);
            if (record.Origin == QaOrigin.Starter && place != null) place.Add(place.StarterExpanded, record.EntryId);
            if (record.Origin != QaOrigin.FreeQuestion)
                ResearchLog.Write("qa_expanded", "requestId", record.RequestId.ToString(), "turnId", record.TurnId, "origin", OriginName(record.Origin), "entryId", record.EntryId, "prepId", record.PrepId);
            if (Expanded != null)
            {
                try { Expanded(record); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        /// <summary>已呈现字数变大（翻页或朗读）：更新请求记录和本站对话，记 qa_presented。</summary>
        void OnAnswerPresented(QAPanelView view, int requestId, int chars, string by)
        {
            if (!ResearchSession.TourRulesActive) return;
            var record = Find(requestId);
            var region = RegionController.Instance;
            if (record == null || record.Outcome != "answered" || region == null || !region.IsCurrent(record.Context) || chars <= record.PresentedChars) return;
            record.PresentedChars = chars;
            var turn = TurnOf(record);
            if (turn != null && chars > turn.PresentedChars) turn.PresentedChars = chars;
            ResearchLog.Write("qa_presented", "requestId", record.RequestId.ToString(), "turnId", record.TurnId, "chars", chars.ToString(), "by", by ?? "");
        }

        /// <summary>问答面板关闭：主动关闭（「关闭」或导航栏「问答」）= panel_closed，被别的面板挤掉 = panel_switched；离开、结束等不算。</summary>
        void OnPanelClosed(string id, string reason)
        {
            if (id != PanelManager.QaId || !ResearchSession.TourRulesActive) return;
            if (reason == PanelManager.CloseUser || reason == PanelManager.CloseNav) EndRound(Current, RoundPanelClosed);
            else if (reason == PanelManager.CloseExclusive) EndRound(Current, RoundPanelSwitched);
        }

        /// <summary>朗读的开始、读完、停止；读完 = tts_finished，按朗读按钮停止 = tts_stopped。</summary>
        void OnSpeechChanged(QAAnswerSpeech source)
        {
            if (source == null) return;
            if (!ResearchSession.TourRulesActive)
            {
                // 会话外的朗读也跟着更新基线，免得进会话后把它们算成本轮的开始 / 读完
                seenStarts = source.StartCount;
                seenCompleted = source.CompletedCount;
                return;
            }
            var record = Current;
            string id = record != null ? record.RequestId.ToString() : "0";
            if (seenStarts < 0) { seenStarts = source.StartCount; seenCompleted = source.CompletedCount; }
            if (source.StartCount != seenStarts)
            {
                seenStarts = source.StartCount;
                if (record != null) record.TtsStarted = true;
                ResearchLog.Write("qa_tts_start", "requestId", id, "engine", source.PlannedLabel); // 开始时只知道打算用的声音
            }
            if (!source.Speaking && source.CompletedCount != seenCompleted)
            {
                seenCompleted = source.CompletedCount;
                if (record != null) { record.TtsFinished = true; record.TtsEngine = source.EngineLabel; record.TtsFallbackReason = source.FallbackReason ?? ""; }
                ResearchLog.Write("qa_tts_finished", "requestId", id, "engine", source.EngineLabel, "fallbackReason", source.FallbackReason ?? "");
                EndRound(record, RoundTtsFinished);
            }
            else if (!source.Speaking && record != null && record.TtsStarted && !record.TtsFinished && record.TtsStopReason.Length == 0)
            {
                record.TtsStopReason = source.LastStopReason ?? "";
                record.TtsEngine = source.EngineLabel;
                record.TtsFallbackReason = source.FallbackReason ?? "";
                ResearchLog.Write("qa_tts_stopped", "requestId", id, "reason", record.TtsStopReason, "engine", source.EngineLabel, "fallbackReason", record.TtsFallbackReason);
                if (record.TtsStopReason == QAAnswerSpeech.ReasonButton) EndRound(record, RoundTtsStopped);
            }
        }

        /// <summary>本轮内容结束（每个请求最多一次）：要已经显示过、上下文没变、没有被后台 / 停止 / 离开作废。</summary>
        void EndRound(RequestRecord record, string reason)
        {
            var region = RegionController.Instance;
            if (record == null || record != Current || record.RoundEnded || record.Suppressed || record.Interrupted || !record.Rendered || record.Outcome != "answered") return;
            if (region == null || !region.IsCurrent(record.Context)) return;
            record.RoundEnded = true;
            record.RoundEndReason = reason;
            ResearchLog.Write("round_end", "requestId", record.RequestId.ToString(), "turnId", record.TurnId, "reason", reason);
            if (RoundEnded != null)
            {
                try { RoundEnded(record, reason); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        public static string OriginName(QaOrigin origin)
        {
            switch (origin)
            {
                case QaOrigin.Starter: return "starter";
                case QaOrigin.Followup: return "followup";
                default: return "free";
            }
        }
    }
}
