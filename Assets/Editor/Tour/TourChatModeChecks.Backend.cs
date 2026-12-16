#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SRTP.Tour.Research;
using UnityEngine;
using UnityEngine.Networking;
using Debug = UnityEngine.Debug;

namespace SRTP.Tour.Editor
{
    /// <summary>叮东对话问答 · 任务 4：qa_config.json 的 qaBackend、QAPanelController 的 DeepSeek 分支（对本机假服务器）。</summary>
    static partial class TourChatModeChecks
    {
        static QAServerConfig.Result Resolve(string json)
        {
            return QAServerConfig.Resolve("http://10.0.0.2:9380", 60, 1, QAPanelController.QaProtocol.Ragflow, "c1", json);
        }

        static string ConfigBackend()
        {
            var problems = new List<string>();
            if (Resolve("{\"qaApiUrl\":\"http://10.0.0.2:9380\"}").qaBackend != QAServerConfig.QaBackend.Deepseek) problems.Add("没写 qaBackend 时应为 deepseek");
            if (Resolve("{\"qaBackend\":\"ragflow\"}").qaBackend != QAServerConfig.QaBackend.Ragflow) problems.Add("ragflow 没生效");
            var ds = Resolve("{\"qaBackend\":\" DeepSeek \"}");
            if (ds.qaBackend != QAServerConfig.QaBackend.Deepseek || !ds.applied.Contains("qaBackend")) problems.Add("大小写 / 空白应能识别");
            var bad = Resolve("{\"qaBackend\":\"xx\"}");
            if (bad.qaBackend != QAServerConfig.QaBackend.Deepseek || !bad.problems.Any(p => p.Contains("qaBackend"))) problems.Add("写错应报出并保持 deepseek");
            const string withRagflow = "{\"qaApiUrl\":\"http://10.0.0.2:9380\",\"protocol\":\"ragflow\",\"qaBackend\":\"ragflow\",\"deepseekApiKey\":\"sk-1\"}";
            Action<string, string> keeps = (what, json) => { if (Resolve(json).qaBackend != QAServerConfig.QaBackend.Ragflow) problems.Add(what + " 丢了 qaBackend：" + json); };
            keeps("改地址", QAServerConfig.WithUrl(withRagflow, "http://10.0.0.9:9380"));
            keeps("改 DeepSeek", QAServerConfig.WithDeepseek(withRagflow, "deepseek", "sk-2", null));
            keeps("改追问助手", QAServerConfig.WithFollowupChatId(withRagflow, "f1"));
            keeps("编辑器窗口", QAServerWindow.ComposeForFile(new QAServerConfig.FileData { qaApiUrl = "http://10.0.0.9:9380" }, withRagflow));
            string masked = QAServerConfig.Masked(withRagflow);
            if (!masked.Contains("\"qaBackend\": \"ragflow\"")) problems.Add("Masked 里没有 qaBackend");
            string composed = QAServerConfig.WithUrl(withRagflow, "http://10.0.0.9:9380");
            if (composed.IndexOf("\"qaBackend\"") < composed.IndexOf("\"protocol\"")) problems.Add("qaBackend 应写在 protocol 之后");
            if (QAServerConfig.WithUrl("{\"qaApiUrl\":\"http://10.0.0.2:9380\"}", "http://10.0.0.9:9380").Contains("qaBackend")) problems.Add("原文件没写时不该添 qaBackend");
            return Line(problems.Count == 0, "配置：qaBackend 默认 deepseek、写错报出、各种保存方式原样保留", problems);
        }

        static string FailureKinds()
        {
            var problems = new List<string>();
            var expected = new Dictionary<string, QAPanelController.QaFailureKind>
            {
                { "auth", QAPanelController.QaFailureKind.Auth }, { "balance", QAPanelController.QaFailureKind.Balance },
                { "rate_limit", QAPanelController.QaFailureKind.RateLimit }, { "bad_request", QAPanelController.QaFailureKind.ServerError },
                { "timeout", QAPanelController.QaFailureKind.Timeout }, { "network", QAPanelController.QaFailureKind.Network },
                { "http_500", QAPanelController.QaFailureKind.Http }, { "bad_response", QAPanelController.QaFailureKind.Http },
            };
            foreach (var pair in expected)
            {
                var got = QaDeepseekProtocol.FailureKind(pair.Key);
                if (got != pair.Value) problems.Add(pair.Key + " → " + got);
            }
            return Line(problems.Count == 0, "后端：DeepSeek 错误 → 失败类型（401 Key、402 余额、429 限流、400 不重试、超时、网络、其他 HTTP）", problems);
        }

