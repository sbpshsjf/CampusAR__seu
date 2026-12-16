using System;
using SRTP.Tour.UI;
using UnityEngine;

namespace SRTP.Tour.Research
{
    /// <summary>一个异步操作所属的上下文；回答、检查、卡片在呈现前都要和当前上下文比对，过期的丢弃。</summary>
    public struct OperationContext
    {
        public string SessionId;
        public string PlaceId;
        public int VisitId;
        public int Revision;

        public override string ToString()
        {
            return SessionId + "/" + PlaceId + "/v" + VisitId + "/r" + Revision;
        }
    }

    /// <summary>
    /// 手动区域控制（A/C 实验，2026-10-16；Guide 第 5 节）：导览会话里选地点 = Activate（同一地点幂等，不重播、不新建访问），
    /// 「离开当前地点」= Leave（先让上下文失效，再取消一切）。每次进入一个地点建立新的 visitId，contextRevision 在进入和离开时都加一，
    /// 所以即使回到同一个地点，上一次访问发出的迟到结果也对不上上下文。进入后立即从头播放固定语音（重访也一样）。
    /// 没有会话时不接管：选地点照旧走 LandmarkSelector。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class RegionController : MonoBehaviour
    {
        public static RegionController Instance { get; private set; }

        [Tooltip("练习点的讲解音频（A/B/C 实验，ResearchTools/make_practice_audio.py 合成）")]
        public AudioClip practiceNarration;

        public string CurrentPlaceId { get; private set; } = "";
        /// <summary>本会话里第几次进入地点（每次进入加一）。</summary>
        public int VisitId { get; private set; }
        public int Revision { get; private set; }
        public double VisitStartedAt { get; private set; }
        double visitBackgroundAt;

        /// <summary>进入地点：placeId、visitId、是否重访。</summary>
        public event Action<string, int, bool> Activated;
        /// <summary>开始离开：placeId、原因。此时 Revision 已经加一（旧操作已失效），各模块在这里取消自己的任务。</summary>
        public event Action<string, string> Leaving;
        /// <summary>离开完成：placeId、原因。</summary>
        public event Action<string, string> Left;

        public OperationContext Context
        {
            get
            {
                var session = ResearchSession.Current;
                return new OperationContext { SessionId = session != null ? session.SessionId : "", PlaceId = CurrentPlaceId, VisitId = VisitId, Revision = Revision };
            }
        }

        public bool IsCurrent(OperationContext ctx)
        {
            var now = Context;
            return ctx.SessionId == now.SessionId && ctx.PlaceId == now.PlaceId && ctx.VisitId == now.VisitId && ctx.Revision == now.Revision && now.PlaceId.Length > 0;
        }

        void Awake()
        {
            if (Instance != null && Instance != this) Debug.LogWarning("[Research] 场景里有多个 RegionController，使用最后一个。");
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnEnable()
        {
            ResearchSession.Started += OnSessionStarted;
            ResearchSession.Ending += OnSessionEnding;
        }

        void OnDisable()
        {
            ResearchSession.Started -= OnSessionStarted;
            ResearchSession.Ending -= OnSessionEnding;
        }

        void OnSessionStarted(ResearchSession session)
        {
            CurrentPlaceId = "";
            VisitId = 0;
            Revision++;
        }

        void OnSessionEnding(ResearchSession session)
        {
            Leave("end_session");
            Revision++;
        }

        /// <summary>
        /// 进入地点（导览会话里由地点选择卡调用）。地点不存在时返回 false。
        /// A/B/C 练习（2026-10-17）：练习会话里只接受练习点，正式会话里不接受练习点；练习点不经 LandmarkSelector（没有识别目标、没有数字人和标题牌），
        /// 直接设 AppContext（问答用配置里的 qaLandmarkName）和练习讲解。
        /// </summary>
        public bool Activate(string placeId, string source)
        {
            var session = ResearchSession.Current;
            var selector = LandmarkSelector.Instance;
            if (!ResearchSession.TourRulesActive || session == null || selector == null) return false;
            ResearchLog.Write("region_activate_request", "target", placeId ?? "", "source", source ?? "");
            bool practice = placeId == ResearchConfig.PracticePlaceId;
            if (practice != session.IsPractice)
            {
                Debug.LogWarning("[Research] " + (session.IsPractice ? "练习时只能进入练习点" : "正式参观不能进入练习点") + "，忽略 " + placeId + "。");
                return false;
            }
            var config = practice ? ResearchConfig.Load() : null;
            if (practice ? (config == null || config.Data.practice == null) : selector.AnchorOf(placeId) == null)
            {
                Debug.LogWarning("[Research] 没有地点 " + placeId + "，忽略这次选择。");
                return false;
            }
            if (placeId == CurrentPlaceId)
            {
                ResearchLog.Write("region_repeat_click", "source", source ?? "");
                return true;
            }
            if (CurrentPlaceId.Length > 0) Leave("switch");

            var state = session.Places.Get(placeId);
            state.VisitCount++;
            bool revisit = state.VisitCount > 1;
            Revision++;
            VisitId++;
            CurrentPlaceId = placeId;
            VisitStartedAt = ResearchClock.Now;
            visitBackgroundAt = session.BackgroundSeconds(VisitStartedAt); // 阶段 9：离开时扣掉这次停留期间进后台的时间
            ResearchLog.Write("region_enter", "entry", revisit ? "revisit" : "first", "source", source ?? "", "visitCount", state.VisitCount.ToString());
            if (practice)
            {
                var p = config.Data.practice;
                if (AppContext.I != null) AppContext.I.SetCurrentLocation(placeId, p.qaLandmarkName, null);
                if (NarrationManager.Instance != null) NarrationManager.Instance.SetNarration(p.name, practiceNarration, p.narrationText);
            }
            else selector.Select(placeId);
            if (AppContext.I != null && AppContext.I.CurrentLocationId == placeId) ResearchLog.Write("material_presented", "landmark", AppContext.I.CurrentLandmarkName);
            else ResearchLog.Write("material_failed", "appContext", AppContext.I != null ? AppContext.I.CurrentLocationId : "");
            Debug.Log("[Research] 进入 " + placeId + "（visit " + VisitId + (revisit ? "，重访" : "") + "）");
            if (Activated != null)
            {
                try { Activated(placeId, VisitId, revisit); }
                catch (Exception e) { Debug.LogException(e); }
            }
            if (NarrationTracker.Instance != null)
            {
                int playbackId = NarrationTracker.Instance.PlayFromStart(revisit ? "revisit" : "activate");
                var flow = ResearchFlow.Instance;
                if (playbackId > 0 && flow != null && flow.resumePrompt != null)
                    flow.resumePrompt.OfferStop(playbackId);
            }
            return true;
        }

        /// <summary>离开当前地点：先让旧操作失效，再停讲解、关面板、清地点。没有地点时什么都不做。</summary>
        public void Leave(string reason)
        {
            if (CurrentPlaceId.Length == 0) return;
            string place = CurrentPlaceId;
            Revision++;
            if (Leaving != null)
            {
                try { Leaving(place, reason); }
                catch (Exception e) { Debug.LogException(e); }
            }
            if (NarrationTracker.Instance != null) NarrationTracker.Instance.Stop(reason);
            if (PanelManager.Instance != null) PanelManager.Instance.CloseCurrentFor("leave");
            if (LandmarkSelector.Instance != null) LandmarkSelector.Instance.Clear();
            if (place == ResearchConfig.PracticePlaceId && AppContext.I != null && AppContext.I.CurrentLocationId == place) AppContext.I.ClearCurrentLocation(null); // 练习点没有识别目标（owner 为 null）
            TargetFoundFeedback.ResetCooldowns();
            double now = ResearchClock.Now;
            double wall = now - VisitStartedAt;
            var session = ResearchSession.Current;
            double active = Math.Max(0, wall - (session != null ? session.BackgroundSeconds(now) - visitBackgroundAt : 0));
            if (session != null)
            {
                var state = session.Places.Get(place);
                state.DwellSeconds += wall;
                state.ActiveSeconds += active;
            }
            long ms = (long)Math.Round(wall * 1000.0);
            long activeMs = (long)Math.Round(active * 1000.0);
            ResearchLog.Write("region_exit", "reason", reason ?? "", "durationMs", ms.ToString(), "activeMs", activeMs.ToString());
            Debug.Log("[Research] 离开 " + place + "（" + reason + "）");
            CurrentPlaceId = "";
            if (Left != null)
            {
                try { Left(place, reason); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }
}
