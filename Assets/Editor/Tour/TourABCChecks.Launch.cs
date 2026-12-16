#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SRTP.Tour.Research;
using SRTP.Tour.UI;
using UnityEditor;
using UnityEngine;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 上线前清理（2026-10-19，用户确认：A1 实验中藏起「服务器」页，A2 失败提示改成游客能懂的话，B1–B3 开始页去掉开发说明）。
    /// 与 TourABCChecks 同一个类（分部）；例程「ABC 上线前清理」在 Register() 末尾注册。
    /// </summary>
    static partial class TourABCChecks
    {
        /// <summary>游客看到的提示里不能出现的技术词。</summary>
        static readonly string[] TechnicalWords = { "Key", "RAGFlow", "qa_config", "HTTP", "热点", "API", "服务器返回", "知识库服务", "chatId" };

        static List<string> TechnicalIn(string text)
        {
            var hits = new List<string>();
            foreach (string w in TechnicalWords) if ((text ?? "").Contains(w)) hits.Add(w);
            return hits;
        }

        static List<string> LaunchCopyRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            // 叮东对话问答（2026-10-25）：失败提示改成叮东自己说的话（规格 §失败提示）
            var expected = new Dictionary<QAPanelController.QaFailureKind, string[]>
            {
                { QAPanelController.QaFailureKind.Timeout, new[] { "哎呀，我想得太久了", "等一下再问我一次吧" } },
                { QAPanelController.QaFailureKind.Network, new[] { "哎呀，我暂时连不上网络", "等一下再问我吧" } },
                { QAPanelController.QaFailureKind.Http, new[] { "哎呀，我刚才走神了", "再问我一次吧" } },
                { QAPanelController.QaFailureKind.EmptyResponse, new[] { "哎呀，我刚才走神了", "再问我一次吧" } },
                { QAPanelController.QaFailureKind.ParseError, new[] { "哎呀，我刚才走神了", "再问我一次吧" } },
                { QAPanelController.QaFailureKind.ServerError, new[] { "哎呀，我刚才走神了", "再问我一次吧" } },
                { QAPanelController.QaFailureKind.Auth, new[] { "我的钥匙好像不对", "请告诉工作人员检查设置" } },
                { QAPanelController.QaFailureKind.Balance, new[] { "我今天说得太多啦", "请告诉工作人员检查账户余额" } },
                { QAPanelController.QaFailureKind.RateLimit, new[] { "问的人太多啦", "稍等几秒再问我吧" } },
                { QAPanelController.QaFailureKind.None, new[] { "哎呀，我刚才走神了", "再问我一次吧" } },
            };
            var shown = new List<string>();
            foreach (var kv in expected)
            {
                string title, message, reason;
                QAPanelView.FailureCopy(kv.Key, 502, out title, out message, out reason);
                if (title != kv.Value[0] || message != kv.Value[1]) problems.Add(kv.Key + "：「" + title + "」「" + message + "」");
                var hits = TechnicalIn(title + message);
                if (hits.Count > 0) problems.Add(kv.Key + " 含技术词 " + string.Join("、", hits.ToArray()));
                shown.Add(title + message);
            }
            lines.Add(Line(problems.Count == 0, "上线前清理：问答失败提示是叮东口吻的游客能懂的话（想得太久 / 连不上网络 / 走神了 / 钥匙不对 / 说得太多 / 问的人太多），不出现 Key、RAGFlow、qa_config、HTTP、热点", problems));

            problems = new List<string>();
            string t, m, d;
            QAPanelView.UnsetCopy("还没有设置 RAGFlow API Key", true, out t, out m, out d);
            if (t != "我现在还不能回答问题" || m != "请告诉工作人员检查设置" || d != "") problems.Add("实验会话里未设置：「" + t + "」「" + m + "」「" + d + "」");
            shown.Add(t + m);
            QAPanelView.UnsetCopy("还没有设置 RAGFlow API Key", false, out t, out m, out d);
            if (t != "我现在还不能回答问题" || m != "请告诉工作人员检查设置" || d != "还没有设置 RAGFlow API Key") problems.Add("普通导览里未设置应在补充说明里给出原因：「" + d + "」"); // 叮东对话问答：对话里没有「服务器」，不再提它
            if (QAPanelView.FailureDetail(true, "1.2.3.4:9380", "连接失败", 2) != "") problems.Add("实验会话里失败的补充说明应为空：" + QAPanelView.FailureDetail(true, "1.2.3.4:9380", "连接失败", 2));
            if (QAPanelView.FailureDetail(false, "1.2.3.4:9380", "连接失败", 2) != "地址 1.2.3.4:9380，连接失败，已尝试 2 次") problems.Add("普通导览里失败的补充说明：" + QAPanelView.FailureDetail(false, "1.2.3.4:9380", "连接失败", 2));
            if (QAPanelView.RetryNote(true, 1, 1, "请求超时") != "") problems.Add("实验会话里重试说明应为空");
            if (QAPanelView.RetryNote(false, 1, 1, "请求超时") != "第 1 次请求超时，马上自动重试") problems.Add("普通导览重试说明：" + QAPanelView.RetryNote(false, 1, 1, "请求超时"));
            if (QAPanelView.RetryNote(false, 1, 2, "连接失败") != "第 1 次连接失败，正在自动重试（第 2 次）") problems.Add("普通导览重试说明：" + QAPanelView.RetryNote(false, 1, 2, "连接失败"));
            lines.Add(Line(problems.Count == 0, "上线前清理：实验会话里问答的未设置 / 失败 / 重试都不显示地址、原因等技术细节；普通导览里照旧给出原因，方便现场排查", problems));

            problems = new List<string>();
            var ready = new FollowupStatus { State = FollowupState.Ready };
            string plain = ResearchStartPanel.StatusLines(false, ready, new string[0], "");
            if (plain != "追问助手：就绪") problems.Add("一切正常时状态只应是「追问助手：就绪」：" + plain.Replace("\n", " / "));
            string busy = ResearchStartPanel.StatusLines(false, ready, new[] { "P802" }, "磁盘满");
            if (!busy.Contains("上次 P802 未正常结束，已记中断") || !busy.Contains("上次记录写入失败：磁盘满")) problems.Add("中断和写入失败的提醒要保留：" + busy.Replace("\n", " / "));
            if (!ResearchStartPanel.StatusLines(true, ready, new string[0], "").Contains("找不到研究配置")) problems.Add("找不到研究配置的提醒要保留");
            foreach (string w in new[] { "草稿", "待审核", "话题", "本机已有", "C 组生成追问用", "research/" })
                if (busy.Contains(w) || plain.Contains(w)) problems.Add("开始页状态里还有「" + w + "」");
            if (ApplyResearchUI.StartFooterText != "结束参观：在「设置」里点「结束参观」，要再确认一次") problems.Add("开始页底部：" + ApplyResearchUI.StartFooterText);
            lines.Add(Line(problems.Count == 0, "上线前清理：开始页去掉导出命令、草稿提示、「C 组生成追问用」和「本机已有 N 个会话」，保留追问助手、中断、写入失败的提醒", problems));

            problems = new List<string>();
            var missing = MissingGlyphs(shown.Concat(new[] { busy, ApplyResearchUI.StartFooterText }));
            if (missing.Count > 0) problems.Add("Full 字体缺字：" + string.Join("", missing.ToArray()));
            lines.Add(Line(problems.Count == 0, "上线前清理：新文字都在 Full 字体里", problems));
            return lines;
        }

        static IEnumerator RunLaunchCleanup(List<string> report)
        {
            ResearchTestKit.ResetAll();
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            var flow = ResearchFlow.Instance;
            if (view == null || view.serverButton == null || flow == null || flow.startPanel == null)
            {
                report.Add(Line(false, "上线前清理", new[] { "缺少问答面板 / 「服务器」按钮 / 开始页" }));
                yield break;
            }
            var problems = new List<string>();
            // 叮东对话问答（2026-10-25）：问答成了和叮东对话，没有会话、A / B / C 会话、普通导览里都没有「服务器」（点了也不打开）
            foreach (var mode in new TourMode?[] { null, TourMode.C, TourMode.Demo })
            {
                string name = mode == null ? "没有会话时" : mode == TourMode.C ? "C 组会话里" : "普通导览里";
                if (mode != null)
                {
                    flow.StartSession(mode.Value, mode == TourMode.C ? "P003" : "");
                    yield return TourEditorRegression.Frames(2);
                    PanelManager.Instance.CloseCurrent(); // 新手引导
                    yield return TourEditorRegression.Seconds(0.4);
                }
                PanelManager.Instance.Open(PanelManager.QaId);
                yield return TourEditorRegression.Seconds(0.4);
                if (view.serverButton.gameObject.activeInHierarchy) problems.Add(name + "「服务器」还显示着");
                if (view.ServerViewOpen || view.EditorOpen) problems.Add(name + "服务器信息 / 改地址开着");
                view.OnServerClicked();
                yield return TourEditorRegression.Frames(2);
                if (view.ServerViewOpen) problems.Add(name + "点「服务器」不该打开服务器信息");
                if (mode == TourMode.C)
                {
                    // 没选地点时叮东从画面外走进来：等他到位再截图
                    for (int i = 0; i < 600 && ChatModeView.Instance != null && !ChatModeView.Instance.Ready; i++) yield return TourEditorRegression.Frames(1);
                    yield return TourEditorRegression.Seconds(0.2); // 按钮颜色淡入（约 0.1 s）
                    if (!view.voiceButton.interactable) problems.Add("C 组会话里叮东到位后「点我说话」不可点");
                    TourEditorRegression.PanelShot("700_上线前_C组问答面板");
                }
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Seconds(0.4);
                if (AvatarPresenter.Instance != null) AvatarPresenter.Instance.FinishChatNow();
                if (mode != null)
                {
                    flow.EndSession("test");
                    yield return TourEditorRegression.Frames(2);
                }
            }
            report.Add(Line(problems.Count == 0, "上线前清理：问答（和叮东对话）里没有「服务器」，点了也不打开（叮东对话问答起没有会话、A / B / C、普通导览都一样）", problems));

            // 开始页：底部和状态条里没有开发说明
            problems = new List<string>();
            flow.ShowStartPage();
            yield return TourEditorRegression.Frames(3);
            var panel = flow.startPanel;
            var footer = panel.transform.Find("StartFooter");
            var footerText = footer != null ? footer.GetComponent<TMPro.TextMeshProUGUI>() : null;
            if (footerText == null || footerText.text != ApplyResearchUI.StartFooterText) problems.Add("开始页底部：" + (footerText != null ? footerText.text : "没有 StartFooter"));
            string status = panel.statusText != null ? panel.statusText.text : "";
            foreach (string w in new[] { "草稿", "待审核", "话题", "本机已有", "C 组生成追问用", "adb", "research/" })
                if (status.Contains(w) || (footerText != null && footerText.text.Contains(w))) problems.Add("开始页还有「" + w + "」");
            TourEditorRegression.PanelShot("701_上线前_开始页");
            report.Add(Line(problems.Count == 0, "上线前清理：开始页底部只剩「结束参观」的说明，状态条没有草稿、本机会话数、导出命令", problems));
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }
    }
}
#endif