        // ---------------------------------------------------------------- 例程：对假服务器问答

        const string QaConfigTestPath = "Library/TourResearchTest/qa_config_chat.json";

        static void WriteConfig(string json)
        {
            string path = System.IO.Path.GetFullPath(QaConfigTestPath);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            System.IO.File.WriteAllText(path, json);
            QAServerConfig.PathOverride = path;
            QAServerConfig.Apply(true);
        }

        static string FakeQaConfig(TourABCChecks.FakeRagflowServer server, string extra)
        {
            return "{\n  \"qaApiUrl\": \"" + server.Url + "\",\n  \"protocol\": \"ragflow\",\n  \"chatId\": \"" + TourABCChecks.TestChatId + "\",\n  \"apiKey\": \"" + TourABCChecks.TestKey
                + "\",\n  \"qaBackend\": \"deepseek\",\n  \"followupBackend\": \"deepseek\",\n  \"deepseekBaseUrl\": \"" + server.Url + "/deepseek\",\n  \"deepseekApiKey\": \"" + TourABCChecks.TestDeepseekKey + "\""
                + (extra ?? "") + "\n}\n";
        }

        static bool Busy(QAPanelController qa, Stopwatch watch, int ms)
        {
            return qa.State == QAPanelController.QaState.Sending && watch.ElapsedMilliseconds < ms;
        }

