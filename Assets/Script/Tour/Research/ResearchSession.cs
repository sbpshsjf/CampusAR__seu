using System;
using UnityEngine;

namespace SRTP.Tour.Research
{
    /// <summary>
    /// 运行状态：None = 没有会话（只在编辑器回归的旧检查里出现，行为与 v22b 相同）；Demo = 普通导览（不记研究日志）；
    /// A/B/C 三组（2026-10-17 新稿）：A = 基础导览（没有问答）；B = 自由问答；C = 完整框架（B + 提问支持）。
    /// 2026-10-28（B 组详情资料卡）：B 改为没有问答、「详情」是资料卡；C 也用资料卡。
    /// </summary>
    public enum TourMode { None, Demo, A, C, B }

    /// <summary>开始会话时的选项（A/B/C，2026-10-17）：练习会话（与四站无关的练习点，日志写到 research/practice/）；额外内容保存同意（开始页逐人选择）。</summary>
    public sealed class SessionOptions
    {
        public bool Practice;
        public bool ExtraConsent;
    }

    /// <summary>
    /// 一次参观会话（A/C 实验，2026-10-16）：sessionId、匿名参与者编号、条件（开始后锁定）、全局安静、每个地点的状态。
    /// 同一时间只有一个会话；结束后才能开新会话，新会话不继承旧会话的任何状态。
    /// </summary>
    public sealed class ResearchSession
    {
        public static ResearchSession Current { get; private set; }

        /// <summary>当前运行状态；没有会话时为 None。</summary>
        public static TourMode Mode { get { return Current != null && Current.Running ? Current.Condition : TourMode.None; } }
        /// <summary>导览会话（A、B、C、普通导览）里才启用的共同补齐。</summary>
        public static bool TourRulesActive { get { return Mode != TourMode.None; } }
        /// <summary>有问答：C、普通导览（A、B 组没有问答，导航栏不显示「问答」；B 组 2026-10-28 起去掉）。练习会话按参与者的组别。</summary>
        public static bool QaEnabled { get { return Mode == TourMode.C || Mode == TourMode.Demo; } }
        /// <summary>写研究日志：A、B、C（练习会话也写，但写到 research/practice/）；普通导览不写。</summary>
        public static bool Logging { get { return Mode == TourMode.A || Mode == TourMode.B || Mode == TourMode.C; } }
        /// <summary>提问支持（起始问题卡、AI 追问卡、暂停 / 安静）：只有 C（练习中的 C 也有）。</summary>
        public static bool InvitationsEnabled { get { return Mode == TourMode.C; } }

        public static event Action<ResearchSession> Started;
        public static event Action<ResearchSession> Ending;
        public static event Action<ResearchSession> Ended;

        public string SessionId { get; private set; }
        public string ParticipantCode { get; private set; }
        public TourMode Condition { get; private set; }
        public DateTime StartedUtc { get; private set; }
        /// <summary>开始时的研究时钟读数（ResearchClock.Now）。</summary>
        public double StartedAt { get; private set; }
        public bool GlobalQuiet { get; private set; }
        /// <summary>练习会话（开始后不变）。</summary>
        public bool IsPractice { get; private set; }
        /// <summary>额外内容保存同意（开始页逐人选择，开始后不变）：同意时才记问句原文、生成追问原文等。</summary>
        public bool ExtraConsent { get; private set; }
        public bool Running { get; private set; }
        public string EndReason { get; private set; }
        public readonly PlaceStateStore Places = new PlaceStateStore();

        double backgroundTotal;
        double backgroundSince = double.NaN;

        static readonly System.Random random = new System.Random(Guid.NewGuid().GetHashCode());

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Current = null;
        }

        /// <summary>
        /// 开始会话。已有会话在运行时抛 InvalidOperationException（条件锁定，T02）。
        /// startFields：session_start 的附加字段（成对的键、值；阶段 7 开始页写分组来源、已有同编号会话数、问答服务器状态）。
        /// </summary>
        public static ResearchSession Start(TourMode mode, string participantCode, params string[] startFields)
        {
            return Start(mode, participantCode, new SessionOptions(), startFields);
        }

        /// <summary>开始会话（A/B/C）：options 给出练习、额外内容保存同意，写进 session_start 和快照。</summary>
        public static ResearchSession Start(TourMode mode, string participantCode, SessionOptions options, params string[] startFields)
        {
            options = options ?? new SessionOptions();
            if (mode == TourMode.None) throw new ArgumentException("会话的条件不能是 None");
            if (Current != null && Current.Running) throw new InvalidOperationException("会话 " + Current.SessionId + " 还在进行，结束后才能开新会话");
            var session = new ResearchSession
            {
                SessionId = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + random.Next(0, 0x10000).ToString("x4"),
                ParticipantCode = participantCode ?? "",
                Condition = mode,
                StartedUtc = DateTime.UtcNow,
                StartedAt = ResearchClock.Now,
                IsPractice = options.Practice,
                ExtraConsent = options.ExtraConsent,
                Running = true,
            };
            Current = session;
            ResearchLog.BeginSession(session);
            var fields = new System.Collections.Generic.List<string> { "practice", session.IsPractice ? "true" : "false", "extraConsent", session.ExtraConsent ? "true" : "false" };
            if (startFields != null) fields.AddRange(startFields);
            ResearchLog.Write("session_start", fields.ToArray()); // 条件、编号在公共字段里
            Debug.Log("[Research] 开始会话 " + session.SessionId + "（" + mode + "，" + session.ParticipantCode + "）");
            Raise(Started, session);
            return session;
        }

