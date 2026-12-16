#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SRTP.Tour.Research;
using SRTP.Tour.UI;
using UnityEngine;
using UnityEngine.Networking;

namespace SRTP.Tour.Editor
{
    /// <summary>叮东对话问答 · 任务 5：DeepSeek 问答带本站历史、qa_answer_returned 的新字段、开始页查 DeepSeek。</summary>
    static partial class TourChatModeChecks
    {
        static string StartGuardDeepseek()
        {
            var problems = new List<string>();
            var ds = QAPanelController.QaProtocol.Deepseek;
            if (StartGuard.UnsetReason(ds, "https://api.deepseek.com", "sk-1") != null) problems.Add("设置齐全时应去检查");
            if (StartGuard.UnsetReason(ds, "", "sk-1") != "地址为空或写错") problems.Add("地址为空：" + StartGuard.UnsetReason(ds, "", "sk-1"));
            if (StartGuard.UnsetReason(ds, "https://api.deepseek.com", "") != "没有 DeepSeek API Key") problems.Add("没有 Key：" + StartGuard.UnsetReason(ds, "https://api.deepseek.com", ""));
            var ok = StartGuard.ClassifyQaDeepseek(UnityWebRequest.Result.Success, 200, "{\"is_available\":true,\"balance_infos\":[]}", "DeepSeek");
            if (ok.State != QaServerState.Online || ok.Host != "DeepSeek") problems.Add("可用应在线：" + ok.State);
            var low = StartGuard.ClassifyQaDeepseek(UnityWebRequest.Result.Success, 200, "{\"is_available\":false}", "DeepSeek");
            if (low.State != QaServerState.Offline || low.Detail != "余额不足") problems.Add("不可用应离线「余额不足」：" + low.State + " " + low.Detail);
            var p402 = StartGuard.ClassifyQaDeepseek(UnityWebRequest.Result.ProtocolError, 402, "", "DeepSeek");
            if (p402.State != QaServerState.Offline || p402.Detail != "余额不足") problems.Add("402：" + p402.Detail);
            var bad = StartGuard.ClassifyQaDeepseek(UnityWebRequest.Result.ProtocolError, 401, "", "DeepSeek");
            if (bad.State != QaServerState.Offline || bad.Detail != "Key 无效") problems.Add("401：" + bad.Detail);
            var net = StartGuard.ClassifyQaDeepseek(UnityWebRequest.Result.ConnectionError, 0, "", "DeepSeek");
            if (net.State != QaServerState.Offline || net.Detail != "连不上") problems.Add("连不上：" + net.Detail);
            return Line(problems.Count == 0, "开始页：DeepSeek 问答的未设置原因和余额检查结果（在线 / 余额不足 / Key 无效 / 连不上）", problems);
        }

