using System;
using System.Collections.Generic;
using SRTP.Tour.UI;
using UnityEngine;

namespace SRTP.Tour.Research
{
    /// <summary>
    /// C 组的提问支持（A/B/C 2026-10-17，方案 §6、§9）。只在 C 组会话里存在（ResearchFlow 在会话开始时加上、结束时销毁）。
    /// - 提示机会：讲解自然结束、本轮内容结束（SharedQaService.RoundEnded）、恢复本站邀请。本站还没提问 → 起始问题（讲解结束 5 s 后检查）；
    ///   已有提问 → 立即准备 AI 追问（FollowupClient → FollowupProtocol.TryParse / Verify），合格后在「本轮结束 + 1 s」之后检查。
    ///   机会产生时本站暂停 / 全程安静 / 应用在后台 / 已有卡片或准备中 → 当场结束（不排队），记下全部原因。
    /// - 显示检查：会话和上下文、前台、暂停、安静、通道（ResearchChannel.Blockers）、已有卡片；全部原因都记，主要原因按 SupportRules.MainReason。
    /// - 卡片终态：问这个 → 共享问答（starter / followup）；跳过 → 排除；关闭 / 超时 → 记为显示过没接受（追问）；暂停 / 安静 → 设置限制。
    /// - 作废：新提问、打字、语音输入、离开、停止、结束会话、进后台。
    /// 时间都用 ResearchClock（回归检查用假时钟）；练习点的追问用配置里固定的问句，不调用 AI。
    /// 追问卡常驻（2026-10-24，用户要求）：回答第一次显示（SharedQaService.Expanded，answer_shown）就用完整回答准备追问，合格后立即显示，
    /// 不等朗读读完、不查通道占用；追问卡没有超时，打字、语音、新提问、开关面板都不收起（开关面板只换位置），
    /// 只有游客点「问这个 / 跳过 / 关闭 / 暂停 / 安静」、下一张追问卡顶替、离开或结束会话时才消失。round_end 不再产生机会。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SupportController : MonoBehaviour
    {
        public const string KindNarrationEnd = "narration_end", KindRoundEnd = "round_end", KindSiteResume = "site_resume", KindAnswerShown = "answer_shown";
        /// <summary>进入问答（叮东到位）时出起始问题卡（2026-10-28，用户在头显上提出）。</summary>
        public const string KindChatOpen = "chat_open";
        /// <summary>新的追问卡顶替还开着的卡（cancel 的原因）。</summary>
        public const string ReasonReplaced = "replaced";

        public static SupportController Instance { get; private set; }
        public static bool AppPaused { get; private set; }

        public InvitationCard card;
        public FollowupClient client;

        sealed class Opportunity
        {
            public string OppId = "";
            public string Kind = "";
            public string Branch = "";
            public OperationContext Context;
            public int RequestId;
            public double ContentEndAt;
        }

        /// <summary>追问卡换一个（2026-10-28）：点了「换一个」、新题还没回来时的上下文。</summary>
        sealed class Swap
        {
            public Opportunity Opp;
            public string OldInvitationId = "";
            public string OldPrepId = "";
            public string OldQuestion = "";
            public string OldEntryId = ""; // 起始问题卡
            public int Index;
            public int LeftAfter;
        }

        sealed class Ready
        {
            public Opportunity Opp;
            public string PrepId = "";
            public string Question = "";
            public double DueAt;
            public double WindowEnd;
        }

        Opportunity pendingStarter;
        double pendingStarterDue;
        Opportunity preparing;
        string preparingId = "";
        int preparingClient;
        double preparingStartedAt;
        Ready ready;
        Opportunity cardOpp;
        string cardPrepId = "";
        Swap swap;
        int cardStarterSwaps; // 对话位置的起始问题卡已经换了几次（swapIndex 用）
        int nextOpp, nextPrep, nextCard;
        int narrationEndedVisit = -1;
        NarrationTracker tracker;
        SharedQaService shared;

        public bool HasPendingStarter { get { return pendingStarter != null; } }
        public double PendingStarterDue { get { return pendingStarter != null ? pendingStarterDue : double.NaN; } }
        public bool PreparingFollowup { get { return preparing != null; } }
        /// <summary>换题请求在途（回归检查用）。</summary>
        public bool Swapping { get { return swap != null; } }
        public string PendingOppId { get { return pendingStarter != null ? pendingStarter.OppId : preparing != null ? preparing.OppId : ready != null ? ready.Opp.OppId : ""; } }
        /// <summary>最近一次没显示的主要原因和全部原因（回归检查用）。</summary>
        public string LastMainReason { get; private set; } = "";
        public List<string> LastAllReasons { get; private set; } = new List<string>();
        /// <summary>最近一次准备失败的细节（例如客户端的 unset / timeout / http_500）。</summary>
        public string LastDetail { get; private set; } = "";

        public static void SetAppPaused(bool paused)
        {
            AppPaused = paused;
            if (!paused || Instance == null) return;
            Instance.CancelPending(SupportRules.NotInteractive);
            var c = Instance.card; // 追问卡留着（摘下头显再戴上还在）；起始问题卡照旧收起
            if (c != null && c.Showing && c.CurrentKind == InvitationCard.Kind.Starter) c.Cancel(SupportRules.NotInteractive);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            AppPaused = false;
        }

        void Awake()
        {
            if (Instance != null && Instance != this) Debug.LogWarning("[Research] 有多个 SupportController，使用最后一个。");
            Instance = this;
            if (card == null) card = FindObjectOfType<InvitationCard>(true);
            if (client == null) client = FindObjectOfType<FollowupClient>(true);
        }

        void OnEnable()
        {
            Instance = this;
            tracker = NarrationTracker.Instance;
            shared = SharedQaService.Instance;
            if (tracker != null) tracker.NaturalEnd += OnNaturalEnd;
            if (shared != null)
            {
                shared.Expanded += OnAnswerExpanded;
                shared.RequestStarted += OnRequestStarted;
            }
            if (card != null)
            {
                card.Closed += OnCardClosed;
                card.CategoryBrowsed += OnCategoryBrowsed;
                card.SwapRequested += OnSwapRequested;
            }
            if (RegionController.Instance != null) RegionController.Instance.Leaving += OnLeaving;
            PanelManager.PanelOpened += OnPanelOpened;
            PanelManager.PanelClosed += OnPanelClosed;
            ResearchSession.Ending += OnSessionEnding;
            ChatModeView.Arrived += OnChatArrived;
        }

        void OnDisable()
        {
            if (tracker != null) tracker.NaturalEnd -= OnNaturalEnd;
            if (shared != null)
            {
                shared.Expanded -= OnAnswerExpanded;
                shared.RequestStarted -= OnRequestStarted;
            }
            if (card != null)
            {
                card.Closed -= OnCardClosed;
                card.SwapRequested -= OnSwapRequested;
                card.CategoryBrowsed -= OnCategoryBrowsed;
            }
            if (RegionController.Instance != null) RegionController.Instance.Leaving -= OnLeaving;
            PanelManager.PanelOpened -= OnPanelOpened;
            PanelManager.PanelClosed -= OnPanelClosed;
            ChatModeView.Arrived -= OnChatArrived;
            ResearchSession.Ending -= OnSessionEnding;
            if (client != null && preparing != null) client.Cancel(preparingClient);
            if (Instance == this) Instance = null; // 会话结束时先停用再销毁：Instance 当帧就变成 null
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        static ResearchSession CSession
        {
            get
            {
                var s = ResearchSession.Current;
                return s != null && s.Running && s.Condition == TourMode.C ? s : null;
            }
        }

        static ResearchParameters Params
        {
            get
            {
                var config = ResearchConfig.Load();
                return config != null ? config.Data.parameters : new ResearchParameters();
            }
        }

        // ------------------------------------------------------------ 提示机会

        void OnNaturalEnd(int playbackId)
        {
            if (RegionController.Instance != null) narrationEndedVisit = RegionController.Instance.VisitId;
            OnOpportunity(KindNarrationEnd, null);
        }

        /// <summary>回答第一次显示：立即准备追问（不再等本轮结束）。</summary>
        void OnAnswerExpanded(RequestRecord record)
        {
            OnOpportunity(KindAnswerShown, record);
        }

        /// <summary>answer_shown：卡片随回答立即出现，不查通道占用，已有的卡由新卡顶替。</summary>
        static bool Immediate(Opportunity opp) { return opp.Kind == KindAnswerShown || opp.Kind == KindChatOpen; } // 进入问答：卡片在对话里马上出现，问答面板开着不算占用

        /// <summary>一次提示机会（narration_end / round_end / site_resume / answer_shown）；返回机会编号，不是 C 组或没有地点时返回空串。</summary>
        public string OnOpportunity(string kind, RequestRecord record)
        {
            var session = CSession;
            var region = RegionController.Instance;
            if (session == null || region == null || region.CurrentPlaceId.Length == 0) return "";
            var place = session.Places.Get(region.CurrentPlaceId);
            var opp = new Opportunity
            {
                OppId = "O" + (++nextOpp), Kind = kind ?? "", Branch = SupportRules.Branch(place), Context = region.Context,
                RequestId = record != null ? record.RequestId : 0, ContentEndAt = ResearchClock.Now,
            };
            ResearchLog.Write("support_opportunity", "oppId", opp.OppId, "kind", opp.Kind, "branch", opp.Branch, "requestId", opp.RequestId > 0 ? opp.RequestId.ToString() : "");

            // 当场结束的情况：本站暂停、全程安静、在后台、已有卡片或准备中。记全部原因（通道的原因也一起记）。
            // answer_shown：新回答作废旧的准备（还在等的起始问题、追问准备都是上一轮的），已有的卡留到新卡顶替。
            if (Immediate(opp)) CancelPending(opp.Kind);
            var immediate = new List<string>();
            if (AppPaused) immediate.Add(SupportRules.NotInteractive);
            if (place.SitePaused) immediate.Add(SupportRules.SitePaused);
            if (session.GlobalQuiet) immediate.Add(SupportRules.GlobalQuiet);
            if ((!Immediate(opp) && card != null && card.Showing) || pendingStarter != null || preparing != null || ready != null) immediate.Add(SupportRules.ChannelCard);
            if (immediate.Count > 0)
            {
                var all = Immediate(opp) ? new List<string>() : ResearchChannel.Blockers(opp.RequestId);
                foreach (string r in immediate) if (!all.Contains(r)) all.Add(r);
                RecordNotShown(opp, all, "opportunity");
                return opp.OppId;
            }

            if (opp.Branch == SupportRules.BranchStarter && opp.Kind == KindChatOpen) PrepareStarter(opp); // 进入问答：不等起始问题的延迟
            else if (opp.Branch == SupportRules.BranchStarter)
            {
                pendingStarter = opp;
                pendingStarterDue = ResearchClock.Now + Params.starterDelaySeconds;
            }
            else StartFollowup(opp, place);
            return opp.OppId;
        }

        // ------------------------------------------------------------ 起始问题

        void PrepareStarter(Opportunity opp)
        {
            var config = ResearchConfig.Load();
            var session = CSession;
            var region = RegionController.Instance;
            if (session == null || region == null || !region.IsCurrent(opp.Context))
            {
                ResearchLog.Write("support_prepare_result", "oppId", opp.OppId, "branch", opp.Branch, "result", "stale", "reason", SupportRules.Stale);
                RecordNotShown(opp, new List<string> { SupportRules.Stale }, "prepare");
                return;
            }
            var place = session.Places.Get(opp.Context.PlaceId);
            var eligible = SupportRules.EligibleStarters(config, place, opp.Context.PlaceId);
            ResearchLog.Write("support_prepare_result", "oppId", opp.OppId, "branch", opp.Branch, "result", eligible.Count > 0 ? "qualified" : "none",
                "reason", eligible.Count > 0 ? "" : SupportRules.NoNewContent, "eligible", eligible.Count.ToString());
            if (eligible.Count == 0)
            {
                RecordNotShown(opp, new List<string> { SupportRules.NoNewContent }, "prepare");
                return;
            }
            var blockers = DisplayBlockers(opp);
            if (blockers.Count > 0) { RecordNotShown(opp, blockers, "display"); return; }
            ResearchLog.Write("support_display_check", "oppId", opp.OppId, "branch", opp.Branch, "pass", "true", "mainReason", "", "allReasons", "", "waitMs", Ms(ResearchClock.Now - opp.ContentEndAt));
            string invitationId = (++nextCard).ToString();
            double deadline = ResearchClock.Now + Params.cardTimeoutSeconds;
            string placeName = config != null ? config.PlaceName(opp.Context.PlaceId) : opp.Context.PlaceId;
            bool chat = opp.Kind == KindChatOpen; // 进入问答：对话位置的竖长卡，先显示第一条，「换一个」在可推的几条里换
            bool shownOk = chat ? card != null && card.ShowChatStarter(eligible, eligible[0].entryId, placeName, invitationId, Math.Min(eligible.Count - 1, Params.followupMaxSwaps))
                                : card != null && card.ShowStarter(eligible, placeName, invitationId, deadline);
            if (!shownOk)
            {
                RecordNotShown(opp, new List<string> { SupportRules.CardNotVisible }, "show");
                return;
            }
            cardOpp = opp;
            cardPrepId = "";
            cardStarterSwaps = 0;
            var ids = new List<string>();
            foreach (var s in eligible) ids.Add(s.entryId);
            var shownFields = new List<string> { "invitationId", invitationId, "oppId", opp.OppId, "branch", opp.Branch, "placement", chat ? "chat" : "main",
                "entryIds", string.Join("|", ids.ToArray()), "fromContentEndMs", Ms(ResearchClock.Now - opp.ContentEndAt) };
            if (chat) { shownFields.Add("entryId"); shownFields.Add(eligible[0].entryId); }
            if (ActivityLogger.Instance != null) shownFields.AddRange(ActivityLogger.Instance.HeadFields()); // 卡片出现时游客在走动 / 张望 / 静止
            ResearchLog.Write("invitation_shown", shownFields.ToArray());
        }

        // ------------------------------------------------------------ AI 追问

        void StartFollowup(Opportunity opp, PlaceState place)
        {
            var config = ResearchConfig.Load();
            var p = Params;
            string prepId = "F" + (++nextPrep);
            var input = new FollowupProtocol.Input
            {
                PlaceId = opp.Context.PlaceId,
                LandmarkName = AppContext.I != null ? AppContext.I.CurrentLandmarkName : "",
                NarrationHeard = NarrationHeard(),
                Turns = place.Turns,
                Asked = AskedQuestions(place),
                SkippedQuestions = place.SkippedQuestions,
                ShownNotAccepted = place.ShownNotAccepted,
                // answer_shown：回答刚开始呈现，带这一轮的完整回答（否则助手看到的是「游客还没看到」）
                FullAnswerTurnId = Immediate(opp) ? TurnIdOf(place, opp.RequestId) : "",
            };
            string message = FollowupProtocol.BuildUserMessage(input, p.followupDialogTurns, p.followupAnswerChars);
            ResearchLog.Write("support_prepare_start", Tagged(opp, "oppId", opp.OppId, "prepId", prepId, "branch", opp.Branch, "turns", place.Turns.Count.ToString(), "msgChars", message.Length.ToString()));

            // 练习点：固定的练习追问，不调用 AI（方案 §5）。问过或跳过之后按明显重复处理，不再推（终审修复）；关掉的可以再推，与正式参观相同。
            if (config != null && config.IsPractice(opp.Context.PlaceId))
            {
                string scripted = (config.Data.practice.followupQuestion ?? "").Trim();
                if (SupportRules.IsDuplicate(scripted, DuplicatesAgainst(config, place), p.duplicateThreshold))
                {
                    ResearchLog.Write("support_prepare_result", Tagged(opp, "oppId", opp.OppId, "prepId", prepId, "branch", opp.Branch, "result", "rejected", "reason", SupportRules.DuplicateRisk, "ms", "0", "scripted", "true"));
                    RecordNotShown(opp, new List<string> { SupportRules.DuplicateRisk }, "prepare");
                    return;
                }
                ResearchLog.Write("support_prepare_result", Tagged(opp, "oppId", opp.OppId, "prepId", prepId, "branch", opp.Branch, "result", "qualified", "reason", "", "ms", "0", "scripted", "true"));
                SetReady(opp, prepId, scripted);
                return;
            }
            preparing = opp;
            preparingId = prepId;
            preparingStartedAt = ResearchClock.Now;
            if (client == null)
            {
                OnFollowupResponse(0, new FollowupResponse { Error = "unset" });
                return;
            }
            preparingClient = -1;
            int id = client.Send(message, opp.Context.PlaceId, p.followupTimeoutSeconds, OnFollowupResponse); // DeepSeek 后端按地点带本站知识库片段
            if (preparing == opp) preparingClient = id; // 没设置时 Send 里已经同步回调过了
        }

        void OnFollowupResponse(int clientId, FollowupResponse response)
        {
            if (preparing == null || (preparingClient > 0 && clientId != preparingClient)) return;
            var opp = preparing;
            string prepId = preparingId;
            long ms = (long)Math.Round((ResearchClock.Now - preparingStartedAt) * 1000.0);
            preparing = null;
            preparingId = "";
            var session = CSession;
            var region = RegionController.Instance;
            var config = ResearchConfig.Load();
            if (session == null || region == null || !region.IsCurrent(opp.Context))
            {
                WritePrepare(opp, prepId, "stale", SupportRules.Stale, ms, null, null, response);
                RecordNotShown(opp, new List<string> { SupportRules.Stale }, "prepare");
                return;
            }
            LastDetail = response.Error ?? "";
            if (!response.Ok)
            {
                WritePrepare(opp, prepId, "failed", SupportRules.RequestFailed, ms, null, null, response, "detail", response.Error ?? "");
                RecordNotShown(opp, new List<string> { SupportRules.RequestFailed }, "prepare");
                return;
            }
            bool deepseek = response.Backend == "deepseek";
            FollowupProtocol.Result result;
            string error;
            if (!FollowupProtocol.TryParse(response.Content, out result, out error))
            {
                LastDetail = error;
                WritePrepare(opp, prepId, "rejected", SupportRules.ParseError, ms, null, deepseek ? null : response.Sources, response, "detail", error);
                RecordNotShown(opp, new List<string> { SupportRules.ParseError }, "prepare");
                return;
            }
            var place = session.Places.Get(opp.Context.PlaceId);
            var rule = deepseek ? FollowupProtocol.SourceRule.Deepseek : FollowupProtocol.SourceRule.Ragflow;
            var verdict = FollowupProtocol.Verify(result, response.Sources, config, opp.Context.PlaceId, place.Turns, DuplicatesAgainst(config, place), Params, rule);
            var logged = deepseek ? verdict.Cited : response.Sources; // DeepSeek：只记被引用的片段（发出的是本站全部片段）
            if (!verdict.Qualified)
            {
                WritePrepare(opp, prepId, result.Status == "none" ? "none" : "rejected", verdict.Reason, ms, result, logged, response);
                RecordNotShown(opp, new List<string> { verdict.Reason }, "prepare");
                return;
            }
            WritePrepare(opp, prepId, "qualified", verdict.Reason, ms, result, logged, response);
            SetReady(opp, prepId, verdict.Question);
        }

        void WritePrepare(Opportunity opp, string prepId, string result, string reason, long ms, FollowupProtocol.Result r, RagflowProtocol.Source[] sources, FollowupResponse response, params string[] extra)
        {
            var fields = new List<string> { "oppId", opp.OppId, "prepId", prepId, "branch", opp.Branch, "result", result, "reason", reason ?? "", "ms", ms.ToString() };
            if (sources != null) { fields.Add("docs"); fields.Add(RagflowProtocol.SourceNames(RagflowProtocol.Distinct(sources))); }
            if (response != null && response.Backend == "deepseek") // DeepSeek 追问（2026-10-18，方案 §7）
            {
                fields.AddRange(new[] { "backend", "deepseek", "model", response.Model ?? "", "sentChunks", response.SentChunks.ToString(), "promptTokens", response.PromptTokens.ToString(),
                    "cacheHitTokens", response.CacheHitTokens.ToString(), "completionTokens", response.CompletionTokens.ToString(), "finishReason", response.FinishReason ?? "", "http", response.Http.ToString() });
            }
            else if (response != null) { fields.Add("backend"); fields.Add("ragflow"); } // 终审小问题 1：RAGFlow 备用后端也记，统计按它只把 DeepSeek 的依据算进依据表
            if (r != null) { fields.Add("basis"); fields.Add(r.Basis ?? ""); fields.Add("basisInferred"); fields.Add(r.BasisInferred ? "true" : "false"); } // 依据不是原文，不受同意限制
            var session = ResearchSession.Current;
            if (r != null && session != null && session.ExtraConsent) // 方案 §9.4：生成的问句、要点、接续只在同意时记
            {
                fields.Add("question"); fields.Add(r.Question ?? "");
                fields.Add("newPoints"); fields.Add(string.Join("；", r.NewPoints ?? new string[0]));
                fields.Add("continues"); fields.Add(r.Continues ?? "");
            }
            if (extra != null) fields.AddRange(extra);
            ResearchLog.Write("support_prepare_result", Tagged(opp, fields.ToArray()));
        }

        void SetReady(Opportunity opp, string prepId, string question)
        {
            if (swap != null && swap.Opp == opp) { ShowSwapResult(prepId, question); return; } // 换题：不等显示检查，卡片已经在
            var p = Params;
            double due = Immediate(opp) ? ResearchClock.Now : Math.Max(opp.ContentEndAt + p.followupMinDelaySeconds, ResearchClock.Now);
            ready = new Ready { Opp = opp, PrepId = prepId, Question = question, DueAt = due, WindowEnd = due + p.displayWaitSeconds };
        }

        static string TurnIdOf(PlaceState place, int requestId)
        {
            var turn = requestId > 0 ? place.TurnOfRequest(requestId) : null;
            return turn != null ? turn.TurnId : "";
        }

        void TryShowReady()
        {
            var r = ready;
            var blockers = DisplayBlockers(r.Opp);
            if (blockers.Count > 0)
            {
                if (ResearchClock.Now < r.WindowEnd) return; // 等待窗口内每帧重查
                ready = null;
                RecordNotShown(r.Opp, blockers, "display");
                return;
            }
            ready = null;
            ResearchLog.Write("support_display_check", "oppId", r.Opp.OppId, "branch", r.Opp.Branch, "pass", "true", "mainReason", "", "allReasons", "", "waitMs", Ms(ResearchClock.Now - r.Opp.ContentEndAt));
            if (card != null && card.Showing) card.Cancel(ReasonReplaced); // 新追问顶替旧卡（OnCardClosed 先把旧卡记完）
            var placement = CardPlacement();
            double deadline = double.PositiveInfinity; // 追问卡没有超时，游客关掉才消失
            string invitationId = (++nextCard).ToString();
            if (card == null || !card.ShowFollowup(r.Question, invitationId, deadline, placement, Params.followupMaxSwaps))
            {
                RecordNotShown(r.Opp, new List<string> { SupportRules.CardNotVisible }, "show");
                return;
            }
            cardOpp = r.Opp;
            cardPrepId = r.PrepId;
            WriteShown(invitationId, r.Opp, r.PrepId, r.Question, placement);
        }

        void WriteShown(string invitationId, Opportunity opp, string prepId, string question, InvitationCard.Placement placement, params string[] extra)
        {
            var fields = new List<string> { "invitationId", invitationId, "oppId", opp.OppId, "branch", opp.Branch, "placement", placement == InvitationCard.Placement.Chat ? "chat" : placement == InvitationCard.Placement.Panel ? "panel" : "main",
                "prepId", prepId, "fromContentEndMs", Ms(ResearchClock.Now - opp.ContentEndAt) };
            var session = ResearchSession.Current;
            if (session != null && session.ExtraConsent) { fields.Add("question"); fields.Add(question); }
            if (extra != null) fields.AddRange(extra);
            if (ActivityLogger.Instance != null) fields.AddRange(ActivityLogger.Instance.HeadFields());
            ResearchLog.Write("invitation_shown", fields.ToArray());
        }

        // ------------------------------------------------------------ 换一个（追问卡换一个 2026-10-28，设计 §4）

        /// <summary>卡片已以 swap 结束旧卡（OnCardClosed 记下了上下文），现在在思考中：同一个机会再准备一题。</summary>
        void OnSwapRequested(string oldInvitationId)
        {
            var s0 = swap;
            var session = CSession;
            var region = RegionController.Instance;
            if (s0 == null || s0.OldInvitationId != oldInvitationId || session == null || region == null || !region.IsCurrent(s0.Opp.Context))
            {
                swap = null;
                if (card != null && card.Thinking) card.Cancel(SupportRules.Stale);
                return;
            }
            if (s0.Opp.Branch == SupportRules.BranchStarter) { ShowStarterSwap(session.Places.Get(s0.Opp.Context.PlaceId)); return; } // 起始问题：不调 AI，马上换
            if (preparing != null) CancelPending("swap"); // 同一时间只准备一题
            StartFollowup(s0.Opp, session.Places.Get(s0.Opp.Context.PlaceId));
        }

        /// <summary>对话位置的起始问题卡点了「换一个」：换成本站下一条可推的起始问题；没有了就恢复上一条。</summary>
        void ShowStarterSwap(PlaceState place)
        {
            var s0 = swap;
            var config = ResearchConfig.Load();
            var eligible = SupportRules.EligibleStarters(config, place, s0.Opp.Context.PlaceId);
            if (eligible.Count == 0) { RestoreSwap(); return; }
            swap = null;
            var next = eligible[0];
            string invitationId = (++nextCard).ToString();
            if (card == null || !card.ShowSwapResult(next.question, invitationId, s0.LeftAfter, false, next.entryId)) return;
            cardOpp = s0.Opp;
            cardPrepId = "";
            WriteShown(invitationId, s0.Opp, "", next.question, card.CurrentPlacement, "entryId", next.entryId, "swapOf", s0.OldInvitationId, "swapIndex", s0.Index.ToString());
        }

        /// <summary>叮东走到位：C 组、本站还没提问、还有可推的起始问题、没有别的卡时，出对话位置的起始问题卡（2026-10-28）。</summary>
        void OnChatArrived()
        {
            var session = CSession;
            var region = RegionController.Instance;
            if (session == null || region == null || region.CurrentPlaceId.Length == 0 || card == null || card.Showing) return;
            var place = session.Places.Get(region.CurrentPlaceId);
            if (SupportRules.Branch(place) != SupportRules.BranchStarter) return; // 本站问过了：追问卡照旧在回答后出
            if (SupportRules.EligibleStarters(ResearchConfig.Load(), place, region.CurrentPlaceId).Count == 0) return; // 都问过 / 跳过了：不记机会
            OnOpportunity(KindChatOpen, null);
        }

        /// <summary>终审 Important 1：换题那次准备的事件（准备开始 / 结果、没出的检查、作废）带 swap=true，统计不把它们算进主漏斗的按机会计数。</summary>
        string[] Tagged(Opportunity opp, params string[] fields)
        {
            if (swap == null || swap.Opp != opp) return fields;
            var list = new List<string>(fields) { "swap", "true" };
            return list.ToArray();
        }

        /// <summary>换题结果合格：同一张卡显示新题。</summary>
        void ShowSwapResult(string prepId, string question)
        {
            var s0 = swap;
            swap = null;
            string invitationId = (++nextCard).ToString();
            if (card == null || !card.ShowSwapResult(question, invitationId, s0.LeftAfter, false)) return;
            cardOpp = s0.Opp;
            cardPrepId = prepId;
            WriteShown(invitationId, s0.Opp, prepId, question, card.CurrentPlacement, "swapOf", s0.OldInvitationId, "swapIndex", s0.Index.ToString());
        }

        /// <summary>换题失败、不合格或超时：恢复上一题（原 prepId），本轮不能再换。</summary>
        void RestoreSwap()
        {
            var s0 = swap;
            swap = null;
            string invitationId = (++nextCard).ToString();
            if (card == null || !card.ShowSwapResult(s0.OldQuestion, invitationId, 0, true, s0.OldEntryId.Length > 0 ? s0.OldEntryId : null)) return;
            cardOpp = s0.Opp;
            cardPrepId = s0.OldPrepId;
            WriteShown(invitationId, s0.Opp, s0.OldPrepId, s0.OldQuestion, card.CurrentPlacement, "swapOf", s0.OldInvitationId, "swapIndex", s0.Index.ToString(), "swapRestored", "true");
        }

        /// <summary>作废在途的换题（提问、结束对话、离开、结束参观）：卡片收起，迟到的结果丢弃。</summary>
        void CancelSwap(string reason)
        {
            if (swap == null) return;
            var opp = swap.Opp;
            swap = null;
            if (preparing == opp)
            {
                ResearchLog.Write("support_cancelled", "oppId", preparing.OppId, "prepId", preparingId, "reason", reason ?? "", "swap", "true");
                if (client != null) client.Cancel(preparingClient);
                preparing = null;
                preparingId = "";
            }
            else ResearchLog.Write("support_cancelled", "oppId", opp.OppId, "prepId", "", "reason", reason ?? "", "swap", "true"); // 还没开始准备（例如练习点马上恢复前）也留一条
            if (card != null && card.Thinking) card.Cancel(reason);
        }

        /// <summary>叮东对话问答（2026-10-25）：问答面板（和叮东对话）开着 → 叮东右侧；别的面板开着 → 面板下方；都没开 → 主界面。</summary>
        static InvitationCard.Placement CardPlacement()
        {
            var manager = PanelManager.Instance;
            if (manager != null && manager.CurrentId == PanelManager.QaId) return InvitationCard.Placement.Chat;
            return AnyPanelOpen() ? InvitationCard.Placement.Panel : InvitationCard.Placement.Main;
        }

        static bool AnyPanelOpen()
        {
            var manager = PanelManager.Instance;
            return manager != null && manager.CurrentId.Length > 0;
        }

        string NarrationHeard()
        {
            var narration = NarrationManager.Instance;
            var region = RegionController.Instance;
            string text = narration != null ? narration.currentText ?? "" : "";
            if (text.Length == 0) return "";
            if (region != null && narrationEndedVisit == region.VisitId) return text;
            var clip = narration.currentClip;
            float played = tracker != null ? tracker.LastTime : 0f;
            if (clip == null || clip.length <= 0f) return "";
            int n = Mathf.Clamp(Mathf.FloorToInt(text.Length * Mathf.Clamp01(played / clip.length)), 0, text.Length);
            return text.Substring(0, n);
        }

        static List<string> AskedQuestions(PlaceState place)
        {
            var list = new List<string>();
            foreach (var t in place.Turns) if (!string.IsNullOrEmpty(t.Question)) list.Add(t.Question);
            return list;
        }

        /// <summary>明显重复的比较对象：本站已问的问句、跳过的追问、已问或已跳过的起始问题（问句和同义问法）。</summary>
        static List<string> DuplicatesAgainst(ResearchConfig config, PlaceState place)
        {
            var list = AskedQuestions(place);
            list.AddRange(place.SkippedQuestions);
            if (config != null)
                foreach (var s in config.StartersOf(place.PlaceId))
                {
                    if (s == null || (!place.StarterAsked.Contains(s.entryId) && !place.StarterSkipped.Contains(s.entryId))) continue;
                    list.Add(s.question);
                    if (s.synonyms != null) list.AddRange(s.synonyms);
                }
            return list;
        }

        // ------------------------------------------------------------ 显示检查

        List<string> DisplayBlockers(Opportunity opp)
        {
            var reasons = new List<string>();
            var session = CSession;
            var region = RegionController.Instance;
            if (session == null || region == null || !region.IsCurrent(opp.Context)) reasons.Add(SupportRules.ContextInvalid);
            if (AppPaused) reasons.Add(SupportRules.NotInteractive);
            if (session != null && region != null && region.CurrentPlaceId.Length > 0 && session.Places.Get(region.CurrentPlaceId).SitePaused) reasons.Add(SupportRules.SitePaused);
            if (session != null && session.GlobalQuiet) reasons.Add(SupportRules.GlobalQuiet);
            if (Immediate(opp)) return reasons; // 随回答立即出现：不查通道，已有的卡由新卡顶替
            foreach (string r in ResearchChannel.Blockers(opp.RequestId)) if (!reasons.Contains(r)) reasons.Add(r);
            if (card != null && card.Showing) reasons.Add(SupportRules.ChannelCard);
            return reasons;
        }

        void RecordNotShown(Opportunity opp, List<string> reasons, string stage)
        {
            LastAllReasons = new List<string>(reasons);
            LastMainReason = SupportRules.MainReason(reasons);
            ResearchLog.Write("support_display_check", Tagged(opp, "oppId", opp.OppId, "branch", opp.Branch, "pass", "false", "stage", stage, "mainReason", LastMainReason,
                "mainCategory", SupportRules.CategoryOf(LastMainReason), "allReasons", string.Join("|", reasons.ToArray()), "waitMs", Ms(ResearchClock.Now - opp.ContentEndAt)));
            if (stage == "prepare" && swap != null && swap.Opp == opp) // 换题没出新题：恢复上一题（地点已失效时收起）
            {
                var region = RegionController.Instance;
                if (CSession != null && region != null && region.IsCurrent(opp.Context)) RestoreSwap();
                else CancelSwap(SupportRules.Stale);
            }
        }

        static string Ms(double seconds)
        {
            return ((long)Math.Round(seconds * 1000.0)).ToString();
        }

        void Update()
        {
            double now = ResearchClock.Now;
            if (pendingStarter != null && now >= pendingStarterDue)
            {
                var opp = pendingStarter;
                pendingStarter = null;
                PrepareStarter(opp);
            }
            if (ready != null && now >= ready.DueAt) TryShowReady();
            if (card != null && card.Showing && now >= card.Deadline) card.Timeout();
        }

        // ------------------------------------------------------------ 卡片终态

        void OnCategoryBrowsed(string invitationId, string entryId)
        {
            var config = ResearchConfig.Load();
            var s = config != null ? config.Starter(entryId) : null;
            ResearchLog.Write("category_browse", "invitationId", invitationId, "entryId", entryId, "category", s != null ? s.category : "");
        }

        void OnCardClosed(string invitationId, string outcome, string reason)
        {
            var opp = cardOpp;
            string prepId = cardPrepId;
            cardOpp = null;
            cardPrepId = "";
            bool starter = card != null && card.CurrentKind == InvitationCard.Kind.Starter;
            var selected = card != null ? card.SelectedStarter : null;
            string question = starter ? (selected != null ? selected.question : "") : (card != null ? card.FollowupQuestion : "");
            ResearchLog.Write("invitation_closed", "invitationId", invitationId, "oppId", opp != null ? opp.OppId : "", "branch", starter ? SupportRules.BranchStarter : SupportRules.BranchFollowup,
                "outcome", outcome, "reason", reason ?? "", "entryId", selected != null ? selected.entryId : "", "prepId", prepId);
            var session = CSession;
            var region = RegionController.Instance;
            if (session == null || region == null || opp == null || !region.IsCurrent(opp.Context)) return;
            var place = session.Places.Get(opp.Context.PlaceId);
            switch (outcome)
            {
                case InvitationCard.OutcomeAccept:
                    if (shared == null || PanelManager.Instance == null) return;
                    if (!PanelManager.Instance.IsOpen(PanelManager.QaId)) PanelManager.Instance.Open(PanelManager.QaId);
                    if (starter && selected != null) shared.Ask(selected.question, QaOrigin.Starter, selected.entryId, "");
                    else if (!starter) shared.Ask(question, QaOrigin.Followup, "", prepId);
                    break;
                case InvitationCard.OutcomeSkip:
                    if (starter) foreach (var s in card.Starters) place.Add(place.StarterSkipped, s.entryId);
                    else place.Add(place.SkippedQuestions, question);
                    break;
                case InvitationCard.OutcomeSwap: // 换一个：旧题记已跳过（出题避开它和同义改写）；卡片接着 SwapRequested
                    int left = card.SwapsLeft;
                    if (starter) // 对话位置的起始问题卡：这一条记已跳过，下一条从本站可推的里取
                    {
                        if (selected != null) place.Add(place.StarterSkipped, selected.entryId);
                        swap = new Swap { Opp = opp, OldInvitationId = invitationId, OldQuestion = question, OldEntryId = selected != null ? selected.entryId : "", Index = ++cardStarterSwaps, LeftAfter = Math.Max(0, left - 1) };
                        break;
                    }
                    place.Add(place.SkippedQuestions, question);
                    swap = new Swap { Opp = opp, OldInvitationId = invitationId, OldPrepId = prepId, OldQuestion = question, Index = Params.followupMaxSwaps - left + 1, LeftAfter = Math.Max(0, left - 1) };
                    break;
                case InvitationCard.OutcomeClose:
                case InvitationCard.OutcomeTimeout:
                    if (!string.IsNullOrEmpty(question)) place.Add(place.ShownNotAccepted, question);
                    break;
                case InvitationCard.OutcomeCancel:
                    if (reason == InvitationCard.ReasonSitePause) PauseSite();
                    else if (reason == InvitationCard.ReasonGlobalQuiet) SetQuiet(true);
                    else if (reason == ReasonReplaced && !string.IsNullOrEmpty(question)) place.Add(place.ShownNotAccepted, question);
                    break;
            }
        }

        // ------------------------------------------------------------ 作废

        /// <summary>作废待检查的起始问题、正在准备和等待显示的追问，并收起卡片。</summary>
        public void CancelAll(string reason)
        {
            CancelSwap(reason);
            CancelPending(reason);
            if (card != null && card.Showing) card.Cancel(reason);
        }

        public void CancelPending(string reason)
        {
            if (reason != "swap") CancelSwap(reason); // 新提问等：在途的换题也作废
            if (pendingStarter != null) { ResearchLog.Write("support_cancelled", "oppId", pendingStarter.OppId, "reason", reason ?? ""); pendingStarter = null; }
            if (preparing != null)
            {
                ResearchLog.Write("support_cancelled", "oppId", preparing.OppId, "prepId", preparingId, "reason", reason ?? "");
                if (client != null) client.Cancel(preparingClient);
                preparing = null;
                preparingId = "";
            }
            if (ready != null) { ResearchLog.Write("support_cancelled", "oppId", ready.Opp.OppId, "prepId", ready.PrepId, "reason", reason ?? ""); ready = null; }
        }

        void OnLeaving(string placeId, string reason) { CancelAll(SupportRules.Left); }
        void OnSessionEnding(ResearchSession session) { CancelAll("end_session"); }
        // 新提问只作废还没出现的准备；打字、语音输入不再作废（追问卡常驻，2026-10-24）
        void OnRequestStarted(RequestRecord record) { CancelPending("question_started"); }

        bool FollowupShowing { get { return card != null && card.Showing && card.CurrentKind == InvitationCard.Kind.Followup; } }

        void OnPanelOpened(string id)
        {
            // 追问卡：挪到面板下方，不收起。起始问题卡（只在主界面）：打开任何面板都收起（10-16 Q3）。
            if (FollowupShowing) card.Move(CardPlacement()); // 问答（对话）→ 叮东右侧，别的面板 → 面板下方
            else if (card != null && card.Showing && card.CurrentPlacement == InvitationCard.Placement.Main) card.Cancel(InvitationCard.ReasonPanelOpened);
        }

        void OnPanelClosed(string id, string reason)
        {
            if (id == PanelManager.QaId) CancelSwap("chat_ended"); // 结束对话时还在换题：作废（设计 §4-4）
            if (id == PanelManager.QaId && card != null && card.Showing && card.ChatStarter) card.Cancel(InvitationCard.ReasonPanelClosed); // 进入问答时的起始问题卡随对话收起，下次进来再出
            if (id == PanelManager.QaId && FollowupShowing) card.Cancel(InvitationCard.ReasonPanelClosed); // 追问卡也随对话收起（10-30：结束对话后不再留在主界面）
            // 追问卡：面板都关了就回到主界面（被别的面板挤掉时那个面板还开着，留在面板下方）
            if (FollowupShowing) card.Move(CardPlacement());
        }

        // ------------------------------------------------------------ 暂停本站、全程安静

        public void PauseSite()
        {
            var session = CSession;
            var region = RegionController.Instance;
            if (session == null || region == null || region.CurrentPlaceId.Length == 0) return;
            var place = session.Places.Get(region.CurrentPlaceId);
            if (place.SitePaused) return;
            CancelAll(SupportRules.SitePaused);
            place.SitePaused = true;
            ResearchLog.Write("site_pause");
        }

        /// <summary>「恢复本站邀请」：解除本站暂停，并产生一次机会（site_resume）。</summary>
        public void ResumeSite()
        {
            var session = CSession;
            var region = RegionController.Instance;
            if (session == null || region == null || region.CurrentPlaceId.Length == 0) return;
            var place = session.Places.Get(region.CurrentPlaceId);
            if (!place.SitePaused) return;
            place.SitePaused = false;
            ResearchLog.Write("site_resume");
            OnOpportunity(KindSiteResume, null);
        }

        /// <summary>全程安静：开启时作废所有准备；关闭只解除限制，不产生机会（D07）。</summary>
        public void SetQuiet(bool on)
        {
            var session = CSession;
            if (session == null || session.GlobalQuiet == on) return;
            if (on) CancelAll(SupportRules.GlobalQuiet);
            session.SetGlobalQuiet(on, on ? "invitation_card" : "limit_bar");
        }
    }
}