        /// <summary>结束会话（重复调用无效）。</summary>
        public void End(string reason)
        {
            if (!Running) return;
            Raise(Ending, this); // RegionController 在这里离开当前地点（region_exit end_session）
            ResearchLog.Write("session_durations", DurationFields(ResearchClock.Now));
            ResearchLog.Write("session_end", "reason", reason ?? "");
            Running = false;
            EndReason = reason ?? "";
            ResearchLog.EndSession(this);
            if (Current == this) Current = null;
            Debug.Log("[Research] 结束会话 " + SessionId + "（" + EndReason + "）");
            Raise(Ended, this);
        }

        /// <summary>回归检查：模拟杀进程——不写 session_end、不写结束标记，直接丢掉当前会话（已写的记录留在磁盘上）。</summary>
        public static void AbandonForTests()
        {
            if (Current == null) return;
            ResearchLog.AbandonForTests();
            Current.Running = false;
            Current = null;
        }

        /// <summary>进 / 出后台（摘头显、切到别的应用；ResearchFlow.SimulatePause 调用）。重复调用不重复计时。</summary>
        public void SetBackground(bool paused, double now)
        {
            bool inBackground = !double.IsNaN(backgroundSince);
            if (paused == inBackground) return;
            if (paused) backgroundSince = now;
            else
            {
                backgroundTotal += Math.Max(0, now - backgroundSince);
                backgroundSince = double.NaN;
            }
        }

        /// <summary>到 now 为止进后台的总秒数（含还没回前台的这一段）。</summary>
        public double BackgroundSeconds(double now)
        {
            return backgroundTotal + (double.IsNaN(backgroundSince) ? 0 : Math.Max(0, now - backgroundSince));
        }

        /// <summary>
        /// 参观时长（阶段 9，用户 2026-10-16 确认：钟表时长和有效时长都记，统计以有效时长为主；单独记没选地点的时间；头显上不显示）：
        /// totalMs（从开始到 now）、backgroundMs（进后台）、activeMs（= total − background）、noPlaceMs / noPlaceActiveMs（没选地点），
        /// 以及研究配置里每个地点的 &lt;placeId&gt;_visits、_dwellMs、_activeMs（没去过的记 0）。没选地点 = 总时长 − 各地点停留之和。
        /// </summary>
        public string[] DurationFields(double now)
        {
            long total = Ms(now - StartedAt);
            long background = Ms(BackgroundSeconds(now));
            long active = total - background;
            var ids = new System.Collections.Generic.List<string>();
            var config = ResearchConfig.Load();
            if (config != null && config.Data != null && config.Data.places != null)
                foreach (var place in config.Data.places)
                    if (place != null && !ids.Contains(place.placeId)) ids.Add(place.placeId);
            foreach (var state in Places.All)
                if (state.VisitCount > 0 && !ids.Contains(state.PlaceId)) ids.Add(state.PlaceId);
            var places = new System.Collections.Generic.List<string>();
            long dwellSum = 0, activeSum = 0;
            foreach (string id in ids)
            {
                var state = Places.Find(id);
                long dwell = state != null ? Ms(state.DwellSeconds) : 0;
                long placeActive = state != null ? Ms(state.ActiveSeconds) : 0;
                places.AddRange(new[] { id + "_visits", (state != null ? state.VisitCount : 0).ToString(), id + "_dwellMs", dwell.ToString(), id + "_activeMs", placeActive.ToString() });
                dwellSum += dwell;
                activeSum += placeActive;
            }
            var fields = new System.Collections.Generic.List<string>
            {
                "totalMs", total.ToString(), "activeMs", active.ToString(), "backgroundMs", background.ToString(),
                "noPlaceMs", (total - dwellSum).ToString(), "noPlaceActiveMs", (active - activeSum).ToString(),
            };
            fields.AddRange(places);
            return fields.ToArray();
        }

        static long Ms(double seconds)
        {
            return (long)Math.Round(seconds * 1000.0);
        }

        /// <summary>全局安静（只作用于自动邀请，跨地点保持）。</summary>
        public void SetGlobalQuiet(bool on, string source)
        {
            if (GlobalQuiet == on) return;
            GlobalQuiet = on;
            ResearchLog.Write(on ? "global_quiet_on" : "global_quiet_off", "source", source ?? "");
        }

        static void Raise(Action<ResearchSession> handler, ResearchSession session)
        {
            if (handler == null) return;
            foreach (Action<ResearchSession> h in handler.GetInvocationList())
            {
                try { h(session); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }
}
