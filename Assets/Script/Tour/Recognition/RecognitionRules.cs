using System.Collections.Generic;

namespace SRTP.Tour.Recognition
{
    /// <summary>
    /// 识别流程的规则（方案 §4、§8），纯 C#，时间都由调用方传入（回归检查用假时钟）：
    /// 运行条件、头稳抓拍、请求间隔、一轮最多 2 个请求、最近 3 次里 2 次同一地标确认、结果过期、连续出错暂停、停用、拿不到帧。
    /// 2026-10-24 用户决定：去掉「刚离开的地标 30 s 内不自动再进」（游客可能马上又想回来看）和每会话 120 次额度（Key 余额充足，网络允许就一直识别）；
    /// 两轮之间的最小间隔 1.5 → 0.5 s。
    /// 识别提速（2026-10-24）：头稳 0.8 → 0.5 s；控制器每轮抓两帧同时发（一轮的请求都返回后才开始下一轮），
    /// 确认从「连续 2 次」改为「最近 3 次结果里 2 次同一地标」（unknown 占一票、不清零；出错不算票）。
    /// StatusKey：off（卡片没显示 / 后台 / 练习）、unavailable（无 Key、关闭、停用、暂停）、recovering（相机没帧、正在重开）、requesting、unknown（刚返回 unknown）、waiting。
    /// 相机恢复（2026-10-31，头显实验中发现）：头显待机 / 进后台再回来后，相机有时一直不出帧；以前连续 30 s 没帧就本会话停用（camera_unavailable），
    /// 卡片一直显示「自动识别暂不可用」，只有重开软件才好。现在不再停用：连续 CameraRestartSeconds 没帧就请控制器重开相机，
    /// 之后每 CameraRestartIntervalSeconds 再重开一次，直到重新拿到帧；期间照常要帧、手动选择一直可用。
    /// </summary>
    public sealed class RecognitionRules
    {
        public const float StableSpeedDeg = 15f;
        public const double StableSeconds = 0.5, MinIntervalSeconds = 0.5, TimeoutSeconds = 8, CandidateTtlSeconds = 10;
        public const int ErrorStreakLimit = 3;
        public const double ErrorPauseSeconds = 60;
        public const double NoFrameSkipSeconds = 5, MaxFrameAgeSeconds = 1;
        /// <summary>连续这么久拿不到帧就重开相机；之后每隔 CameraRestartIntervalSeconds 再重开，直到拿到帧（2026-10-31）。</summary>
        public const double CameraRestartSeconds = 5, CameraRestartIntervalSeconds = 20;
        const double Epsilon = 1e-9;

        bool cardShowing, foreground, practice, keyPresent, enabled;
        double now;
        double stableSince = -1;
        double lastRequestStart = double.NegativeInfinity;
        int inFlightCount;
        bool lastUnknown;
        /// <summary>最近的结果票（地标 ID，unknown / 屏蔽为 null；时刻），最多 VoteWindow 张，超过 CandidateTtlSeconds 的作废。</summary>
        readonly List<KeyValuePair<string, double>> votes = new List<KeyValuePair<string, double>>();
        public const int VoteWindow = 3, VotesToConfirm = 2;
        int errorStreak;
        double pausedUntil = double.NegativeInfinity;
        double noFrameSince = -1;
        double lastCameraRestart = double.NegativeInfinity;

        public int CallsUsed { get; private set; }
        /// <summary>本会话停用的原因（auth / balance；10-24 起没有额度上限；10-31 起拿不到帧不再停用，改为重开相机）；未停用为 null。</summary>
        public string DisabledReason { get; private set; }
        /// <summary>当前候选的地标：票里最近的一个地标（测试与日志用）；没有时为 null。</summary>
        public string Candidate
        {
            get
            {
                for (int i = votes.Count - 1; i >= 0; i--) if (votes[i].Key != null) return votes[i].Key;
                return null;
            }
        }
        public bool InFlight { get { return inFlightCount > 0; } }
        /// <summary>本会话请控制器重开相机的次数。</summary>
        public int CameraRestarts { get; private set; }
        /// <summary>连续 CameraRestartSeconds 以上拿不到帧（拿到帧、卡片消失、进后台都清零）。</summary>
        public bool CameraStalled { get { return noFrameSince >= 0 && now - noFrameSince >= CameraRestartSeconds - Epsilon; } }

        bool Running { get { return cardShowing && foreground && !practice; } }
        bool Paused { get { return now < pausedUntil; } }

        public bool Active { get { return Running && keyPresent && enabled && DisabledReason == null && !Paused; } }

        public string StatusKey
        {
            get
            {
                if (!Running) return "off";
                if (!keyPresent || !enabled || DisabledReason != null || Paused) return "unavailable";
                if (InFlight) return "requesting";
                if (CameraStalled) return "recovering";
                return lastUnknown ? "unknown" : "waiting";
            }
        }

