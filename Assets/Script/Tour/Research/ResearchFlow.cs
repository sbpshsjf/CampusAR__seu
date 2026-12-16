using System.IO;
using SRTP.Tour.UI;
using UnityEngine;

namespace SRTP.Tour.Research
{
    /// <summary>
    /// A/C 实验的会话流程（2026-10-16）：App 启动后先进开始页（研究人员输入编号、选 A / C，或进普通导览），
    /// 开始后锁定条件、每位参与者打开一次新手引导、集章换成本会话自己的文件；「设置」→「结束参观」回到开始页。
    /// 挂在场景根物体 TourResearch 上（ApplyResearchUI 建）。
    /// 编辑器回归的旧检查在没有会话的状态下跑：TourEditorRegression 进 Play Mode 时调用 UseLegacyForTests()。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ResearchFlow : MonoBehaviour
    {
        public static ResearchFlow Instance { get; private set; }

        public ResearchStartPanel startPanel;
        [Tooltip("开始页显示时隐藏的物体：顶部状态条、底部导航、提示栏")]
        public GameObject[] hideWhileStartPage = new GameObject[0];
        [Tooltip("「继续讲解」提示条（停止时收起）")]
        public NarrationResumePrompt resumePrompt;

        /// <summary>编辑器回归设置：不弹开始页，没有会话（旧检查按 v22b 的行为跑）。</summary>
        public static bool LegacyForTests { get; private set; }

        public bool StartPageShowing { get { return startPanel != null && startPanel.gameObject.activeSelf; } }

        /// <summary>地点选择卡能不能出现：开始页显示时不能。</summary>
        public static bool PickerAllowed { get { return Instance == null || !Instance.StartPageShowing; } }

        void Awake()
        {
            if (Instance != null && Instance != this) Debug.LogWarning("[Research] 场景里有多个 ResearchFlow，使用最后一个。");
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnEnable()
        {
            ResearchSession.Started += OnSessionStarted;
            ResearchSession.Ended += OnSessionEnded;
        }

        void OnDisable()
        {
            ResearchSession.Started -= OnSessionStarted;
            ResearchSession.Ended -= OnSessionEnded;
        }

        /// <summary>C 组会话才有提问支持（SupportController；A、B 组和普通导览不实例化、不订阅）。A、B 组导航栏不显示「问答」。</summary>
        void OnSessionStarted(ResearchSession session)
        {
            PanelManager.NavFilter = NavFilterFor(session);
            if (session.Condition == TourMode.C && !SupportDisabledForTests && GetComponent<SupportController>() == null) gameObject.AddComponent<SupportController>();
        }

        /// <summary>
        /// 会话的导航栏过滤：A、B 组隐藏「问答」（B 组 2026-10-28 起）；其他组不过滤（null）。练习会话只留「讲解」「设置」（A、B）或「讲解」「问答」「设置」（C）；
        /// 地标互动展品（2026-10-19）：练习里也没有「互动」，三组正式会话都有。
        /// 过滤也管面板能不能打开，所以写成「要隐藏哪些」：新手引导、完成总结这类不在导航栏上的面板不受影响。
        /// </summary>
        public static System.Func<string, bool> NavFilterFor(ResearchSession session)
        {
            if (session == null) return null;
            if (session.IsPractice)
            {
                bool qa = session.Condition == TourMode.C;
                return id => id != PanelManager.DetailId && id != PanelManager.QuizId && id != PanelManager.MediaId && id != PanelManager.ProgressId && id != PanelManager.ExhibitId && (qa || id != PanelManager.QaId);
            }
            if (session.Condition == TourMode.A || session.Condition == TourMode.B) return id => id != PanelManager.QaId;
            return null;
        }

        // ------------------------------------------------------------ 练习（A/B/C 2026-10-17，方案 §5）

        public const string PracticePlaceId = ResearchConfig.PracticePlaceId;

        /// <summary>本次运行里练过的参与者编号（App 重启清空）。练过的人开正式会话时不再打开新手引导，session_start 记 practiceDone。</summary>
        static readonly System.Collections.Generic.HashSet<string> practiced = new System.Collections.Generic.HashSet<string>(System.StringComparer.Ordinal);
        Coroutine practiceRoutine;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            practiced.Clear();
            SupportDisabledForTests = false;
        }

        /// <summary>
        /// 回归检查（B 组详情资料卡，2026-10-28）：为 true 时 C 组会话不实例化 SupportController，即「有问答、没有提问支持」——
        /// B 组去掉问答以前的 B 组。测问答本身（带上下文、本轮结束、已呈现、朗读）的旧检查用它代替原来的 B 组。
        /// </summary>
        public static bool SupportDisabledForTests;

        public static bool PracticedThisRun(string participantCode)
        {
            return !string.IsNullOrEmpty(participantCode) && practiced.Contains(participantCode);
        }

        /// <summary>回归检查：清掉「本次运行练过」的记录（每个例程从头开始）。</summary>
        public static void ResetPracticeForTests()
        {
            practiced.Clear();
        }

        /// <summary>
        /// 开始练习（开始页「开始练习」）：练习会话（日志写到 research/practice/，集章用练习目录里的空文件），按组打开新手引导；
        /// 新手引导关上后自动进入练习点、从头播练习讲解（引导开着时就播会被错过）。已有会话或条件不是 A/B/C 时返回 false。
        /// </summary>
        public bool StartPractice(TourMode condition, string participantCode, bool extraConsent)
        {
            if (condition != TourMode.A && condition != TourMode.B && condition != TourMode.C) return false;
            if (!StartSession(condition, participantCode, new SessionOptions { Practice = true, ExtraConsent = extraConsent })) return false;
            practiced.Add(participantCode ?? "");
            if (practiceRoutine != null) StopCoroutine(practiceRoutine);
            practiceRoutine = StartCoroutine(EnterPracticeWhenFree(ResearchSession.Current));
            return true;
        }

        System.Collections.IEnumerator EnterPracticeWhenFree(ResearchSession session)
        {
            while (ResearchSession.Current == session && session.Running && PanelManager.Instance != null && PanelManager.Instance.CurrentId != "") yield return null;
            practiceRoutine = null;
            if (ResearchSession.Current != session || !session.Running || RegionController.Instance == null) yield break;
            if (RegionController.Instance.CurrentPlaceId.Length == 0) RegionController.Instance.Activate(PracticePlaceId, "practice_start");
        }

        void OnSessionEnded(ResearchSession session)
        {
            PanelManager.NavFilter = null;
            var support = GetComponent<SupportController>();
            if (support == null) return;
            support.enabled = false; // 当帧 Instance 就变成 null
            Destroy(support);
        }

        /// <summary>上次启动没正常结束、这次启动时补记为中断的会话（参与者编号），开始页显示。</summary>
        public readonly System.Collections.Generic.List<string> InterruptedParticipants = new System.Collections.Generic.List<string>();

        void Start()
        {
            MarkInterruptedSessions();
            if (LegacyForTests) HideStartPage();
            else ShowStartPage();
        }

        /// <summary>启动时调用：上次没有正常结束的会话补一行 session_interrupted（Guide 5.7）。返回这些 sessionId。</summary>
        public System.Collections.Generic.List<string> MarkInterruptedSessions()
        {
            var participants = new System.Collections.Generic.List<string>();
            var marked = ResearchLog.MarkInterrupted(participants);
            foreach (string p in participants)
                if (!InterruptedParticipants.Contains(p)) InterruptedParticipants.Add(p);
            return marked;
        }

        /// <summary>显示开始页：关掉面板，隐藏状态条、导航栏和提示栏。</summary>
        public void ShowStartPage()
        {
            ShowStartPage(null);
        }

        /// <summary>显示开始页，编号框里保留 keepDigits（练习结束回到开始页时用）。</summary>
        public void ShowStartPage(string keepDigits)
        {
            if (PanelManager.Instance != null) PanelManager.Instance.CloseCurrent();
            foreach (var go in hideWhileStartPage)
                if (go != null && go.activeSelf) go.SetActive(false);
            if (startPanel != null) startPanel.Show(keepDigits);
        }

        void HideStartPage()
        {
            if (startPanel != null && startPanel.gameObject.activeSelf) startPanel.gameObject.SetActive(false);
            foreach (var go in hideWhileStartPage)
                if (go != null && !go.activeSelf) go.SetActive(true);
        }

        /// <summary>
        /// 开始一次参观。A、C 记研究日志，普通导览（Demo）不记。已有会话时返回 false。
        /// 设置恢复默认（用户 2026-10-16 确认 Q2）；集章换成本会话的空文件；打开一次新手引导。
        /// startFields 原样写进 session_start（开始页写分组和服务器状态）。
        /// </summary>
        public bool StartSession(TourMode mode, string participantCode, params string[] startFields)
        {
            return StartSession(mode, participantCode, new SessionOptions(), startFields);
        }

        /// <summary>开始一次参观（A/B/C）：options 给出练习、额外内容保存同意。</summary>
        public bool StartSession(TourMode mode, string participantCode, SessionOptions options, params string[] startFields)
        {
            if (ResearchSession.Current != null || mode == TourMode.None) return false;
            LegacyForTests = false;
            options = options ?? new SessionOptions();
            bool practicedBefore = !options.Practice && PracticedThisRun(participantCode);
            if (!options.Practice && mode != TourMode.Demo)
            {
                // 正式会话记有没有在本次运行里练过（没练过不阻止开始）
                var fields = new System.Collections.Generic.List<string>(startFields ?? new string[0]) { "practiceDone", practicedBefore ? "true" : "false" };
                startFields = fields.ToArray();
            }
            var session = ResearchSession.Start(mode, participantCode, options, startFields);
            TourSettings.ResetToDefaults();
            if (TourProgress.Instance != null)
            {
                string dir = mode == TourMode.Demo ? Path.Combine(ResearchLog.Root, "demo") : ResearchLog.SessionDirectory(session); // 练习：research/practice/<sessionId>
                TourProgress.Instance.SwitchFile(Path.Combine(dir, TourProgress.FileName), true);
            }
            HideStartPage();
            if (TourProgress.Instance != null && !practicedBefore) TourProgress.Instance.OpenOnboardingNow(); // 练过的人正式参观时不再看新手引导
            return true;
        }

        /// <summary>结束参观：关面板、结束会话、集章换回默认文件、回到开始页。没有会话时只回开始页。</summary>
        public void EndSession(string reason)
        {
            if (PanelManager.Instance != null) PanelManager.Instance.CloseCurrent();
            var session = ResearchSession.Current;
            // 练习结束回到开始页时保留编号（接着点「开始参观」）；同意照常复位
            string keep = session != null && session.IsPractice && session.ParticipantCode.StartsWith("P") ? session.ParticipantCode.Substring(1) : null;
            if (practiceRoutine != null) { StopCoroutine(practiceRoutine); practiceRoutine = null; }
            if (session != null) session.End(reason);
            if (TourProgress.Instance != null) TourProgress.Instance.SwitchFile(null, false);
            ShowStartPage(keep);
        }

        /// <summary>
        /// 状态条「停止」（两组相同）：停讲解、取消在途的问答、停朗读、收起续播提示条（邀请卡和待检查在 C 组调度器里一并取消）；
        /// 不清地点、本站历史和控制状态，已经显示的回答保留。
        /// </summary>
        public void OnStopClicked()
        {
            if (!ResearchSession.TourRulesActive) return;
            ResearchLog.Write("user_stop");
            if (NarrationTracker.Instance != null) NarrationTracker.Instance.Stop("user_stop");
            var shared = SharedQaService.Instance;
            if (shared != null)
            {
                shared.SuppressRound("user_stop"); // 这一轮作废，之后关面板也不算本轮结束
                shared.CancelActive("user_stop");
                if (shared.speech != null) shared.speech.Stop("停止");
            }
            if (SupportController.Instance != null) SupportController.Instance.CancelAll(SupportRules.Stopped); // C 组：卡片和准备
            var prompt = resumePrompt != null ? resumePrompt : FindObjectOfType<NarrationResumePrompt>();
            if (prompt != null) prompt.Cancel();
        }

        bool backgrounded;

        void OnApplicationPause(bool paused)
        {
            SimulatePause(paused);
        }

        /// <summary>
        /// 进后台 / 回前台（D09，两组相同；编辑器回归直接调用这里）。进后台：撤销邀请卡（app_paused，已计次数不退）、取消待检查、
        /// 讲解在播就暂停、当前回答不能再算正常完成、记 app_background（立即刷盘）。回前台：记 app_foreground；不邀请、不伪造自然结束、
        /// 不自动续播；讲解是被后台暂停的就给续播提示条（有面板开着时等面板关上）。朗读由 QAAnswerSpeech 自己在暂停时停。
        /// </summary>
        public void SimulatePause(bool paused)
        {
            if (paused == backgrounded) return;
            backgrounded = paused;
            var current = ResearchSession.Current;
            if (current != null && current.Running) current.SetBackground(paused, ResearchClock.Now); // 阶段 9：有效时长扣掉进后台的时间
            SupportController.SetAppPaused(paused);
            if (!ResearchSession.TourRulesActive) return;
            var tracker = NarrationTracker.Instance;
            if (paused)
            {
                bool narrationPaused = tracker != null && tracker.State == NarrationTracker.StatePlaying && tracker.PauseFor(NarrationPauseCoordinator.PausedByApp);
                string request = SharedQaService.Instance != null ? SharedQaService.Instance.MarkInterrupted() : "";
                ResearchLog.Write("app_background", "narrationPaused", narrationPaused ? "true" : "false", "interruptedRequestId", request);
            }
            else
            {
                ResearchLog.Write("app_foreground");
                if (tracker != null && tracker.State == NarrationTracker.StatePaused && tracker.PausedBy == NarrationPauseCoordinator.PausedByApp)
                {
                    var coordinator = GetComponent<NarrationPauseCoordinator>();
                    if (coordinator != null) coordinator.OfferIfPaused();
                }
            }
        }

        /// <summary>状态条「离开当前地点」（两组相同）。</summary>
        public void OnLeaveClicked()
        {
            if (ResearchSession.TourRulesActive && RegionController.Instance != null) RegionController.Instance.Leave("user_leave");
        }

        /// <summary>编辑器回归：结束会话、关掉开始页，按 v22b 的行为跑旧检查。</summary>
        public static void UseLegacyForTests()
        {
            LegacyForTests = true;
            var session = ResearchSession.Current;
            if (session != null) session.End("legacy_for_tests");
            if (TourProgress.Instance != null && TourProgress.FilePathOverride != null) TourProgress.Instance.SwitchFile(null, false);
            if (Instance != null) Instance.HideStartPage();
        }
    }
}