        static IEnumerator RunDeepseekQa(List<string> report)
        {
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            bool mock = qa.useMockResponse;
            qa.useMockResponse = false;
            var logs = new List<string>();
            Application.LogCallback onLog = (condition, stack, type) => { lock (logs) logs.Add(condition); };
            Application.logMessageReceivedThreaded += onLog;
            var server = new TourABCChecks.FakeRagflowServer();
            try
            {
                // 2. 配置应用到控制器
                var problems = new List<string>();
                WriteConfig(FakeQaConfig(server, ",\n  \"timeoutSeconds\": 10,\n  \"retryCount\": 0"));
                if (qa.protocol != QAPanelController.QaProtocol.Deepseek || qa.qaApiUrl != server.Url + "/deepseek" || qa.timeoutSeconds != 10 || qa.retryCount != 0 || qa.ApiKey != TourABCChecks.TestDeepseekKey)
                    problems.Add("deepseek：协议 " + qa.protocol + " 地址 " + qa.qaApiUrl + " 超时 " + qa.timeoutSeconds + " Key " + (qa.ApiKey == TourABCChecks.TestDeepseekKey));
                WriteConfig(FakeQaConfig(server, ""));
                if (qa.timeoutSeconds != QaDeepseekProtocol.DefaultTimeoutSeconds) problems.Add("没写超时时应为 15：" + qa.timeoutSeconds);
                // 终审：场景里 retryCount 是 0，头显的 qa_config.json 也没写，DeepSeek 要按设计 §6 默认自动重试 1 次
                if (qa.retryCount != QaDeepseekProtocol.DefaultRetryCount) problems.Add("没写重试次数时应为 1：" + qa.retryCount);
                WriteConfig(FakeQaConfig(server, "").Replace("\"qaBackend\": \"deepseek\"", "\"qaBackend\": \"ragflow\""));
                if (qa.protocol != QAPanelController.QaProtocol.Ragflow || qa.qaApiUrl != server.Url || qa.ragflowChatId != TourABCChecks.TestChatId || qa.ApiKey != TourABCChecks.TestKey)
                    problems.Add("ragflow：协议 " + qa.protocol + " 地址 " + qa.qaApiUrl);
                WriteConfig("{\n  \"qaBackend\": \"deepseek\",\n  \"deepseekApiKey\": \"sk-looks-real-0000\"\n}\n");
                if (!string.IsNullOrEmpty(qa.ApiKey)) problems.Add("编辑器里指向真 DeepSeek 时不该带 Key");
                report.Add(Line(problems.Count == 0, "后端：qaBackend 决定协议、地址、Key、超时和重试（DeepSeek 默认 15 s、重试 1 次，文件里写了用文件的）；编辑器里只对本机地址带 Key", problems));

                // 3. 问一句
                problems = new List<string>();
                WriteConfig(FakeQaConfig(server, ",\n  \"timeoutSeconds\": 10,\n  \"retryCount\": 0"));
                LandmarkSelector.Instance.Select("seu_dlt_01");
                yield return TourEditorRegression.Frames(2);
                int before = server.QaBodies().Count;
                qa.questionInput.text = "大礼堂是谁设计的";
                qa.SendQuestion();
                for (var w = Stopwatch.StartNew(); Busy(qa, w, 8000);) yield return null;
                var bodies = server.QaBodies();
                var chunks = FollowupKnowledge.Load().ChunksOf("seu_dlt_01");
                if (bodies.Count != before + 1) problems.Add("问答请求 " + (bodies.Count - before) + " 个");
                else
                {
                    string body = bodies[bodies.Count - 1];
                    if (!body.Contains(QaDeepseekProtocol.PromptMarker)) problems.Add("请求体没有问答提示词");
                    if (chunks.Count == 0 || !body.Contains(chunks[0].id.Length > 0 ? QuoteForJson(chunks[0].text.Substring(0, Math.Min(12, chunks[0].text.Length))) : "")) problems.Add("请求体没有大礼堂片段");
                }
                if (server.DeepseekWrongAuth != 0) problems.Add("Authorization 不是 DeepSeek 测试 Key（" + server.DeepseekWrongAuth + " 次）");
                if (qa.State != QAPanelController.QaState.Answered || !(qa.LastAnswer ?? "").StartsWith("（测试回答")) problems.Add("状态 " + qa.State + " 回答 " + qa.LastAnswer);
                if (qa.LastSources == null || qa.LastSources.Length != 1) problems.Add("来源 " + (qa.LastSources == null ? -1 : qa.LastSources.Length));
                if (qa.LastDeepseek == null || qa.LastDeepseek.basis != "kb") problems.Add("LastDeepseek 不对");
                report.Add(Line(problems.Count == 0, "后端：DeepSeek 问一句——带提示词和本站片段、用 DeepSeek Key、回答和来源写回控制器", problems));

                // 4. 超长、Markdown
                problems = new List<string>();
                server.QaMode = "ok_long";
                qa.questionInput.text = "说长一点"; qa.SendQuestion();
                for (var w = Stopwatch.StartNew(); Busy(qa, w, 8000);) yield return null;
                if ((qa.LastAnswer ?? "").Length != 100 || qa.LastDeepseek == null || !qa.LastDeepseek.trimmed) problems.Add("超长：" + (qa.LastAnswer ?? "").Length);
                server.QaMode = "ok_markdown";
                qa.questionInput.text = "用列表说"; qa.SendQuestion();
                for (var w = Stopwatch.StartNew(); Busy(qa, w, 8000);) yield return null;
                if ((qa.LastAnswer ?? "*").Contains("*") || (qa.LastAnswer ?? "#").Contains("#")) problems.Add("Markdown：" + qa.LastAnswer);
                report.Add(Line(problems.Count == 0, "后端：超长回答截到 100 字并记 trimmed，Markdown 符号去掉", problems));

                // 4b. 不是 JSON 的纯文字（多轮时模型可能跟着历史用纯文字回答）：直接当回答
                problems = new List<string>();
                server.QaMode = "garbled";
                qa.questionInput.text = "纯文字"; qa.SendQuestion();
                for (var w = Stopwatch.StartNew(); Busy(qa, w, 8000);) yield return null;
                if (qa.State != QAPanelController.QaState.Answered || qa.LastAnswer != "这不是 JSON，只是测试文字" || qa.LastDeepseek == null || qa.LastDeepseek.basis != "unknown") problems.Add(qa.State + " " + qa.LastAnswer);
                report.Add(Line(problems.Count == 0, "后端：回答不是 JSON 时直接用纯文字（basis unknown），不重试、不算失败", problems));

                // 5. 失败与重试（被测代码每次失败记 1 条 [QA] Error：空 2 + 401 1 + 402 1 + 429 2 + 超时 1 = 7）
                problems = new List<string>();
                TourEditorRegression.BeginExpectedErrors("[QA]");
                WriteConfig(FakeQaConfig(server, ",\n  \"timeoutSeconds\": 10,\n  \"retryCount\": 1"));
                var cases = new[] { new { mode = "empty", kind = QAPanelController.QaFailureKind.EmptyResponse, requests = 2 },
                                    new { mode = "http401", kind = QAPanelController.QaFailureKind.Auth, requests = 1 },
                                    new { mode = "http402", kind = QAPanelController.QaFailureKind.Balance, requests = 1 },
                                    new { mode = "http429", kind = QAPanelController.QaFailureKind.RateLimit, requests = 2 } };
                foreach (var c in cases)
                {
                    server.QaMode = c.mode;
                    int n0 = server.QaBodies().Count;
                    qa.questionInput.text = "测试 " + c.mode; qa.SendQuestion();
                    for (var w = Stopwatch.StartNew(); Busy(qa, w, 12000);) yield return null;
                    int n = server.QaBodies().Count - n0;
                    if (qa.State != QAPanelController.QaState.Failed || qa.LastFailureKind != c.kind || n != c.requests) problems.Add(c.mode + "：" + qa.State + " " + qa.LastFailureKind + " 请求 " + n);
                }
                WriteConfig(FakeQaConfig(server, ",\n  \"timeoutSeconds\": 3,\n  \"retryCount\": 0"));
                server.QaMode = "hang";
                qa.questionInput.text = "测试超时"; qa.SendQuestion();
                for (var w = Stopwatch.StartNew(); Busy(qa, w, 8000);) yield return null;
                if (qa.State != QAPanelController.QaState.Failed || qa.LastFailureKind != QAPanelController.QaFailureKind.Timeout) problems.Add("hang：" + qa.State + " " + qa.LastFailureKind);
                server.ReleaseHeld();
                int expectedErrors = TourEditorRegression.EndExpectedErrors();
                if (expectedErrors != 7) problems.Add("[QA] Error " + expectedErrors + " 条（应为 7）");
                report.Add(Line(problems.Count == 0, "后端：空回答重试后算返回为空，401 / 402 不重试，429 限流，挂起按超时", problems));

                // 6. 没有 Key
                problems = new List<string>();
                server.QaMode = "ok";
                WriteConfig(FakeQaConfig(server, "").Replace("\"deepseekApiKey\": \"" + TourABCChecks.TestDeepseekKey + "\"", "\"timeoutSeconds\": 10"));
                int none0 = server.QaBodies().Count;
                qa.questionInput.text = "没有 Key"; qa.SendQuestion();
                yield return TourEditorRegression.Frames(2);
                if (qa.State != QAPanelController.QaState.Rejected || qa.RejectReason != "还没有设置 DeepSeek API Key" || server.QaBodies().Count != none0) problems.Add(qa.State + " " + qa.RejectReason);
                report.Add(Line(problems.Count == 0, "后端：没有 DeepSeek Key 时不联网，提示「还没有设置 DeepSeek API Key」", problems));

                // 8. 追问请求（没有问答标记）仍走追问模式
                problems = new List<string>();
                int qaBefore = server.QaBodies().Count;
                var rq = new UnityWebRequest(server.Url + "/deepseek/chat/completions", "POST");
                rq.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(DeepseekProtocol.RequestJson("deepseek-flash", "追问提示词", "测试")));
                rq.downloadHandler = new DownloadHandlerBuffer();
                rq.SetRequestHeader("Authorization", "Bearer " + TourABCChecks.TestDeepseekKey);
                var op = rq.SendWebRequest();
                for (var w = Stopwatch.StartNew(); !op.isDone && w.ElapsedMilliseconds < 5000;) yield return null;
                string text = rq.downloadHandler.text ?? "";
                rq.Dispose();
                if (server.QaBodies().Count != qaBefore || !text.Contains("continues")) problems.Add("追问请求被当成问答：" + text.Substring(0, Math.Min(80, text.Length)));
                report.Add(Line(problems.Count == 0, "后端：假服务器按提示词标记区分问答和追问", problems));

                // 7. 日志里没有 Key、没有片段正文
                problems = new List<string>();
                string probe = chunks.Count > 0 ? chunks[0].text.Substring(0, Math.Min(12, chunks[0].text.Length)) : "\u0000";
                lock (logs)
                {
                    if (logs.Any(l => l.Contains(TourABCChecks.TestDeepseekKey))) problems.Add("日志里有 DeepSeek Key");
                    if (logs.Any(l => l.Contains(probe))) problems.Add("日志里有片段正文");
                }
                report.Add(Line(problems.Count == 0, "后端：日志不含 Key 和资料正文", problems));
            }
            finally
            {
                TourEditorRegression.EndExpectedErrors();
                Application.logMessageReceivedThreaded -= onLog;
                server.Dispose();
                QAServerConfig.PathOverride = null;
                QAServerConfig.Apply(true);
                qa.useMockResponse = mock;
                if (LandmarkSelector.Instance != null) LandmarkSelector.Instance.Clear();
                ResearchTestKit.ResetAll();
            }
            yield return TourEditorRegression.Frames(2);
        }

        static string QuoteForJson(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n");
        }
    }
}
#endif