        /// <summary>研究日志 recog_state 的 state：on / off / paused / disabled / recovering（相机没帧、正在重开）。</summary>
        public string StateKey
        {
            get
            {
                if (!Running) return "off";
                if (!keyPresent || !enabled || DisabledReason != null) return "disabled";
                if (Paused) return "paused";
                return CameraStalled ? "recovering" : "on";
            }
        }

        /// <summary>recog_state 的 reason。</summary>
        public string StateReason
        {
            get
            {
                if (!cardShowing) return "card_hidden";
                if (!foreground) return "background";
                if (practice) return "practice";
                if (!keyPresent || !enabled) return "disabled_config";
                if (DisabledReason != null) return DisabledReason;
                if (Paused) return "error_streak";
                return CameraStalled ? "no_frame" : "";
            }
        }

        public void SetConditions(bool cardShowing, bool foreground, bool practice, bool keyPresent, bool enabled, double now)
        {
            bool wasActive = Active;
            this.cardShowing = cardShowing;
            this.foreground = foreground;
            this.practice = practice;
            this.keyPresent = keyPresent;
            this.enabled = enabled;
            this.now = now;
            if (!Running) ResetCycle();
            else if (!wasActive && Active) stableSince = -1;
        }

        /// <summary>作废在途请求、清零候选与头稳计时、没帧计时（卡片消失、后台、会话结束）。重开相机的间隔不清零，免得反复显隐卡片时一直重开。</summary>
        void ResetCycle()
        {
            inFlightCount = 0;
            votes.Clear();
            lastUnknown = false;
            stableSince = -1;
            noFrameSince = -1;
        }

        public bool ShouldCapture(double now, float headSpeedDeg)
        {
            this.now = now;
            if (!Active || InFlight) { stableSince = -1; return false; }
            if (headSpeedDeg >= StableSpeedDeg) { stableSince = -1; return false; }
            if (stableSince < 0) stableSince = now;
            return now - stableSince >= StableSeconds - Epsilon && now - lastRequestStart >= MinIntervalSeconds - Epsilon;
        }

        public void OnRequestStarted(double now)
        {
            this.now = now;
            inFlightCount++;
            lastRequestStart = now;
            CallsUsed++;
            stableSince = -1;
            noFrameSince = -1;
        }

        /// <summary>在途请求被调用方作废（地点、会话变化）：不算结果，票清零。</summary>
        public void OnAbort()
        {
            inFlightCount = 0;
            votes.Clear();
            stableSince = -1;
        }

        /// <summary>请求返回：确认了地标时返回其 ID，否则 null。没有在途请求时（已作废）忽略。</summary>
        public string OnResult(double now, RecogResult r)
        {
            this.now = now;
            if (inFlightCount <= 0 || r == null) return null;
            inFlightCount--;
            stableSince = -1;
            votes.RemoveAll(v => now - v.Value > CandidateTtlSeconds + Epsilon);
            if (r.Status == "error")
            {
                if (r.Code == "auth" || r.Code == "balance") { DisabledReason = r.Code; return null; }
                if (++errorStreak >= ErrorStreakLimit)
                {
                    errorStreak = 0;
                    pausedUntil = now + ErrorPauseSeconds;
                }
                return null;
            }
            errorStreak = 0;
            bool unknown = r.Status != "ok";
            lastUnknown = unknown;
            votes.Add(new KeyValuePair<string, double>(unknown ? null : r.LandmarkId, now));
            while (votes.Count > VoteWindow) votes.RemoveAt(0);
            if (unknown) return null;
            int same = 0;
            foreach (var v in votes) if (v.Key == r.LandmarkId) same++;
            if (same < VotesToConfirm) return null;
            votes.Clear();
            return r.LandmarkId;
        }

        /// <summary>5 s 内拿不到新帧或帧太旧：跳过本次，开始（或继续）没帧计时；不会停用（2026-10-31）。</summary>
        public void OnNoFrame(double now)
        {
            this.now = now;
            stableSince = -1;
            lastRequestStart = now;
            if (noFrameSince < 0) noFrameSince = now;
        }

        /// <summary>
        /// 该不该重开相机：识别在运行、连续 CameraRestartSeconds 没帧、离上次重开已过 CameraRestartIntervalSeconds 时返回 true（并记一次）。
        /// 两次重开之间至少隔 CameraRestartIntervalSeconds，给新相机留出启动时间；状态一直是 recovering，直到拿到帧。
        /// </summary>
        public bool ShouldRestartCamera(double now)
        {
            this.now = now;
            if (!Active || !CameraStalled || now - lastCameraRestart < CameraRestartIntervalSeconds - Epsilon) return false;
            lastCameraRestart = now;
            CameraRestarts++;
            return true;
        }
    }
}