        static IEnumerator RunResearch(List<string> report)
        {
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            bool mock = qa.useMockResponse;
            qa.useMockResponse = false;
            var server = new TourABCChecks.FakeRagflowServer();
            try
            {
                // 1. B 组问 2 句：第 2 句带第 1 轮；qa_answer_returned 的新字段
                var problems = new List<string>();
                WriteConfig(FakeQaConfig(server, ",\n  \"timeoutSeconds\": 10,\n  \"retryCount\": 0"));
                int mark = ResearchLog.Mark;
                ResearchTestKit.StartQaSession("P002"); // B 组详情资料卡（2026-10-28）：B 组已没有问答，改用「C 组 + 不开提问支持」
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Frames(3);
                RegionController.Instance.Activate("seu_dlt_01", "test");
                yield return TourEditorRegression.Frames(2);
                PanelManager.Instance.Open(PanelManager.QaId);
                yield return TourEditorRegression.Seconds(0.4);
                for (int k = 1; k <= 2; k++)
                {
                    qa.questionInput.text = "测试问题 " + k;
                    qa.SendQuestion();
                    for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
                    yield return TourEditorRegression.Frames(3);
                    if (qa.State != QAPanelController.QaState.Answered) problems.Add("第 " + k + " 问 " + qa.State);
                }
                var bodies = server.QaBodies();
                if (bodies.Count != 2) problems.Add("问答请求 " + bodies.Count + " 个");
                else
                {
                    int roles0 = System.Text.RegularExpressions.Regex.Matches(bodies[0], "\"role\"").Count;
                    int roles1 = System.Text.RegularExpressions.Regex.Matches(bodies[1], "\"role\"").Count;
                    if (roles0 != 2 || roles1 != 4) problems.Add("messages 条数 " + roles0 + "," + roles1 + "（应为 2,4）");
                    if (!bodies[1].Contains("测试问题 1") || !bodies[1].Contains("（测试回答")) problems.Add("第 2 问没有带第 1 轮");
                }
                var returned = ResearchLog.Since(mark).Where(l => l.Contains("\"type\":\"qa_answer_returned\"")).ToList();
                if (returned.Count != 2) problems.Add("qa_answer_returned " + returned.Count + " 条");
                else
                {
                    string line = returned[1];
                    foreach (var pair in new[] { new[] { "backend", "deepseek" }, new[] { "promptVersion", QaDeepseekProtocol.PromptVersion }, new[] { "basis", "kb" }, new[] { "trimmed", "0" },
                                                 new[] { "promptTokens", "200" }, new[] { "completionTokens", "40" }, new[] { "cacheHitTokens", "128" }, new[] { "notFound", "0" } })
                        if (TourABCChecks.FieldValue(line, pair[0]) != pair[1]) problems.Add(pair[0] + "=" + TourABCChecks.FieldValue(line, pair[0]) + "（应为 " + pair[1] + "）");
                }
                ResearchFlow.Instance.EndSession("test");
                yield return TourEditorRegression.Frames(2);
                report.Add(Line(problems.Count == 0, "研究记录：有问答的会话里 DeepSeek 问答带本站最近一轮；qa_answer_returned 记 backend / promptVersion / basis / trimmed / token", problems));

                // 2. RAGFlow 后端：backend ragflow、没有 promptVersion
                problems = new List<string>();
                WriteConfig(FakeQaConfig(server, ",\n  \"timeoutSeconds\": 10,\n  \"retryCount\": 0").Replace("\"qaBackend\": \"deepseek\"", "\"qaBackend\": \"ragflow\""));
                mark = ResearchLog.Mark;
                ResearchTestKit.StartQaSession("P002"); // B 组详情资料卡（2026-10-28）：B 组已没有问答，改用「C 组 + 不开提问支持」
                PanelManager.Instance.CloseCurrent();
                yield return TourEditorRegression.Frames(3);
                RegionController.Instance.Activate("seu_dlt_01", "test");
                yield return TourEditorRegression.Frames(2);
                PanelManager.Instance.Open(PanelManager.QaId);
                yield return TourEditorRegression.Seconds(0.4);
                qa.questionInput.text = "RAGFlow 测试";
                qa.SendQuestion();
                for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
                yield return TourEditorRegression.Frames(3);
                string rline = ResearchLog.Since(mark).LastOrDefault(l => l.Contains("\"type\":\"qa_answer_returned\"")) ?? "";
                if (TourABCChecks.FieldValue(rline, "backend") != "ragflow" || rline.Contains("\"promptVersion\"") || TourABCChecks.FieldValue(rline, "answerLen") == "") problems.Add(rline);
                ResearchFlow.Instance.EndSession("test");
                yield return TourEditorRegression.Frames(2);
                report.Add(Line(problems.Count == 0, "研究记录：RAGFlow 后端记 backend ragflow，原有字段不变", problems));

                // 3. 开始页：问答走 DeepSeek 时查余额接口
                problems = new List<string>();
                WriteConfig(FakeQaConfig(server, ""));
                ResearchStartPanel.ServerStatusForTests = null;
                FollowupClient.DeepseekKeyForTests = null;
                var flow = ResearchFlow.Instance;
                var panel = flow.startPanel;
                ResearchAllocation.TestOverride = TourABCChecks.TestTableV2();
                foreach (var c in new[] { new { mode = "ok", state = QaServerState.Online, detail = "" }, new { mode = "low", state = QaServerState.Offline, detail = "余额不足" }, new { mode = "http401", state = QaServerState.Offline, detail = "Key 无效" } })
                {
                    server.BalanceMode = c.mode;
                    flow.ShowStartPage();
                    for (int i = 0; i < 600 && (panel.Server == null || panel.Server.State == QaServerState.Checking); i++) yield return TourEditorRegression.Frames(1);
                    if (panel.Server == null || panel.Server.State != c.state || panel.Server.Detail != c.detail || panel.Server.Host != "DeepSeek") problems.Add(c.mode + "：" + (panel.Server == null ? "null" : panel.Server.State + " " + panel.Server.Detail + " " + panel.Server.Host));
                }
                if (server.Requests.Any(r => r.Key.EndsWith("/system/healthz"))) problems.Add("DeepSeek 后端不该查 healthz");
                WriteConfig(FakeQaConfig(server, "").Replace("\"deepseekApiKey\": \"" + TourABCChecks.TestDeepseekKey + "\"", "\"timeoutSeconds\": 10"));
                int balance0 = server.Requests.Count(r => r.Key.StartsWith("/deepseek/user/balance"));
                flow.ShowStartPage();
                yield return TourEditorRegression.Frames(3);
                if (panel.Server == null || panel.Server.State != QaServerState.Unset) problems.Add("没有 Key 应为未设置：" + (panel.Server == null ? "null" : panel.Server.State.ToString()));
                if (server.Requests.Count(r => r.Key.StartsWith("/deepseek/user/balance")) > balance0 + 1) problems.Add("没有 Key 时问答检查不该联网"); // 追问检查自己也会判未设置，不联网
                report.Add(Line(problems.Count == 0, "开始页：问答走 DeepSeek 时查 /user/balance（在线 / 余额不足 / Key 无效），没有 Key 记未设置", problems));
            }
            finally
            {
                if (ResearchSession.Current != null) ResearchFlow.Instance.EndSession("test");
                server.Dispose();
                QAServerConfig.PathOverride = null;
                QAServerConfig.Apply(true);
                qa.useMockResponse = mock;
                ResearchTestKit.ResetAll();
            }
            yield return TourEditorRegression.Frames(2);
        }
    }
}
#endif
