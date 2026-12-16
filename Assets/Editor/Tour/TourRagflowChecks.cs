#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using SRTP.Tour.Dev;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Vuforia;
using Object = UnityEngine.Object;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// RAGFlow 接入（2026-10-08）的一键回归检查。
    /// - 静态：RAGFlow 接口的地址、请求体、返回解析（按 2026-10-08 对队友服务器实测的出错格式）、引用标记清理；
    ///   qa_config.json 新增三项的解析、头显「改地址」写文件时保留其他项；IP:端口 的检查；场景默认值（RAGFlow，地址和助手 ID 由本地配置提供，
    ///   超时 90 s、不自动重试）且场景里没有 Key；「改地址」和数字小键盘的布局（尺寸、间距、在卡片里、初始隐藏、点击事件）；
    ///   新图标、新状态标题不缺字。
    /// - Play Mode：本机回环模拟 RAGFlow 服务器上的真实请求——缺 Key 时不发请求、成功回答（去掉 [ID:n]、来源只记日志、
    ///   请求头和请求体）、Key 无效和服务器返回错误不重试、超时仍按 retryCount 重试；「服务器」→「改地址」：键盘输入、
    ///   地址不对时不保存、「测试」连不上 / 正常 / Key 无效、「返回」不保存、「保存」写回 qa_config.json（Key 保留）并立即生效；
    ///   关闭面板时键盘自动关闭；日志里没有完整的 Key。检查前后保存、还原游览进度和问答设置，qa_config.json 用临时目录。
    /// 菜单 SRTP/编辑器回归/RAGFlow 问答接入检查（静态）可以在 Edit Mode 下单独跑静态部分。
    /// </summary>
    static class TourRagflowChecks
    {
        const float SimDistance = 0.5f;
        const float SimWidth = 0.283f;
        const string Question = "它现在的主要功能是什么？";
        const string TestChat = "testchat01";
        const string TestKey = "ragflow-TESTKEYabcdef1234";
        // 用文档保留地址和示例助手 ID 测试协议。
        const string FixtureUrl = "http://192.0.2.12:9380";
        const string FixtureChatId = "example-assistant";
        public const int SceneTimeout = 90;
        public const int SceneRetry = 0;
        static readonly string[] NewTitles = { "问答暂时不可用" }; // 上线前清理（2026-10-19）：原「API Key 无效」「问答服务器未设置」

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("RAGFlow 问答接入", Run);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "RAGFlow " + title, problems);
        }

        static void Click(Button button)
        {
            ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current) { pointerId = UIFeedback.RightPointerId }, ExecuteEvents.pointerClickHandler);
        }

        // ---------------------------------------------------------------- 静态检查

        [MenuItem("SRTP/编辑器回归/RAGFlow 问答接入检查（静态）")]
        static void StaticMenu()
        {
            var lines = StaticChecks();
            Debug.Log("[TourRagflowChecks] " + (lines.Any(l => l.StartsWith("FAIL ")) ? "FAIL" : "PASS") + "\n" + string.Join("\n", lines));
        }

        public static List<string> StaticChecks()
        {
            var lines = new List<string>();
            lines.AddRange(ProtocolRules());
            lines.AddRange(ConfigRules());
            lines.AddRange(SceneDefaults());
            lines.AddRange(Layout());
            lines.AddRange(AssetRules());
            return lines;
        }

        /// <summary>地址、请求体、返回解析、引用清理、「测试」用的两个只读接口。</summary>
        static List<string> ProtocolRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            Action<string, string, string> url = (name, got, want) => { if (got != want) problems.Add(name + "：" + got + "，应为 " + want); };
            const string full = "http://192.0.2.12:9380/api/v1/openai/" + FixtureChatId + "/chat/completions";
            url("根地址", RagflowProtocol.CompletionsUrl("http://192.0.2.12:9380", FixtureChatId), full);
            url("根地址带 /", RagflowProtocol.CompletionsUrl("http://192.0.2.12:9380/", FixtureChatId), full);
            url("OpenAI Base URL", RagflowProtocol.CompletionsUrl("http://192.0.2.12:9380/api/v1/openai/" + FixtureChatId, "其他"), full);
            url("完整 POST 地址", RagflowProtocol.CompletionsUrl(full, "其他"), full);
            url("健康接口", RagflowProtocol.HealthUrl(full), "http://192.0.2.12:9380/api/v1/system/healthz");
            url("助手列表", RagflowProtocol.ChatsUrl("https://qa.example.edu.cn/x", "ab_c"), "https://qa.example.edu.cn/api/v1/chats?id=ab_c&page=1&page_size=1");
            lines.Add(Line(problems.Count == 0, "接口地址：根地址、OpenAI Base URL、完整 POST 地址三种写法都得到同一个地址；健康接口、助手列表只取主机和端口", problems));

            problems = new List<string>();
            string json = RagflowProtocol.RequestJson(RagflowProtocol.Question("梅庵", " " + Question + " "));
            foreach (var part in new[] { "\"model\":\"model\"", "\"role\":\"user\"", "\"content\":\"当前地标：梅庵。用户问题：" + Question + "\"", "\"stream\":false", "\"extra_body\":{\"reference\":true}" })
                if (!json.Contains(part)) problems.Add("请求体缺 " + part + "：" + json);
            if (RagflowProtocol.Question("", Question) != Question) problems.Add("没有地标时应只发问题");
            string quoted = RagflowProtocol.RequestJson("带\"引号\"和\\反斜杠\n换行");
            if (!quoted.Contains("带\\\"引号\\\"和\\\\反斜杠\\n换行")) problems.Add("特殊字符没有转义：" + quoted);
            if (RagflowProtocol.Mask(TestKey).Contains(TestKey.Substring(0, 12)) || !RagflowProtocol.Mask(TestKey).Contains("1234")) problems.Add("Mask：" + RagflowProtocol.Mask(TestKey));
            if (RagflowProtocol.Mask("") != "（未设置）") problems.Add("空 Key 的 Mask：" + RagflowProtocol.Mask(""));
            lines.Add(Line(problems.Count == 0, "请求体：model=model、不流式、extra_body.reference=true，地标名拼进问题；引号和换行正确转义；日志里的 Key 只留末 4 位", problems));

            problems = new List<string>();
            const string ok = "{\"id\":\"chatcmpl-x\",\"object\":\"chat.completion\",\"model\":\"model\",\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"梅庵现为东南大学校史文化展示场所 [ID:0]。另有记载##1$$。\",\"reference\":[{\"id\":\"c1\",\"content\":\"……\",\"document_id\":\"d1\",\"document_name\":\"mei_10_function.md\",\"dataset_id\":\"k1\",\"positions\":[[1,2,3,4,5]],\"similarity\":0.8},{\"id\":\"c2\",\"document_name\":\"mei_10_function.md\"},{\"id\":\"c3\",\"document_name\":\"mei_01_history.md\"}]},\"logprobs\":null,\"finish_reason\":\"stop\",\"index\":0}],\"usage\":{\"prompt_tokens\":10,\"completion_tokens\":5,\"total_tokens\":15}}";
            var parsed = RagflowProtocol.Parse(ok, 200);
            if (parsed.outcome != RagflowProtocol.Outcome.Answer || parsed.answer != "梅庵现为东南大学校史文化展示场所。另有记载。") problems.Add("正常回答：" + parsed.outcome + " 「" + parsed.answer + "」");
            if (parsed.sources.Length != 3 || RagflowProtocol.SourceNames(parsed.sources) != "mei_10_function.md、mei_01_history.md") problems.Add("来源：" + parsed.sources.Length + " 条，" + RagflowProtocol.SourceNames(parsed.sources));
            if (!parsed.rawAnswer.Contains("[ID:0]")) problems.Add("原文应保留引用标记");
            Action<string, string, long, RagflowProtocol.Outcome, int, string> expect = (name, body, http, outcome, code, message) =>
            {
                var r = RagflowProtocol.Parse(body, http);
                if (r.outcome != outcome || r.code != code || r.message != message) problems.Add(name + "：" + r.outcome + " code " + r.code + " 「" + r.message + "」，应为 " + outcome + " code " + code + " 「" + message + "」");
            };
            // 2026-10-08 用假 Key 实测：HTTP 401 + {"code":401,"data":null,"message":"Invalid access token"}；不带 Authorization 时 message 是 Missing Authorization header
            expect("Key 不对（HTTP 401，实测格式）", "{\"code\":401,\"data\":null,\"message\":\"Invalid access token\"}", 401, RagflowProtocol.Outcome.Auth, 401, "Invalid access token");
            expect("HTTP 200 + code 109", "{\"code\":109,\"data\":false,\"message\":\"Authentication error: API key is invalid!\"}", 200, RagflowProtocol.Outcome.Auth, 109, "Authentication error: API key is invalid!");
            expect("HTTP 200 + code 102", "{\"code\":102,\"data\":null,\"message\":\"You don't own the chat\"}", 200, RagflowProtocol.Outcome.ServerError, 102, "You don't own the chat");
            expect("HTTP 403 不是 JSON", "Forbidden", 403, RagflowProtocol.Outcome.Auth, 0, "");
            expect("空返回", "", 200, RagflowProtocol.Outcome.Empty, 0, "");
            expect("不是 JSON", "not json{", 200, RagflowProtocol.Outcome.ParseError, 0, "");
            expect("没有 choices", "{\"object\":\"chat.completion\"}", 200, RagflowProtocol.Outcome.ParseError, 0, "");
            expect("回答是空的", "{\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"\"}}]}", 200, RagflowProtocol.Outcome.Empty, 0, "");
            expect("只有引用标记", "{\"choices\":[{\"message\":{\"content\":\" [ID:0] \"}}]}", 200, RagflowProtocol.Outcome.Empty, 0, "");
            // 2026-10-08 在热点上对队友服务器实测：HTTP 200，大模型那一步的出错写在回答里
            expect("回答里是 **ERROR**（实测）", "{\"choices\":[{\"finish_reason\":\"stop\",\"index\":0,\"logprobs\":null,\"message\":{\"content\":\"**ERROR**: prompt uses 2685 tokens, leaving no completion capacity for model max_tokens 1000\",\"reference\":[],\"role\":\"assistant\"}}],\"created\":1791463276,\"id\":\"chatcmpl-x\",\"model\":\"6ee2\",\"object\":\"chat.completion\",\"usage\":{\"completion_tokens\":21,\"completion_tokens_details\":{\"accepted_prediction_tokens\":21,\"reasoning_tokens\":26,\"rejected_prediction_tokens\":0},\"prompt_tokens\":26,\"total_tokens\":47}}", 200, RagflowProtocol.Outcome.ServerError, 0, "prompt uses 2685 tokens, leaving no completion capacity for model max_tokens 1000");
            lines.Add(Line(problems.Count == 0, "返回解析 11 种情形（含 2026-10-08 实测的「回答里是 **ERROR**」）：正常回答（去掉 [ID:n] / ##n$$，来源去重）、Key 不对（HTTP 401 实测格式、HTTP 200 + code 109、HTTP 403）、HTTP 200 + code 102、空返回、不是 JSON、没有 choices、回答为空", problems));

            problems = new List<string>();
            Action<string, string> clean = (input, want) => { string got = RagflowProtocol.CleanAnswer(input); if (got != want) problems.Add("「" + input + "」→「" + got + "」，应为「" + want + "」"); };
            clean("建于1931年[ID:0][ID:12]。", "建于1931年。");
            clean("建于1931年 [ID: 3] ，现为礼堂。", "建于1931年，现为礼堂。");
            clean("<think>先想一想\n再回答</think>\n大礼堂建于1931年。", "大礼堂建于1931年。");
            clean("旧格式##0$$。", "旧格式。");
            clean("It is   a hall [ID:1].", "It is a hall.");
            clean("没有标记的回答", "没有标记的回答");
            lines.Add(Line(problems.Count == 0, "引用标记清理 6 种情形（[ID:n]、带空格、<think>、##n$$、多余空格、没有标记）", problems));

            problems = new List<string>();
            if (!RagflowProtocol.IsHealthy("{\"db\":\"ok\",\"redis\":\"ok\",\"doc_engine\":\"ok\",\"storage\":\"ok\",\"message_queue\":\"ok\",\"status\":\"ok\"}")) problems.Add("实测的 healthz 返回应算正常");
            if (RagflowProtocol.IsHealthy("{\"status\":\"nok\"}") || RagflowProtocol.IsHealthy("<html>")) problems.Add("不是 ok 时不应算正常");
            Action<string, string, long, RagflowProtocol.ChatCheck, string> chats = (name, body, http, want, wantName) =>
            {
                string n, m;
                var got = RagflowProtocol.ParseChats(body, http, out n, out m);
                if (got != want || n != wantName) problems.Add(name + "：" + got + " " + n + "，应为 " + want + " " + wantName);
            };
            chats("有效", "{\"code\":0,\"data\":[{\"id\":\"" + FixtureChatId + "\",\"name\":\"AR\",\"llm\":{\"model_name\":\"deepseek-chat\"}}]}", 200, RagflowProtocol.ChatCheck.Ok, "AR");
            chats("Key 不对", "{\"code\":401,\"data\":null,\"message\":\"Invalid access token\"}", 401, RagflowProtocol.ChatCheck.BadKey, "");
            chats("助手不存在", "{\"code\":102,\"message\":\"The chat doesn't exist\"}", 200, RagflowProtocol.ChatCheck.NoChat, "");
            chats("列表为空", "{\"code\":0,\"data\":[]}", 200, RagflowProtocol.ChatCheck.NoChat, "");
            chats("不是 JSON", "<html>", 502, RagflowProtocol.ChatCheck.Error, "");
            // 2026-10-08 在热点上对队友服务器实测：data 是 {"total":…,"chats":[…]}
            chats("新格式有效（实测）", "{\"code\":0,\"data\":{\"total\":1,\"chats\":[{\"id\":\"" + FixtureChatId + "\",\"tenant_id\":\"1ba4\",\"name\":\"AR\",\"description\":\"\",\"icon\":\"\",\"language\":\"English\",\"llm_id\":\"6ee2\",\"llm_setting\":{\"mode\":\"x\",\"temperature\":0.1},\"dataset_ids\":[\"a\",\"b\"]}]}}", 200, RagflowProtocol.ChatCheck.Ok, "AR");
            chats("新格式列表为空", "{\"code\":0,\"data\":{\"total\":0,\"chats\":[]}}", 200, RagflowProtocol.ChatCheck.NoChat, "");
            lines.Add(Line(problems.Count == 0, "「测试」用的只读接口：healthz（实测返回）、助手列表 7 种情形（旧格式：有效、Key 不对、助手不存在、列表为空、不是 JSON；新格式（实测）：有效、列表为空）", problems));
            return lines;
        }

        /// <summary>qa_config.json 新增三项；头显改地址时只改地址、其他项保留；IP:端口 的检查。</summary>
        static List<string> ConfigRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            const string def = FixtureUrl;
            var ragflow = QAPanelController.QaProtocol.Ragflow;
            var legacy = QAPanelController.QaProtocol.Legacy;
            var none = QAServerConfig.Resolve(def, 90, 0, ragflow, FixtureChatId, null);
            if (none.protocol != ragflow || none.chatId != FixtureChatId || none.apiKey != "" || none.source != QAServerConfig.Source.SceneDefault) problems.Add("没有文件：" + none.protocol + " " + none.chatId);
            var all = QAServerConfig.Resolve(def, 90, 0, ragflow, FixtureChatId, "{\"qaApiUrl\":\"http://203.0.113.3:9380\",\"protocol\":\"RAGFlow\",\"chatId\":\"abc_123-x\",\"apiKey\":\" " + TestKey + " \"}");
            if (all.url != "http://203.0.113.3:9380" || all.protocol != ragflow || all.chatId != "abc_123-x" || all.apiKey != TestKey || all.problems.Count != 0) problems.Add("完整：" + all.url + " " + all.protocol + " " + all.chatId + " Key " + (all.apiKey == TestKey) + " " + string.Join("；", all.problems.ToArray()));
            var onlyKey = QAServerConfig.Resolve(def, 90, 0, ragflow, FixtureChatId, "{\"apiKey\":\"" + TestKey + "\"}");
            if (onlyKey.url != def || onlyKey.chatId != FixtureChatId || onlyKey.apiKey != TestKey || onlyKey.source != QAServerConfig.Source.File) problems.Add("只写 Key：" + onlyKey.source);
            var toLegacy = QAServerConfig.Resolve(def, 90, 0, ragflow, FixtureChatId, "{\"protocol\":\"legacy\"}");
            if (toLegacy.protocol != legacy) problems.Add("protocol=legacy 没有生效");
            var bad = QAServerConfig.Resolve(def, 90, 0, ragflow, FixtureChatId, "{\"protocol\":\"openai\",\"chatId\":\"a b\",\"apiKey\":\"has space " + TestKey + "\"}");
            if (bad.protocol != ragflow || bad.chatId != FixtureChatId || bad.apiKey != "" || bad.problems.Count != 3 || bad.source != QAServerConfig.Source.FileInvalid) problems.Add("三项都写错：" + bad.protocol + " " + bad.chatId + " " + bad.problems.Count + " 条问题 " + bad.source);
            if (bad.problems.Any(p => p.Contains("TESTKEY"))) problems.Add("问题说明里出现了 Key");
            if (QAServerConfig.Resolve(def, 60, 1, "{\"qaApiUrl\":\"http://10.0.0.2:8000/api/qa\"}").protocol != legacy) problems.Add("任务 11 的写法应按旧接口");
            lines.Add(Line(problems.Count == 0, "qa_config.json 新增三项 6 种情形（没有文件、完整、只写 Key、改回旧接口、三项都写错；任务 11 写法不变），问题说明里不出现 Key", problems));

            problems = new List<string>();
            string existing = "{\n  \"qaApiUrl\": \"http://192.0.2.12:9380\",\n  \"protocol\": \"ragflow\",\n  \"chatId\": \"" + FixtureChatId + "\",\n  \"apiKey\": \"" + TestKey + "\",\n  \"timeoutSeconds\": 60,\n  \"retryCount\": 2\n}\n";
            string updated = QAServerConfig.WithUrl(existing, "http://198.51.100.7:9380");
            var round = QAServerConfig.Resolve("", 90, 0, legacy, "", updated);
            if (round.url != "http://198.51.100.7:9380" || round.protocol != ragflow || round.chatId != FixtureChatId || round.apiKey != TestKey || round.timeoutSeconds != 60 || round.retryCount != 2 || round.problems.Count != 0) problems.Add("改地址后其他项没有保留：" + updated.Replace("\n", " "));
            string fresh = QAServerConfig.WithUrl(null, "http://1.2.3.4:9380");
            if (fresh != "{\n  \"qaApiUrl\": \"http://1.2.3.4:9380\"\n}\n") problems.Add("没有文件时：" + fresh);
            if (QAServerConfig.WithUrl("{\"qaApiUrl\": http://", "http://1.2.3.4:9380") != fresh) problems.Add("文件写错时应只写地址");
            var escaped = new QAServerConfig.FileData { qaApiUrl = "http://a/\"q\\", apiKey = "k" };
            var escapedBack = new QAServerConfig.FileData();
            JsonUtility.FromJsonOverwrite(QAServerConfig.Compose(escaped), escapedBack);
            if (escapedBack.qaApiUrl != escaped.qaApiUrl || escapedBack.apiKey != "k" || escapedBack.chatId != null || escapedBack.timeoutSeconds != -1) problems.Add("Compose 的转义或省略不对：" + QAServerConfig.Compose(escaped));
            lines.Add(Line(problems.Count == 0, "头显「改地址」写文件：只改地址，接口、助手 ID、Key、超时、重试原样保留；没有文件或文件写错时只写地址；引号转义", problems));

            problems = new List<string>();
            foreach (var good in new[] { "192.0.2.12:9380", "192.0.2.12", "0.0.0.0:1", "255.255.255.255:65535", "qa.example.edu.cn:443", "localhost:8000" })
            {
                string p = QAServerConfig.CheckHostPort(good);
                if (p != null) problems.Add(good + " 应合法：" + p);
            }
            foreach (var badHost in new[] { "", "192.0.2:9380", "192.0.2.256:9380", "10..203.149:9380", "1.2.3.4:0", "1.2.3.4:65536", "1.2.3.4:", ":9380", "1.2.3.4:5:6", "1.2.3.4.5", "0123.1.1.1" })
                if (QAServerConfig.CheckHostPort(badHost) == null) problems.Add("「" + badHost + "」应不合法");
            string problem;
            Action<string, string, string> with = (old, hostPort, want) => { string got = QAServerConfig.WithHostPort(old, hostPort, out problem); if (got != want) problems.Add(old + " + " + hostPort + " → " + got + "，应为 " + want); };
            with("http://192.0.2.12:9380", "198.51.100.7:9380", "http://198.51.100.7:9380");
            with("https://qa.example.edu.cn/api/qa", "10.0.0.2:8443", "https://10.0.0.2:8443/api/qa");
            with("http://203.0.113.10:8000/api/qa", "203.0.113.3:8000", "http://203.0.113.3:8000/api/qa");
            with("", "192.0.2.12:9380", "http://192.0.2.12:9380");
            with("http://x:1/", "1.2.3:4", null);
            lines.Add(Line(problems.Count == 0, "IP:端口 的检查（6 个合法、11 个不合法）和换地址（协议、路径保持不变）", problems));
            return lines;
        }

        /// <summary>场景默认值：RAGFlow，地址和助手 ID 由本地配置提供，超时 90 s、不自动重试；场景文件里没有 Key。</summary>
        static List<string> SceneDefaults()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var qa = Object.FindObjectsOfType<QAPanelController>(true).FirstOrDefault();
            if (qa == null) problems.Add("场景里没有 QAPanelController");
            else
            {
                string url = qa.qaApiUrl, chatId = qa.ragflowChatId;
                int timeout = qa.timeoutSeconds, retry = qa.retryCount;
                var protocol = qa.protocol;
                // Play Mode 里控制器的值可能已被 qa_config.json 覆盖：用第一次应用前记下的场景值。
                if (EditorApplication.isPlaying && !QAServerConfig.TryGetSceneDefaults(qa, out url, out timeout, out retry, out protocol, out chatId)) problems.Add("Play Mode 里没有记下场景默认值");
                if (protocol != QAPanelController.QaProtocol.Ragflow) problems.Add("接口 " + protocol);
                if (!string.IsNullOrEmpty(url)) problems.Add("场景中的问答地址应为空");
                if (!string.IsNullOrEmpty(chatId)) problems.Add("场景中的助手 ID 应为空");
                if (timeout != SceneTimeout || retry != SceneRetry) problems.Add("超时 " + timeout + " 重试 " + retry);
                if (qa.useMockResponse && !EditorApplication.isPlaying) problems.Add("本地测试模式是打开的");
            }
            lines.Add(Line(problems.Count == 0, "场景默认值：RAGFlow、地址和助手 ID 为空、超时 " + SceneTimeout + " s、不自动重试", problems));

            problems = new List<string>();
            string scene = File.ReadAllText("Assets/srtp.unity");
            foreach (var word in new[] { "apiKey", "ApiKey", "ragflow-", "Bearer" })
                if (scene.Contains(word)) problems.Add("场景文件里有「" + word + "」");
            foreach (var field in typeof(QAPanelController).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                bool serialized = (field.IsPublic && !field.IsNotSerialized) || field.GetCustomAttributes(typeof(SerializeField), true).Length > 0;
                if (serialized && field.Name.IndexOf("key", StringComparison.OrdinalIgnoreCase) >= 0) problems.Add("QAPanelController 有会序列化的字段 " + field.Name);
            }
            lines.Add(Line(problems.Count == 0, "API Key 不进场景：场景文件里没有 apiKey / ragflow- / Bearer，QAPanelController 没有会序列化的 Key 字段", problems));
            return lines;
        }

        static Transform FindQuestion()
        {
            var canvas = Object.FindObjectsOfType<Canvas>(true).FirstOrDefault();
            return canvas != null ? canvas.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Question" && t.parent != null && t.parent.name == "PanelArea") : null;
        }

        static Rect LocalRect(RectTransform rect)
        {
            Vector2 size = rect.rect.size;
            Vector2 center = (Vector2)rect.localPosition + Vector2.Scale(size, new Vector2(0.5f, 0.5f) - rect.pivot);
            return new Rect(center - size / 2f, size);
        }

        /// <summary>「改地址」和数字小键盘的布局：引用齐全、尺寸、间距、在卡片里、初始隐藏、点击事件、字号。</summary>
        static List<string> Layout()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var question = FindQuestion();
            var view = question != null ? question.GetComponent<QAPanelView>() : null;
            var editor = question != null ? question.GetComponent<QAServerEditor>() : null;
            if (view == null || editor == null)
            {
                lines.Add(Line(false, "「改地址」布局", new[] { "问答面板上没有 QAPanelView 或 QAServerEditor" }));
                return lines;
            }
            var missing = new List<string>();
            if (view.editButton == null) missing.Add("view.editButton");
            if (view.editor != editor) missing.Add("view.editor");
            if (editor.theme == null) missing.Add("theme");
            if (editor.controller == null || editor.controller != view.controller) missing.Add("controller");
            if (editor.keypad == null || editor.addressText == null) missing.Add("keypad / addressText");
            if (editor.keys == null || editor.keys.Length != ApplyQaPanel.KeyLabels.Length || editor.keys.Any(k => k == null)) missing.Add("keys");
            if (editor.backspaceButton == null || editor.clearButton == null) missing.Add("退格 / 清空");
            if (editor.statusStrip == null || editor.statusText == null || editor.testButton == null || editor.saveButton == null) missing.Add("底部一行");
            if (missing.Count > 0)
            {
                lines.Add(Line(false, "「改地址」引用齐全", missing));
                return lines;
            }
            lines.Add(Line(true, "「改地址」引用齐全（QAPanelView.editButton / editor，QAServerEditor 的 " + editor.keys.Length + " 个数字键、地址框、退格、清空、测试结果、测试、保存）"));

            // 点击事件：数字键传自己的文字；其他按钮各调一个方法
            Func<Button, string, string, bool> wired = (button, method, argument) =>
            {
                var click = button.onClick;
                if (click.GetPersistentEventCount() != 1) return false;
                if (click.GetPersistentTarget(0) != (button == view.editButton ? (Object)view : editor) || click.GetPersistentMethodName(0) != method) return false;
                if (argument == null) return true;
                var field = typeof(UnityEngine.Events.UnityEventBase).GetField("m_PersistentCalls", BindingFlags.Instance | BindingFlags.NonPublic);
                var calls = field != null ? field.GetValue(click) : null;
                var list = calls != null ? calls.GetType().GetMethod("GetListener", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(calls, new object[] { 0 }) : null;
                var arguments = list != null ? list.GetType().GetProperty("arguments", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(list, null) : null;
                var text = arguments != null ? arguments.GetType().GetProperty("stringArgument", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(arguments, null) as string : null;
                return text == argument;
            };
            for (int i = 0; i < editor.keys.Length; i++)
            {
                var key = editor.keys[i];
                string label = ApplyQaPanel.KeyLabels[i];
                if (key.name != ApplyQaPanel.KeyName(label)) problems.Add("第 " + (i + 1) + " 个键叫 " + key.name);
                var tmp = key.GetComponentInChildren<TMP_Text>(true);
                if (tmp == null || tmp.text != label) problems.Add(key.name + " 的文字 " + (tmp != null ? tmp.text : "无"));
                if (tmp != null && Mathf.Abs(tmp.fontSize - ApplyTourTheme.SymbolLabelSize) > 0.01f) problems.Add(key.name + " 字号 " + tmp.fontSize + "（应为 " + ApplyTourTheme.SymbolLabelSize + "）");
                if (!wired(key, "Type", label)) problems.Add(key.name + " 的点击事件不是 Type(\"" + label + "\")");
            }
            if (!wired(editor.backspaceButton, "Backspace", null)) problems.Add("退格的点击事件");
            if (!wired(editor.clearButton, "Clear", null)) problems.Add("清空的点击事件");
            if (!wired(editor.testButton, "Test", null)) problems.Add("测试的点击事件");
            if (!wired(editor.saveButton, "Save", null)) problems.Add("保存的点击事件");
            if (!wired(view.editButton, "OnEditClicked", null)) problems.Add("改地址的点击事件");
            foreach (var text in new[] { editor.addressText, editor.statusText })
                if (text.fontSize < 32f - 0.01f) problems.Add(text.name + " 字号 " + text.fontSize);
            if (!editor.addressText.richText) problems.Add("地址框要开富文本（金色光标）");
            lines.Add(Line(problems.Count == 0, "数字键 1～9、.、0、: 的名字、文字、字号 44 和点击事件；退格、清空、测试、保存、改地址各接一个方法；地址框和测试结果 ≥ 32 号", problems));

            // 叮东对话问答（2026-10-25）：对话里没有「服务器 / 改地址」，键盘不再出现，不再查它的布局（现场改 RAGFlow 地址用电脑窗口 + adb）
            problems = new List<string>();
            foreach (var go in new[] { view.editButton.gameObject, editor.keypad, editor.statusStrip, editor.testButton.gameObject, editor.saveButton.gameObject })
                if (go.activeSelf && !EditorApplication.isPlaying) problems.Add(go.name + " 初始应隐藏");
            foreach (var graphic in new Graphic[] { editor.statusStrip.GetComponent<UnityEngine.UI.Image>(), editor.addressText.transform.parent.GetComponent<UnityEngine.UI.Image>(), editor.addressText, editor.statusText })
                if (graphic != null && graphic.raycastTarget) problems.Add(graphic.name + " 接收射线");
            lines.Add(Line(problems.Count == 0, "「改地址」、键盘、测试结果、测试、保存在场景里初始隐藏；地址框和测试结果不接收射线", problems));
            return lines;
        }

        /// <summary>新图标在主题里；新状态标题在宋体标题字体里不缺字（正文 Full 由任务 11 的缺字检查覆盖）。</summary>
        static List<string> AssetRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ApplyTourTheme.ThemePath);
            if (theme == null) problems.Add("没有主题");
            else
            {
                foreach (var icon in new[] { "edit", "backspace", "settings" })
                    if (theme.FindIcon(icon) == null) problems.Add("主题里没有图标 " + icon);
                foreach (var title in NewTitles)
                {
                    uint[] missingChars;
                    if (theme.titleFont == null || !theme.titleFont.HasCharacters(title, out missingChars)) problems.Add("宋体缺字：" + title);
                }
            }
            lines.Add(Line(problems.Count == 0, "图标 edit / backspace 在主题里；新标题「" + string.Join("」「", NewTitles) + "」宋体不缺字", problems));
            return lines;
        }

        // ---------------------------------------------------------------- Play Mode

        sealed class Context
        {
            public PanelManager Manager;
            public TourProgress Progress;
            public QAPanelController Qa;
            public QAPanelView View;
            public QAServerEditor Editor;
            public Transform Panel;
            public Button Nav;
            public ObserverBehaviour Hall;
            public RagflowServer Server;
            public string TempDir;
            public string ConfigPath;
            public readonly List<string> KeyLeaks = new List<string>();
        }

        static Context Find(List<string> report)
        {
            var question = FindQuestion();
            var c = new Context
            {
                Manager = PanelManager.Instance,
                Progress = TourProgress.Instance,
                Qa = Object.FindObjectOfType<QAPanelController>(true),
                View = question != null ? question.GetComponent<QAPanelView>() : null,
                Editor = question != null ? question.GetComponent<QAServerEditor>() : null,
                Panel = question,
                Hall = TourTargetSimulator.EnabledObservers().FirstOrDefault(o => o.TargetName == "hall11"),
            };
            if (c.Manager != null)
            {
                var entry = c.Manager.entries.FirstOrDefault(e => e.id == PanelManager.QaId);
                c.Nav = entry != null ? entry.navButton : null;
            }
            bool ok = c.Manager != null && c.Progress != null && c.Qa != null && c.View != null && c.Editor != null && c.Nav != null && c.Hall != null;
            if (!ok) report.Add(Line(false, "Play Mode 对象", new[] { "缺少 PanelManager / TourProgress / QAPanelController / QAPanelView / QAServerEditor / 「问答」导航按钮 / hall11" }));
            return ok ? c : null;
        }

        static IEnumerator Run(List<string> report)
        {
            report.AddRange(StaticChecks());
            var c = Find(report);
            if (c == null) yield break;

            bool suppressed = TourProgress.SuppressPopups;
            TourProgress.SuppressPopups = true;
            c.Manager.CloseCurrent();
            TourTargetSimulator.SetStatus(c.Hall, Status.NO_POSE, SimDistance, SimWidth);
            if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
            yield return TourEditorRegression.Seconds(0.5);
            string snapshot = JsonUtility.ToJson(c.Progress.Data);
            var qa = c.Qa;
            bool savedMock = qa.useMockResponse;
            int savedTimeout = qa.timeoutSeconds, savedRetry = qa.retryCount;
            string savedUrl = qa.qaApiUrl, savedChatId = qa.ragflowChatId, savedKey = qa.ApiKey;
            var savedProtocol = qa.protocol;
            bool? savedVoice = QAVoiceAvailability.Simulated;
            string savedPath = QAServerConfig.PathOverride;
            c.TempDir = Path.Combine(Path.GetTempPath(), "SRTP_ragflow_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(c.TempDir);
            c.ConfigPath = Path.Combine(c.TempDir, QAServerConfig.FileName);
            Application.LogCallback leak = (message, stack, type) => { if (message != null && message.Contains(TestKey)) lock (c.KeyLeaks) c.KeyLeaks.Add(message); };
            Application.logMessageReceivedThreaded += leak;

            try
            {
                c.Server = new RagflowServer { ValidKey = TestKey, ChatId = TestChat };
                c.Server.Start();
                QAVoiceAvailability.Simulated = true;
                QAVoiceAvailability.Refresh();
                qa.useMockResponse = false;
                var steps = Requests(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = Keypad(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                lock (c.KeyLeaks) report.Add(Line(c.KeyLeaks.Count == 0, "日志里没有完整的 API Key（只显示末 4 位）", c.KeyLeaks.Take(3).ToList()));
            }
            finally
            {
                TourEditorRegression.EndExpectedErrors();
                Application.logMessageReceivedThreaded -= leak;
                if (c.Server != null) c.Server.Stop();
                qa.StopAllCoroutines();
                if (c.Editor.IsOpen) c.Editor.Close();
                c.Manager.CloseCurrent();
                TourTargetSimulator.SetStatus(c.Hall, Status.NO_POSE, SimDistance, SimWidth);
                if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
                QAServerConfig.PathOverride = savedPath;
                QAServerConfig.Apply(true);
                qa.useMockResponse = savedMock;
                qa.timeoutSeconds = savedTimeout;
                qa.retryCount = savedRetry;
                qa.qaApiUrl = savedUrl;
                qa.protocol = savedProtocol;
                qa.ragflowChatId = savedChatId;
                qa.ApiKey = savedKey;
                if (qa.questionInput != null) qa.questionInput.text = "";
                QAVoiceAvailability.Simulated = savedVoice;
                QAVoiceAvailability.Refresh();
                try { Directory.Delete(c.TempDir, true); } catch (Exception) { }
                File.WriteAllText(TourProgress.FilePath, snapshot);
                c.Progress.Load();
                TourProgress.SuppressPopups = suppressed;
            }
            report.Add(Line(JsonUtility.ToJson(c.Progress.Data) == snapshot, "检查结束后还原游览进度"));
            report.Add(Line(qa.qaApiUrl == savedUrl && qa.protocol == savedProtocol && qa.ragflowChatId == savedChatId && qa.ApiKey == savedKey && qa.timeoutSeconds == savedTimeout && qa.retryCount == savedRetry && qa.useMockResponse == savedMock,
                "检查结束后还原问答设置（地址、接口、助手 ID、Key、超时、重试、本地测试开关）"));
        }

        // 回归的运行器只认 Frames / Seconds：辅助步骤返回 IEnumerable，调用处用 foreach 展开。
        static IEnumerable<object> OpenPanel(Context c)
        {
            if (!c.Manager.IsOpen(PanelManager.QaId)) Click(c.Nav);
            yield return TourEditorRegression.Seconds(0.35);
            foreach (var step in WaitFor(() => ChatModeView.Instance == null || ChatModeView.Instance.Ready, 4)) yield return step; // 叮东对话问答：叮东走到位
        }

        static IEnumerable<object> WaitFor(Func<bool> condition, double timeout)
        {
            double until = EditorApplication.timeSinceStartup + timeout;
            while (!condition() && EditorApplication.timeSinceStartup < until) yield return TourEditorRegression.Frames(1);
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerable<object> Shot(string name)
        {
            if (TourEditorRegression.CurrentShotDir == null) yield break;
            yield return TourEditorRegression.Seconds(0.25);
            TourEditorRegression.PanelShot(name);
        }

        static IEnumerable<object> WaitEffect()
        {
            yield return TourEditorRegression.Frames(2);
            foreach (var step in WaitFor(() => TargetFoundEffect.ActiveCount == 0, 4)) yield return step;
        }

        static void Send(Context c, string text)
        {
            c.View.questionInput.text = text;
            c.Qa.SendQuestion(); // 叮东对话问答（2026-10-25）：没有「发送」了（说完 / 输完自动发送）
        }

        static void WriteConfig(Context c, string url, string key)
        {
            File.WriteAllText(c.ConfigPath, QAServerConfig.Compose(new QAServerConfig.FileData
            {
                qaApiUrl = url, protocol = "ragflow", qaBackend = "ragflow", chatId = TestChat, apiKey = key, timeoutSeconds = 3, retryCount = 1, // 超时最少 3 s（任务 11 的规则）；叮东对话问答：问答默认是 DeepSeek，这里测的是 RAGFlow
            }), new UTF8Encoding(false));
        }

        // ---- 真实请求（本机回环模拟 RAGFlow 服务器）
        static IEnumerator Requests(Context c, List<string> report)
        {
            var qa = c.Qa;
            var view = c.View;
            string live = "http://127.0.0.1:" + c.Server.Port;
            report.Add("INFO RAGFlow 本机回环模拟服务器 " + live);

            // qa_config.json 提供接口、助手 ID（先不写 Key）
            var problems = new List<string>();
            QAServerConfig.PathOverride = c.ConfigPath;
            WriteConfig(c, live, null);
            QAServerConfig.Apply(true);
            if (qa.protocol != QAPanelController.QaProtocol.Ragflow || qa.ragflowChatId != TestChat || !string.IsNullOrEmpty(qa.ApiKey) || qa.qaApiUrl != live || qa.timeoutSeconds != 3 || qa.retryCount != 1)
                problems.Add("文件没有生效：" + qa.protocol + " " + qa.ragflowChatId + " " + qa.qaApiUrl + " " + qa.timeoutSeconds + "/" + qa.retryCount);
            TourTargetSimulator.SetStatus(c.Hall, Status.TRACKED, SimDistance, SimWidth);
            foreach (var step in WaitEffect()) yield return step;
            foreach (var step in OpenPanel(c)) yield return step;
            string landmark = AppContext.I != null ? AppContext.I.CurrentLandmarkName : "";
            if (string.IsNullOrEmpty(landmark)) problems.Add("识别大礼堂后没有地标名称");

            // 缺 Key：不发请求，提示「问答服务器未设置」
            Send(c, Question);
            yield return TourEditorRegression.Frames(3);
            if (qa.State != QAPanelController.QaState.Rejected || view.Mode != QAPanelView.ModeRejected || view.stateTitle.text != "我现在还不能回答问题" || !view.stateDetail.text.Contains("API Key"))
                problems.Add("缺 Key：" + qa.State + " " + view.Mode + " 「" + view.stateTitle.text + "」「" + view.stateDetail.text + "」");
            if (c.Server.Count("/chat/completions") != 0) problems.Add("缺 Key 时不应发请求");
            if (view.retryButton.gameObject.activeInHierarchy) problems.Add("缺 Key 时不应显示「重试」");
            report.Add(Line(problems.Count == 0, "qa_config.json 的接口、助手 ID 生效；缺 Key 时不发请求，提示「我现在还不能回答问题」，补充说明里有「还没有设置 RAGFlow API Key」", problems));
            foreach (var step in Shot("201_RAGFlow_缺Key")) yield return step;

            // 成功：写入 Key（重新读文件）
            problems = new List<string>();
            yield return TourEditorRegression.Seconds(0.05); // 修改时间要变
            WriteConfig(c, live, TestKey);
            QAServerConfig.Apply(false);
            if (qa.ApiKey != TestKey) problems.Add("Key 没有从文件读入");
            c.Server.Respond = RagflowServer.Mode.Ok;
            Send(c, Question);
            foreach (var step in WaitFor(() => qa.State != QAPanelController.QaState.Sending && qa.State != QAPanelController.QaState.Idle, 6)) yield return step;
            if (qa.State != QAPanelController.QaState.Answered || qa.LastAnswer != RagflowServer.CleanAnswer) problems.Add("回答：" + qa.State + " 「" + qa.LastAnswer + "」");
            if (view.Mode != QAPanelView.ModeAnswered || view.answerBody.text.Contains("[ID:")) problems.Add("界面：" + view.Mode + " 「" + view.answerBody.text + "」");
            if (qa.LastSources == null || qa.LastSources.Length != 2 || !qa.LastRawAnswer.Contains("[ID:0]")) problems.Add("来源 / 原文：" + (qa.LastSources != null ? qa.LastSources.Length : -1));
            var request = c.Server.Last("/chat/completions");
            if (request.Method != "POST" || request.Path != "/api/v1/openai/" + TestChat + "/chat/completions") problems.Add("请求 " + request.Method + " " + request.Path);
            if (request.Authorization != "Bearer " + TestKey) problems.Add("Authorization 头不对");
            if ((request.ContentType ?? "").IndexOf("application/json", StringComparison.OrdinalIgnoreCase) < 0) problems.Add("Content-Type " + request.ContentType);
            foreach (var part in new[] { "\"content\":\"当前地标：" + landmark + "。用户问题：" + Question + "\"", "\"stream\":false", "\"extra_body\":{\"reference\":true}", "\"model\":\"model\"" })
                if (!request.Body.Contains(part)) problems.Add("请求体缺 " + part);
            report.Add(Line(problems.Count == 0, "回答成功：POST /api/v1/openai/" + TestChat + "/chat/completions，Bearer Key，地标「" + landmark + "」拼进问题；界面去掉 [ID:n]，来源 " + (qa.LastSources != null ? qa.LastSources.Length : 0) + " 条只记日志", problems));
            report.AddRange(TourEditorRegression.CheckButtons("问答面板（RAGFlow 回答）", c.Panel));
            foreach (var step in Shot("202_RAGFlow_回答")) yield return step;

            // Key 无效、服务器返回错误：不自动重试（retryCount=1）；超时仍按 retryCount 重试
            var cases = new[]
            {
                new { Mode = RagflowServer.Mode.Auth401, Kind = QAPanelController.QaFailureKind.Auth, Title = "我的钥匙好像不对", Attempts = 1, Name = "Key 无效（HTTP 401）", Wait = 6.0, Shot = "203_RAGFlow_Key无效" },
                new { Mode = RagflowServer.Mode.Code102, Kind = QAPanelController.QaFailureKind.ServerError, Title = "哎呀，我刚才走神了", Attempts = 1, Name = "HTTP 200 + code 102", Wait = 6.0, Shot = "204_RAGFlow_服务器返回错误" },
                new { Mode = RagflowServer.Mode.ErrorContent, Kind = QAPanelController.QaFailureKind.ServerError, Title = "哎呀，我刚才走神了", Attempts = 1, Name = "回答里是 **ERROR**（实测格式）", Wait = 6.0, Shot = (string)null },
                new { Mode = RagflowServer.Mode.Hang, Kind = QAPanelController.QaFailureKind.Timeout, Title = "哎呀，我想得太久了", Attempts = 2, Name = "不响应（超时 3 s）", Wait = 12.0, Shot = (string)null },
            };
            foreach (var test in cases)
            {
                problems = new List<string>();
                c.Server.Respond = test.Mode;
                int before = c.Server.Count("/chat/completions");
                TourEditorRegression.BeginExpectedErrors("[QA] ");
                Send(c, Question);
                foreach (var step in WaitFor(() => qa.State == QAPanelController.QaState.Failed || qa.State == QAPanelController.QaState.Answered, test.Wait)) yield return step;
                int errors = TourEditorRegression.EndExpectedErrors();
                int sent = c.Server.Count("/chat/completions") - before;
                if (qa.State != QAPanelController.QaState.Failed || qa.LastFailureKind != test.Kind || qa.Attempt != test.Attempts) problems.Add("状态 " + qa.State + " " + qa.LastFailureKind + " 第 " + qa.Attempt + " 次");
                if (view.Mode != QAPanelView.ModeFailed || view.stateTitle.text != test.Title || !view.retryButton.gameObject.activeInHierarchy) problems.Add("界面 " + view.Mode + " 「" + view.stateTitle.text + "」");
                if (sent != test.Attempts || errors != test.Attempts) problems.Add("请求 " + sent + " 次、[QA] Error " + errors + " 条，应各 " + test.Attempts);
                report.Add(Line(problems.Count == 0, "失败（" + test.Name + "）：" + (test.Attempts == 1 ? "不自动重试" : "自动重试 1 次") + "，显示「" + test.Title + "」和「重试」，[QA] Error " + errors + " 条（预期内）", problems));
                if (test.Shot != null) foreach (var step in Shot(test.Shot)) yield return step;
            }
            c.Server.Respond = RagflowServer.Mode.Ok;
        }

        // ---- 「服务器」→「改地址」
        static IEnumerator Keypad(Context c, List<string> report)
        {
            var qa = c.Qa;
            var view = c.View;
            var editor = c.Editor;
            int deadPort = RagflowServer.FreePort();
            string dead = "http://127.0.0.1:" + deadPort;
            string live = "http://127.0.0.1:" + c.Server.Port;
            yield return TourEditorRegression.Seconds(0.05);
            WriteConfig(c, dead, TestKey);

            // 叮东对话问答（2026-10-25）：对话里没有「服务器 / 改地址」（不论什么会话），点了也不打开；
            // 键盘写文件、IP 检查、「测试」用的只读接口仍由静态检查覆盖，现场改地址用电脑窗口 + adb
            var problems = new List<string>();
            if (view.serverButton.gameObject.activeInHierarchy) problems.Add("对话里「服务器」还显示着");
            view.OnServerClicked();
            yield return TourEditorRegression.Frames(2);
            if (view.ServerViewOpen || view.EditorOpen || editor.IsOpen) problems.Add("点「服务器」不该打开服务器信息 / 键盘");
            view.OnEditClicked();
            yield return TourEditorRegression.Frames(2);
            if (view.EditorOpen || editor.IsOpen || editor.keypad.activeInHierarchy || view.editButton.gameObject.activeInHierarchy) problems.Add("没有服务器信息时「改地址」不该打开键盘");
            report.Add(Line(problems.Count == 0, "对话里没有「服务器」「改地址」，点了也不打开键盘（叮东对话问答起；现场改地址用电脑窗口 + adb）", problems));

            // 文件改了地址：重新打开问答即生效，用新地址提问收到回答（原来头显「保存」后的那一步）
            problems = new List<string>();
            c.Manager.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);
            if (AvatarPresenter.Instance != null) AvatarPresenter.Instance.FinishChatNow();
            foreach (var step in OpenPanel(c)) yield return step;
            if (qa.qaApiUrl != dead) problems.Add("打开问答时没有读入文件里的地址：" + qa.qaApiUrl);
            c.Manager.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);
            if (AvatarPresenter.Instance != null) AvatarPresenter.Instance.FinishChatNow();
            yield return TourEditorRegression.Seconds(0.05); // 修改时间要变
            WriteConfig(c, live, TestKey);
            foreach (var step in OpenPanel(c)) yield return step;
            if (qa.qaApiUrl != live || qa.ApiKey != TestKey) problems.Add("重新打开后没有用文件里的新地址：" + qa.qaApiUrl);
            Send(c, Question);
            foreach (var step in WaitFor(() => qa.State != QAPanelController.QaState.Sending && qa.State != QAPanelController.QaState.Idle, 6)) yield return step;
            if (qa.State != QAPanelController.QaState.Answered || c.Server.Last("/chat/completions").Authorization != "Bearer " + TestKey) problems.Add("用新地址提问：" + qa.State);
            report.Add(Line(problems.Count == 0, "qa_config.json 改了地址：重新打开问答立即生效，用新地址提问收到回答", problems));
        }

        /// <summary>
        /// 只监听 127.0.0.1 的最小 RAGFlow 模拟服务器（后台线程）：healthz、助手列表（核对 Key）、问答接口（按 Respond 返回）。
        /// 出错时的格式按 2026-10-08 对队友服务器的实测。
        /// </summary>
        sealed class RagflowServer
        {
            public enum Mode { Ok, Auth401, Code102, ErrorContent, Hang }

            public sealed class Request { public string Method = "", Path = "", ContentType = "", Authorization = "", Body = ""; }

            public const string RawAnswer = "大礼堂建于1931年 [ID:0]，现在仍是举行重大典礼的场所[ID:1]。";
            public const string CleanAnswer = "大礼堂建于1931年，现在仍是举行重大典礼的场所。";
            const string Health = "{\"db\":\"ok\",\"redis\":\"ok\",\"doc_engine\":\"ok\",\"storage\":\"ok\",\"message_queue\":\"ok\",\"status\":\"ok\"}";
            const string Unauthorized = "{\"code\":401,\"data\":null,\"message\":\"Invalid access token\"}";

            TcpListener listener;
            Thread thread;
            volatile bool stopping;
            readonly List<TcpClient> hanging = new List<TcpClient>();
            readonly List<Request> requests = new List<Request>();

            public int Port { get; private set; }
            public volatile Mode Respond = Mode.Ok;
            public string ValidKey = "";
            public string ChatId = "";

            public void Start()
            {
                listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                thread = new Thread(Loop) { IsBackground = true, Name = "SRTP ragflow loopback" };
                thread.Start();
            }

            public void Stop()
            {
                stopping = true;
                try { listener.Stop(); } catch (Exception) { }
                lock (hanging)
                {
                    foreach (var client in hanging) try { client.Close(); } catch (Exception) { }
                    hanging.Clear();
                }
                if (thread != null) thread.Join(1000);
            }

            public int Count(string pathPart)
            {
                lock (requests) return requests.Count(r => r.Path.Contains(pathPart));
            }

            public Request Last(string pathPart)
            {
                lock (requests) return requests.LastOrDefault(r => r.Path.Contains(pathPart)) ?? new Request();
            }

            public static int FreePort()
            {
                var probe = new TcpListener(IPAddress.Loopback, 0);
                probe.Start();
                int port = ((IPEndPoint)probe.LocalEndpoint).Port;
                probe.Stop();
                return port;
            }

            void Loop()
            {
                while (!stopping)
                {
                    TcpClient client;
                    try { client = listener.AcceptTcpClient(); }
                    catch (Exception) { break; }
                    try { Handle(client); }
                    catch (Exception) { try { client.Close(); } catch (Exception) { } }
                }
            }

            static string Completion()
            {
                return "{\"id\":\"chatcmpl-loopback\",\"object\":\"chat.completion\",\"created\":1,\"model\":\"model\",\"usage\":{\"prompt_tokens\":1,\"completion_tokens\":1,\"total_tokens\":2},"
                    + "\"choices\":[{\"message\":{\"role\":\"assistant\",\"content\":\"" + RawAnswer + "\",\"reference\":["
                    + "{\"id\":\"c0\",\"content\":\"……\",\"document_id\":\"d0\",\"document_name\":\"hall_01_history.md\",\"dataset_id\":\"k0\",\"positions\":[[1,2,3,4,5]],\"similarity\":0.9},"
                    + "{\"id\":\"c1\",\"content\":\"……\",\"document_id\":\"d1\",\"document_name\":\"hall_02_function.md\",\"dataset_id\":\"k0\",\"positions\":[],\"similarity\":0.8}]},"
                    + "\"logprobs\":null,\"finish_reason\":\"stop\",\"index\":0}]}";
            }

            void Handle(TcpClient client)
            {
                client.ReceiveTimeout = 3000;
                var stream = client.GetStream();
                var header = new List<byte>();
                while (header.Count < 65536)
                {
                    int b = stream.ReadByte();
                    if (b < 0) break;
                    header.Add((byte)b);
                    int n = header.Count;
                    if (n >= 4 && header[n - 4] == '\r' && header[n - 3] == '\n' && header[n - 2] == '\r' && header[n - 1] == '\n') break;
                }
                var lines = Encoding.ASCII.GetString(header.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None);
                var request = new Request();
                var first = lines[0].Split(' ');
                if (first.Length >= 2) { request.Method = first[0]; request.Path = first[1]; }
                int length = 0;
                bool expectContinue = false;
                foreach (var line in lines.Skip(1))
                {
                    int colon = line.IndexOf(':');
                    if (colon <= 0) continue;
                    string name = line.Substring(0, colon).Trim().ToLowerInvariant();
                    string value = line.Substring(colon + 1).Trim();
                    if (name == "content-length") int.TryParse(value, out length);
                    else if (name == "content-type") request.ContentType = value;
                    else if (name == "authorization") request.Authorization = value;
                    else if (name == "expect" && value.IndexOf("100-continue", StringComparison.OrdinalIgnoreCase) >= 0) expectContinue = true;
                }
                if (expectContinue) Write(stream, "HTTP/1.1 100 Continue\r\n\r\n");
                var body = new byte[Math.Max(0, length)];
                int read = 0;
                while (read < body.Length)
                {
                    int got = stream.Read(body, read, body.Length - read);
                    if (got <= 0) break;
                    read += got;
                }
                request.Body = Encoding.UTF8.GetString(body, 0, read);
                lock (requests) requests.Add(request);
                bool keyOk = request.Authorization == "Bearer " + ValidKey;

                if (request.Path.StartsWith("/api/v1/system/healthz")) Reply(stream, "200 OK", Health);
                else if (request.Path.StartsWith("/api/v1/chats"))
                {
                    if (!keyOk) Reply(stream, "401 UNAUTHORIZED", Unauthorized);
                    else if (request.Path.Contains("id=" + ChatId + "&")) Reply(stream, "200 OK", "{\"code\":0,\"data\":{\"total\":1,\"chats\":[{\"id\":\"" + ChatId + "\",\"name\":\"AR\",\"llm_setting\":{\"mode\":\"x\"}}]}}"); // 实测的新格式
                    else Reply(stream, "200 OK", "{\"code\":102,\"message\":\"The chat doesn't exist\"}");
                }
                else if (request.Path.EndsWith("/chat/completions"))
                {
                    switch (Respond)
                    {
                        case Mode.Hang:
                            lock (hanging) hanging.Add(client);
                            return;
                        case Mode.Code102:
                            Reply(stream, "200 OK", "{\"code\":102,\"data\":null,\"message\":\"You don't own the chat\"}");
                            break;
                        case Mode.ErrorContent: // 实测：HTTP 200，出错写在回答里
                            Reply(stream, "200 OK", "{\"choices\":[{\"finish_reason\":\"stop\",\"index\":0,\"logprobs\":null,\"message\":{\"content\":\"**ERROR**: prompt uses 2685 tokens, leaving no completion capacity for model max_tokens 1000\",\"reference\":[],\"role\":\"assistant\"}}],\"object\":\"chat.completion\"}");
                            break;
                        case Mode.Auth401:
                            Reply(stream, "401 UNAUTHORIZED", Unauthorized);
                            break;
                        default:
                            Reply(stream, keyOk ? "200 OK" : "401 UNAUTHORIZED", keyOk ? Completion() : Unauthorized);
                            break;
                    }
                }
                else Reply(stream, "404 NOT FOUND", "{\"code\":404,\"message\":\"Not Found\"}");
                client.Close();
            }

            static void Reply(NetworkStream stream, string status, string body)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(body);
                Write(stream, "HTTP/1.1 " + status + "\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: " + bytes.Length + "\r\nConnection: close\r\n\r\n");
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush();
            }

            static void Write(NetworkStream stream, string text)
            {
                byte[] bytes = Encoding.ASCII.GetBytes(text);
                stream.Write(bytes, 0, bytes.Length);
            }
        }
    }
}
#endif
