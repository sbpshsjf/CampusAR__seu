#if UNITY_EDITOR
using SRTP.Tour.Research;
using SRTP.Tour.UI;

namespace SRTP.Tour.Editor
{
    /// <summary>A/C 实验检查的公共复位：结束会话、关掉开始页和面板、换回真时钟、日志写到测试目录。各任务的例程开头和结尾调用 ResetAll()。</summary>
    static class ResearchTestKit
    {
        /// <summary>回归检查写研究日志和会话存档的目录（工程的 Library 下，不进 Assets、不进安装包）。</summary>
        public const string TestLogRoot = "Library/TourResearchTest";

        static bool? savedSuppressPopups;

        /// <summary>
        /// 研究例程开始时调用：回归第一阶段把 TourProgress.SuppressPopups 设为 true（旧检查的画面不弹提示），它也会压住地点选择卡；
        /// 研究例程要用选择卡，先关掉，ResetAll 时还原。
        /// </summary>
        public static void AllowPopups()
        {
            if (savedSuppressPopups == null) savedSuppressPopups = TourProgress.SuppressPopups;
            TourProgress.SuppressPopups = false;
        }

        /// <summary>
        /// B 组详情资料卡（2026-10-28）：开一个「有问答、没有提问支持」的会话（C 组 + 不实例化 SupportController），
        /// 代替测问答本身的旧检查里原来的 B 组（B 组已没有问答）。ResetAll 时还原。
        /// </summary>
        public static bool StartQaSession(string participantCode, SessionOptions options = null)
        {
            ResearchFlow.SupportDisabledForTests = true;
            return ResearchFlow.Instance.StartSession(TourMode.C, participantCode, options ?? new SessionOptions());
        }

        /// <summary>同上，练习会话（StartPractice 按 C 组）。</summary>
        public static bool StartQaPractice(string participantCode, bool extraConsent = false)
        {
            ResearchFlow.SupportDisabledForTests = true;
            return ResearchFlow.Instance.StartPractice(TourMode.C, participantCode, extraConsent);
        }

        public static void ResetAll()
        {
            if (savedSuppressPopups != null)
            {
                TourProgress.SuppressPopups = savedSuppressPopups.Value;
                savedSuppressPopups = null;
            }
            ResearchLog.RootOverride = TestLogRoot;
            AssistantSnapshot.OfflineForTests = true; // 任务 9：回归里不去查队友服务器上的助手配置
            // 阶段 7：开始页不去查真的问答服务器，直接当作在线（RunStartGuard 自己换成本机的测试服务器）；分组表用资源里的正式表。
            ResearchStartPanel.ServerStatusForTests = new QaServerStatus { State = QaServerState.Online, Host = "回归测试", Detail = "不联网" };
            ResearchStartPanel.FollowupStatusForTests = new FollowupStatus { State = FollowupState.Ready }; // A/B/C：开始页不去查追问助手
            ResearchAllocation.TestOverride = null;
            FollowupKnowledge.OverrideForTests = null; // DeepSeek 追问：知识库用正式文件
            FollowupClient.BackendForTests = null; // DeepSeek 追问：后端按 qa_config.json
            FollowupClient.DeepseekKeyForTests = ""; // 终审 1：回归里默认没有 DeepSeek Key（电脑上录了真 Key 也不联网）；用假 DeepSeek 的例程在 UseFakeDeepseek 里放开
            ResearchClock.Current = new StopwatchClock();
            if (PanelManager.Instance != null) PanelManager.Instance.CloseCurrent();
            if (AvatarPresenter.Instance != null) AvatarPresenter.Instance.FinishChatNow(); // 叮东对话问答：关掉对话后叮东立刻回位，不等挥手走回
            // 排在前面的检查可能让问答停在发送中 / 回答 / 失败：取消并回到空闲（任务 11、D2 的做法）。
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            if (qa != null) qa.Cancel("test_reset");
            // 模拟杀进程（RunInterrupted）后没有走 EndSession：地标、讲解还在，先离开，免得留给下一个例程。
            if (RegionController.Instance != null) RegionController.Instance.Leave("test_reset");
            if (ResearchFlow.Instance != null) ResearchFlow.Instance.SimulatePause(false); // 任务 13：上一个例程可能停在「后台」
            ResearchFlow.UseLegacyForTests();
            ResearchFlow.SupportDisabledForTests = false; // B 组详情资料卡：StartQaSession 关掉的提问支持还原
            ResearchFlow.ResetPracticeForTests(); // A/B/C：「本次运行练过」只在内存里，每个例程从头开始
            ActivityLogger.AutoSample = true; // 数据采集：检查里可能关掉了自动取头部样本
        }
    }
}
#endif
