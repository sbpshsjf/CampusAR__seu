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
    /// C 组 AI 追问改由 DeepSeek 直连生成（2026-10-18，计划 docs/superpowers/plans/2026-10-18-DeepSeek追问.md）的检查。
    /// 与 TourABCChecks 同一个类（分部），复用它的辅助函数；例程名以「ABC DeepSeek」开头，在 Register() 末尾注册。
    /// </summary>
    static partial class TourABCChecks
    {
        // ---------------------------------------------------------------- 任务 2：追问知识库

        static string Sha256Hex(byte[] bytes)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        static List<string> KnowledgeRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            FollowupKnowledge.Reload();
            var kb = FollowupKnowledge.Load();
            var asset = Resources.Load<TextAsset>(FollowupKnowledge.ResourcePath);
            if (kb == null || asset == null) { lines.Add(Line(false, "DeepSeek 追问知识库", new[] { "找不到 Resources/" + FollowupKnowledge.ResourcePath + ".json" })); return lines; }
            problems.AddRange(kb.Validate());
            if (kb.KbVersion != "2026-10-18.3") problems.Add("kbVersion = " + kb.KbVersion); // 终审小问题 7：qian_08 改写后重新打包
            if (kb.Sha256 != Sha256Hex(asset.bytes)) problems.Add("Sha256 不是 TextAsset 字节的 SHA-256");
            foreach (string id in PlaceIds)
                if (kb.ChunksOf(id).Count < 1) problems.Add(id + " 没有片段");
            var door = kb.ChunksOf("seu_door_01");
            if (!door.Any(c => c.doc.StartsWith("global_06"))) problems.Add("大门缺 global_06");
            if (!door.Any(c => c.doc.StartsWith("global_08"))) problems.Add("大门缺 global_08");
            if (!kb.ChunksOf("seu_mei_01").Any(c => c.doc.StartsWith("global_08"))) problems.Add("梅庵缺 global_08");
            if (!kb.ChunksOf("seu_qian_01").All(c => c.doc.StartsWith("qian_"))) problems.Add("前工院混进了别的地点的文档");
            if (!kb.ChunksOf("seu_dlt_01").All(c => c.doc.StartsWith("dlt_"))) problems.Add("大礼堂混进了别的地点的文档");
            if (kb.ChunksOf("nowhere").Count != 0) problems.Add("不认识的地点应返回空表");
            var banned = new[] { "AR 导览系统覆盖范围", "必须从东门", "7日内", "7 日内", "中央大学时期前工院" }; // 终审 3：沈国尧写的是 1951 年前后的南京大学时期
            foreach (string id in PlaceIds)
                foreach (var c in kb.ChunksOf(id))
                {
                    foreach (string b in banned) if (c.text.Contains(b)) problems.Add(c.id + " 含「" + b + "」");
                    if (c.text.Length > 1200) problems.Add(c.id + " 超过 1200 字（" + c.text.Length + "）");
                }
            // 终审小问题 7：qian_08 整段都出自沈国尧的回忆，「据沈国尧回忆」放在答句开头
            var qian08 = kb.ChunksOf("seu_qian_01").Where(c => c.doc == "qian_08_翻建.md").ToList();
            if (qian08.Count != 1 || !qian08[0].text.Contains("答：据沈国尧回忆，")) problems.Add("qian_08 的答句应以「据沈国尧回忆，」开头");
            lines.Add(Line(problems.Count == 0, "DeepSeek 追问知识库：校验通过、版本 2026-10-18.3、SHA 对得上，四站都有片段，global 挂对地点，没有残留句、作废政策和超长片段，qian_08 以「据沈国尧回忆」开头", problems));

            // 终审小问题 7：处理记录.md 按文件名排序，「同上」会指到别的文件（qian_03 指到了 mei_18），每行都要写明理由
            problems = new List<string>();
            string kbDir = System.IO.Path.Combine(System.IO.Directory.GetCurrentDirectory(), "ResearchTools/followup_kb");
            string record = System.IO.Path.Combine(kbDir, "处理记录.md");
            if (!System.IO.File.Exists(record)) problems.Add("找不到 ResearchTools/followup_kb/处理记录.md");
            else
                foreach (string row in System.IO.File.ReadAllLines(record, System.Text.Encoding.UTF8))
                {
                    var cells = row.Split('|'); // | 原文件 | SHA-256 前 8 位 | 去向 | 处理 | 理由 | 出处 |
                    if (cells.Length == 8 && cells[5].Trim().StartsWith("同上")) problems.Add(cells[1].Trim() + " 的理由写成了「同上」");
                }
            string qian08Md = System.IO.Path.Combine(kbDir, "qian_08_翻建.md");
            if (!System.IO.File.Exists(qian08Md) || !System.IO.File.ReadAllText(qian08Md, System.Text.Encoding.UTF8).Contains("\n答：据沈国尧回忆，")) problems.Add("qian_08_翻建.md 的答句应以「据沈国尧回忆，」开头");
            lines.Add(Line(problems.Count == 0, "DeepSeek 追问知识库源文件：处理记录.md 每行写明理由、不用「同上」，qian_08_翻建.md 以「据沈国尧回忆」开头", problems));

            problems = new List<string>();
            Func<string, FollowupKnowledge> parse = json => FollowupKnowledge.FromJson(json);
            const string ok = "{\"id\":\"a#1\",\"doc\":\"a.md\",\"text\":\"甲\"}";
            var cases = new Dictionary<string, string>
            {
                { "id 重复", "{\"kbVersion\":\"t\",\"places\":[{\"placeId\":\"seu_door_01\",\"chunks\":[" + ok + "," + ok + "]}" + RestPlaces() + "]}" },
                { "正文为空", "{\"kbVersion\":\"t\",\"places\":[{\"placeId\":\"seu_door_01\",\"chunks\":[{\"id\":\"a#1\",\"doc\":\"a.md\",\"text\":\" \"}]}" + RestPlaces() + "]}" },
                { "0 个片段", "{\"kbVersion\":\"t\",\"places\":[{\"placeId\":\"seu_door_01\",\"chunks\":[]}" + RestPlaces() + "]}" },
                { "kbVersion", "{\"places\":[{\"placeId\":\"seu_door_01\",\"chunks\":[" + ok + "]}" + RestPlaces() + "]}" },
            };
            foreach (var kv in cases)
            {
                var errors = parse(kv.Value).Validate();
                if (!errors.Any(e => e.Contains(kv.Key))) problems.Add("坏知识库「" + kv.Key + "」没报出：" + string.Join("；", errors.ToArray()));
            }
            if (parse("{\"kbVersion\":\"t\",\"places\":[{\"placeId\":\"seu_door_01\",\"chunks\":[" + ok + "]}" + RestPlaces() + "]}").Validate().Count != 0) problems.Add("正常的小知识库不该报错");
            lines.Add(Line(problems.Count == 0, "DeepSeek 追问知识库：id 重复、正文为空、某站 0 个片段、缺 kbVersion 都能报出", problems));
            return lines;
        }

        // ---------------------------------------------------------------- 任务 3：qa_config.json 的 DeepSeek 字段、Key 打码

        static QAServerConfig.Result ResolveFile(string json)
        {
            return QAServerConfig.Resolve("http://h:1", 60, 0, QAPanelController.QaProtocol.Ragflow, "chat", json);
        }

        static List<string> DeepseekConfigRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            // 头显现状：只有问答的四项（Review Focus 1）
            var r = ResolveFile("{\"qaApiUrl\":\"http://10.0.0.2:9380\",\"protocol\":\"ragflow\",\"chatId\":\"c1\",\"apiKey\":\"ragflow-k1\"}");
            if (r.followupBackend != QAServerConfig.FollowupBackend.Deepseek) problems.Add("没写 followupBackend 时应默认 DeepSeek：" + r.followupBackend);
            if (r.deepseekApiKey != "" || r.deepseekModel != "deepseek-flash" || r.deepseekBaseUrl != "https://api.deepseek.com") problems.Add("默认值不对：model=" + r.deepseekModel + " base=" + r.deepseekBaseUrl + " keyLen=" + r.deepseekApiKey.Length);
            if (r.applied.Any(a => a.StartsWith("deepseek") || a == "followupBackend")) problems.Add("没写的新字段不该算生效：" + string.Join(",", r.applied.ToArray()));
            if (r.apiKey != "ragflow-k1" || r.url != "http://10.0.0.2:9380") problems.Add("问答的项受了影响");
            lines.Add(Line(problems.Count == 0, "DeepSeek 配置：头显现状（只有问答四项）→ 后端 DeepSeek、Key 空、模型 deepseek-flash、地址 https://api.deepseek.com，问答照旧", problems));

            problems = new List<string>();
            if (ResolveFile("{\"followupBackend\":\"RAGFlow\"}").followupBackend != QAServerConfig.FollowupBackend.Ragflow) problems.Add("RAGFlow（大小写）应生效");
            r = ResolveFile("{\"followupBackend\":\"x\"}");
            if (r.followupBackend != QAServerConfig.FollowupBackend.Deepseek || !r.problems.Any(p => p.Contains("followupBackend"))) problems.Add("followupBackend 写错应报出并保持 DeepSeek");
            if (ResolveFile("{\"deepseekModel\":\"deepseek-v4-pro\"}").deepseekModel != "deepseek-v4-pro") problems.Add("deepseek-v4-pro 应生效");
            r = ResolveFile("{\"deepseekModel\":\"bad model!\"}");
            if (r.deepseekModel != "deepseek-flash" || !r.problems.Any(p => p.Contains("deepseekModel"))) problems.Add("模型名写错应报出并用默认");
            foreach (string bad in new[] { "sk-0123456789abcdef0123456789abcdef", "gpt-4o" }) // 终审 2：Key 误贴进模型框时不能当模型名收下，说明里也不带原值
            {
                r = ResolveFile("{\"deepseekModel\":\"" + bad + "\"}");
                if (r.deepseekModel != "deepseek-flash" || !r.problems.Any(pr => pr.Contains("deepseekModel"))) problems.Add("模型名 " + bad.Substring(0, 4) + "… 应拒收并用默认");
                if (r.problems.Any(pr => pr.Contains(bad))) problems.Add("拒收说明里出现了模型框的原值");
            }
            if (ResolveFile("{\"deepseekModel\":\"DeepSeek-V4-Pro\"}").deepseekModel != "DeepSeek-V4-Pro") problems.Add("deepseek 开头（不分大小写）应生效");
            if (ResolveFile("{\"deepseekBaseUrl\":\"http://127.0.0.1:5/deepseek\"}").deepseekBaseUrl != "http://127.0.0.1:5/deepseek") problems.Add("本机测试地址应生效");
            r = ResolveFile("{\"deepseekBaseUrl\":\"ftp://x\"}");
            if (r.deepseekBaseUrl != "https://api.deepseek.com" || !r.problems.Any(p => p.Contains("deepseekBaseUrl"))) problems.Add("ftp 地址应报出并用默认");
            lines.Add(Line(problems.Count == 0, "DeepSeek 配置：followupBackend、deepseekModel、deepseekBaseUrl 写对生效，写错报出并保持默认", problems));

            // Key：首尾空白去掉，中间空格或引号拒收，说明里不带原文（Review Focus 4）
            problems = new List<string>();
            r = ResolveFile("{\"deepseekApiKey\":\" sk-test-123\\n\"}");
            if (r.deepseekApiKey != "sk-test-123") problems.Add("首尾空白没去掉：长度 " + r.deepseekApiKey.Length);
            r = ResolveFile("{\"deepseekApiKey\":\"sk-a b\"}");
            if (r.deepseekApiKey != "" || !r.problems.Contains("deepseekApiKey 为空或含有空格、引号（已忽略）")) problems.Add("中间有空格应拒收：" + string.Join("；", r.problems.ToArray()));
            if (r.problems.Any(p => p.Contains("sk-a"))) problems.Add("拒收说明里出现了 Key 原文");
            r = ResolveFile("{\"deepseekApiKey\":\"sk-q\\\"x\"}");
            if (r.deepseekApiKey != "") problems.Add("带引号应拒收");
            lines.Add(Line(problems.Count == 0, "DeepSeek 配置：Key 去掉首尾空白，中间有空格或引号就拒收，说明里不带 Key 原文", problems));

            problems = new List<string>();
            const string existing = "{\"qaApiUrl\":\"http://10.0.0.2:9380\",\"protocol\":\"ragflow\",\"chatId\":\"c1\",\"followupChatId\":\"f1\",\"apiKey\":\"ragflow-k1\",\"timeoutSeconds\":90}";
            r = ResolveFile(QAServerConfig.WithDeepseek(existing, "deepseek", "sk-new", "deepseek-flash"));
            if (r.url != "http://10.0.0.2:9380" || r.apiKey != "ragflow-k1" || r.chatId != "c1" || r.followupChatId != "f1" || r.timeoutSeconds != 90) problems.Add("WithDeepseek 动了问答的项");
            if (r.deepseekApiKey != "sk-new" || r.followupBackend != QAServerConfig.FollowupBackend.Deepseek || !r.applied.Contains("followupBackend")) problems.Add("WithDeepseek 没写进 DeepSeek 的项");
            var before = ResolveFile(existing);
            var same = ResolveFile(QAServerConfig.WithDeepseek(existing, null, null, null));
            if (same.url != before.url || same.apiKey != before.apiKey || same.followupChatId != before.followupChatId || same.deepseekApiKey != before.deepseekApiKey || same.applied.Count != before.applied.Count) problems.Add("参数全 null 时应原样");
            string withKey = QAServerConfig.WithDeepseek(existing, null, "sk-new", null);
            if (ResolveFile(QAServerConfig.WithDeepseek(withKey, null, "", null)).deepseekApiKey != "" || QAServerConfig.WithDeepseek(withKey, null, "", null).Contains("deepseekApiKey")) problems.Add("Key 传空串应去掉这一项");
            var moved = ResolveFile(QAServerConfig.WithUrl(QAServerConfig.WithDeepseek(existing, "deepseek", "sk-new", "deepseek-v4-pro"), "http://1.2.3.4:9380")); // 头显上「改地址」
            if (moved.url != "http://1.2.3.4:9380" || moved.deepseekApiKey != "sk-new" || moved.deepseekModel != "deepseek-v4-pro" || !moved.applied.Contains("followupBackend")) problems.Add("头显上改地址（WithUrl）应保留 DeepSeek 三项");
            string composed = QAServerConfig.WithDeepseek(existing, "ragflow", "sk-new", "deepseek-v4-pro");
            var order = new[] { "qaApiUrl", "protocol", "chatId", "followupChatId", "apiKey", "followupBackend", "deepseekModel", "deepseekApiKey", "timeoutSeconds" };
            int last = -1;
            foreach (string k in order)
            {
                int at = composed.IndexOf("\"" + k + "\"", StringComparison.Ordinal);
                if (at < 0 || at < last) { problems.Add("Compose 顺序不对（" + k + "）：" + composed.Replace("\n", " ").Replace("sk-new", "***")); break; }
                last = at;
            }
            // 终审小问题 3：SaveDeepseek 运行时没人调用，原文件 JSON 写坏时 WithDeepseek 会丢掉原有内容 → 删掉，App 里不写 DeepSeek 项
            if (typeof(QAServerConfig).GetMethod("SaveDeepseek") != null) problems.Add("QAServerConfig.SaveDeepseek 应删掉");
            lines.Add(Line(problems.Count == 0, "DeepSeek 配置：WithDeepseek 只改 DeepSeek 三项（null 不动、空串去掉），其他项原样，写出顺序固定；App 里没有 SaveDeepseek", problems));

            problems = new List<string>();
            string masked = QAServerConfig.Masked("{\"apiKey\":\"ragflow-abcdef123456\",\"deepseekApiKey\":\"sk-abcdef123456\"}");
            if (masked.Contains("ragflow-abcdef123456") || masked.Contains("sk-abcdef123456")) problems.Add("Masked 里出现了 Key 原文");
            if (!masked.Contains("\"deepseekApiKey\"") || !masked.Contains("\"apiKey\"")) problems.Add("Masked 应保留字段名：" + masked);
            if (!QAServerConfig.Masked("{坏").StartsWith("（不是合法的 JSON")) problems.Add("坏 JSON 应给出说明");
            var described = new[]
            {
                QAServerConfig.DescribeFollowup(ResolveFile("{\"deepseekApiKey\":\"sk-1\"}")),
                QAServerConfig.DescribeFollowup(ResolveFile("{}")),
                QAServerConfig.DescribeFollowup(ResolveFile("{\"followupBackend\":\"ragflow\",\"followupChatId\":\"abcdef12\"}")),
            };
            if (described[0] != "DeepSeek（deepseek-flash，Key 已设置）") problems.Add("有 Key：" + described[0]);
            if (described[1] != "DeepSeek（deepseek-flash，Key 未设置）") problems.Add("没 Key：" + described[1]);
            if (!described[2].StartsWith("RAGFlow「AR追问」（助手 abcd...")) problems.Add("RAGFlow：" + described[2]);
            var missing = MissingGlyphs(described.Concat(new[] { "deepseekApiKey 为空或含有空格、引号（已忽略）", "followupBackend 应为 deepseek 或 ragflow：" }));
            if (missing.Count > 0) problems.Add("Full 字体缺字：" + string.Join("", missing.ToArray()));
            lines.Add(Line(problems.Count == 0, "DeepSeek 配置：Masked 不露两个 Key，DescribeFollowup 三种写法，新文字都在 Full 字体里", problems));
            return lines;
        }

        // ---------------------------------------------------------------- 任务 4：DeepseekProtocol、依据与来源规则

        [Serializable] sealed class DsMessage { public string role, content; }
        [Serializable] sealed class DsType { public string type; }
        [Serializable] sealed class DsRequest { public string model; public DsMessage[] messages; public bool stream = true; public int max_tokens; public float temperature; public DsType thinking; public DsType response_format; }

        static string DsBody(string contentJson, string finish = "stop")
        {
            return "{\"id\":\"x\",\"object\":\"chat.completion\",\"model\":\"deepseek-flash\",\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":" + contentJson
                + "},\"finish_reason\":\"" + finish + "\"}],\"usage\":{\"prompt_tokens\":10,\"completion_tokens\":5,\"total_tokens\":15,\"prompt_cache_hit_tokens\":3,\"prompt_cache_miss_tokens\":7}}";
        }

        static List<string> DeepseekProtocolRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var asset = Resources.Load<TextAsset>(DeepseekProtocol.PromptResourcePath);
            string template = DeepseekProtocol.PromptTemplate ?? "";
            int placeholders = template.Split(new[] { DeepseekProtocol.ChunksPlaceholder }, StringSplitOptions.None).Length - 1;
            if (asset == null) problems.Add("找不到 Resources/" + DeepseekProtocol.PromptResourcePath + ".txt");
            if (placeholders != 1) problems.Add("{片段列表} 出现了 " + placeholders + " 次");
            if (!template.Contains("json")) problems.Add("提示词里没有 json 字样（DeepSeek JSON 模式要求）");
            if (!System.Text.RegularExpressions.Regex.IsMatch(DeepseekProtocol.PromptVersion ?? "", "^ds-[0-9a-f]{8}$")) problems.Add("PromptVersion = " + DeepseekProtocol.PromptVersion);
            if (asset != null && DeepseekProtocol.PromptSha256 != Sha256Hex(asset.bytes)) problems.Add("PromptSha256 不是 TextAsset 字节的 SHA-256");
            var two = new List<KbChunk> { new KbChunk { id = "a#1", doc = "a.md", text = "甲" }, new KbChunk { id = "b#1", doc = "b.md", text = "乙" } };
            if (DeepseekProtocol.ChunkList(two) != "[片段1]（a.md）甲\n[片段2]（b.md）乙") problems.Add("ChunkList：" + DeepseekProtocol.ChunkList(two));
            if (DeepseekProtocol.ChunkList(new List<KbChunk>()) != "（本站没有资料片段）") problems.Add("空表：" + DeepseekProtocol.ChunkList(new List<KbChunk>()));
            string system = DeepseekProtocol.SystemPrompt(two);
            if (system.Contains(DeepseekProtocol.ChunksPlaceholder) || !system.Contains(DeepseekProtocol.ChunkList(two))) problems.Add("SystemPrompt 没把片段列表填进去");
            lines.Add(Line(problems.Count == 0, "DeepSeek 协议：提示词文件只有一个 {片段列表}、含 json，版本号 ds-<8 位>，片段从 1 编号「[片段i]（文档）正文」", problems));

            problems = new List<string>();
            var request = JsonUtility.FromJson<DsRequest>(DeepseekProtocol.RequestJson("deepseek-flash", "系统", "用户\"引号\"\n第二行"));
            if (request == null || request.model != "deepseek-flash") problems.Add("model 不对");
            else
            {
                if (request.messages == null || request.messages.Length != 2 || request.messages[0].role != "system" || request.messages[0].content != "系统"
                    || request.messages[1].role != "user" || request.messages[1].content != "用户\"引号\"\n第二行") problems.Add("messages 不对");
                if (request.stream || request.max_tokens != 400 || Mathf.Abs(request.temperature - 0.7f) > 1e-4f) problems.Add("stream / max_tokens / temperature 不对");
                if (request.thinking == null || request.thinking.type != "disabled") problems.Add("没有关掉思考模式");
                if (request.response_format == null || request.response_format.type != "json_object") problems.Add("没有 JSON 模式");
            }
            if (DeepseekProtocol.CompletionsUrl("https://api.deepseek.com/") != "https://api.deepseek.com/chat/completions") problems.Add("CompletionsUrl：" + DeepseekProtocol.CompletionsUrl("https://api.deepseek.com/"));
            if (DeepseekProtocol.BalanceUrl("http://127.0.0.1:9/deepseek") != "http://127.0.0.1:9/deepseek/user/balance") problems.Add("BalanceUrl：" + DeepseekProtocol.BalanceUrl("http://127.0.0.1:9/deepseek"));
            lines.Add(Line(problems.Count == 0, "DeepSeek 协议：请求体（model、system + user、stream false、max_tokens 400、temperature 0.7、关思考、JSON 模式），两个地址", problems));

            problems = new List<string>();
            var p = DeepseekProtocol.Parse(DsBody("\"{\\\"status\\\":\\\"none\\\"}\""));
            if (p.outcome != DeepseekProtocol.Outcome.Answer || p.content != "{\"status\":\"none\"}" || p.finishReason != "stop" || p.promptTokens != 10 || p.cacheHitTokens != 3 || p.completionTokens != 5)
                problems.Add("正常返回：" + p.outcome + " " + p.content + " " + p.finishReason + " " + p.promptTokens + "/" + p.cacheHitTokens + "/" + p.completionTokens);
            p = DeepseekProtocol.Parse(DsBody("null,\"reasoning_content\":\"想了一下\""));
            if (p.outcome != DeepseekProtocol.Outcome.Empty) problems.Add("content 为 null、只有 reasoning_content 应为 Empty：" + p.outcome);
            if (DeepseekProtocol.Parse("{\"choices\":[]}").outcome != DeepseekProtocol.Outcome.BadResponse) problems.Add("choices 为空应为 BadResponse");
            if (DeepseekProtocol.Parse("<html>").outcome != DeepseekProtocol.Outcome.BadResponse) problems.Add("不是 JSON 应为 BadResponse");
            lines.Add(Line(problems.Count == 0, "DeepSeek 协议：返回能取出正文、finish_reason 和三个 token 数；只有 reasoning_content → Empty；choices 空或不是 JSON → BadResponse", problems));

            problems = new List<string>();
            var con = UnityEngine.Networking.UnityWebRequest.Result.ConnectionError;
            var pro = UnityEngine.Networking.UnityWebRequest.Result.ProtocolError;
            var expect = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>(DeepseekProtocol.ErrorFor(con, 0, "Request timeout"), "timeout"),
                new KeyValuePair<string, string>(DeepseekProtocol.ErrorFor(con, 0, "Cannot resolve destination host"), "network"),
                new KeyValuePair<string, string>(DeepseekProtocol.ErrorFor(pro, 400, ""), "bad_request"),
                new KeyValuePair<string, string>(DeepseekProtocol.ErrorFor(pro, 422, ""), "bad_request"),
                new KeyValuePair<string, string>(DeepseekProtocol.ErrorFor(pro, 401, ""), "auth"),
                new KeyValuePair<string, string>(DeepseekProtocol.ErrorFor(pro, 402, ""), "balance"),
                new KeyValuePair<string, string>(DeepseekProtocol.ErrorFor(pro, 429, ""), "rate_limit"),
                new KeyValuePair<string, string>(DeepseekProtocol.ErrorFor(pro, 500, ""), "server_error"),
                new KeyValuePair<string, string>(DeepseekProtocol.ErrorFor(pro, 503, ""), "server_error"),
                new KeyValuePair<string, string>(DeepseekProtocol.ErrorFor(pro, 418, ""), "http_418"),
                new KeyValuePair<string, string>(DeepseekProtocol.ErrorFor(UnityEngine.Networking.UnityWebRequest.Result.DataProcessingError, 200, "Data Processing Error, see Download Handler error"), "bad_response"), // 终审小问题 6
            };
            foreach (var kv in expect) if (kv.Key != kv.Value) problems.Add("应为 " + kv.Value + "，实际 " + kv.Key);
            var sources = DeepseekProtocol.AsSources(two);
            if (sources.Length != 2 || sources[1].id != "b#1" || sources[1].document_name != "b.md" || sources[1].content != "乙") problems.Add("AsSources 对不上");
            lines.Add(Line(problems.Count == 0, "DeepSeek 协议：超时 / 断网 / 400 / 422 / 401 / 402 / 429 / 500 / 503 / 其他码 / 下载处理出错（200 → bad_response）的细分，片段 → Source", problems));
            return lines;
        }

        static List<string> DeepseekVerifyRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var reference = new[]
            {
                new RagflowProtocol.Source { id = "dlt_01#1", document_name = "dlt_01.md" },
                new RagflowProtocol.Source { id = "dlt_02#1", document_name = "dlt_02.md" },
                new RagflowProtocol.Source { id = "dlt_03#1", document_name = "dlt_03.md" },
            };
            var turns = new List<DialogTurn> { new DialogTurn { TurnId = "T1", Question = "大礼堂是谁设计的", Outcome = "answered", Answer = "公和洋行", PresentedChars = 4 } };
            var config = ResearchConfig.Load();
            var pars = new ResearchParameters();
            var asked = new[] { "大礼堂是谁设计的" };
            Func<string, FollowupProtocol.Result> parse = json =>
            {
                FollowupProtocol.Result result;
                string error;
                return FollowupProtocol.TryParse(json, out result, out error) ? result : null;
            };
            Func<string, FollowupProtocol.Verdict> verify = json => FollowupProtocol.Verify(parse(json), reference, config, "seu_dlt_01", turns, asked, pars, FollowupProtocol.SourceRule.Deepseek);
            Func<string, string, string> ok = (sources, basis) => "{\"status\":\"ok\",\"question\":\"大礼堂的穹顶用了多少铜\",\"continues\":\"T1\"" + (basis != null ? ",\"basis\":\"" + basis + "\"" : "") + ",\"newPoints\":[\"测试\"],\"sources\":" + sources + "}";

            var r = parse(ok("[1]", "MIXED"));
            if (r == null || r.Basis != "mixed" || r.BasisInferred) problems.Add("MIXED 应读成 mixed、不是推断");
            r = parse(ok("[2]", null));
            if (r == null || r.Basis != "kb" || !r.BasisInferred) problems.Add("缺 basis、有来源 → kb（推断）");
            r = parse(ok("[]", null));
            if (r == null || r.Basis != "model" || !r.BasisInferred) problems.Add("缺 basis、没来源 → model（推断）");
            r = parse(ok("[]", "web"));
            if (r == null || r.Basis != "model" || !r.BasisInferred) problems.Add("basis 写成 web → 按来源推断");
            lines.Add(Line(problems.Count == 0, "DeepSeek 核对：basis 读 kb / model / mixed（不分大小写），缺了或写错时按来源推断并标出", problems));

            problems = new List<string>();
            var v = verify(ok("[]", "model"));
            if (!v.Qualified || v.Cited.Length != 0 || v.Basis != "model") problems.Add("[]（model）应合格、没有被引：" + v.Reason);
            v = verify(ok("[1,3]", "kb"));
            if (!v.Qualified || string.Join(",", v.SourceDocs) != "dlt_01.md,dlt_03.md" || v.Cited.Length != 2) problems.Add("[1,3] → dlt_01、dlt_03：" + v.Reason + " " + string.Join(",", v.SourceDocs));
            foreach (string bad in new[] { "[0]", "[4]" })
            {
                v = verify(ok(bad, "kb"));
                if (v.Qualified || v.Reason != SupportRules.SourceCheckFailed) problems.Add(bad + " 应 source_check_failed：" + v.Reason);
            }
            v = verify(ok("[3,3]", "kb"));
            if (!v.Qualified || string.Join(",", v.SourceDocs) != "dlt_03.md" || v.Cited.Length != 1) problems.Add("[3,3] 只算一次：" + string.Join(",", v.SourceDocs));
            v = verify(ok("[\"片段2\"]", "kb"));
            if (!v.Qualified || string.Join(",", v.SourceDocs) != "dlt_02.md") problems.Add("[\"片段2\"] 应取出 2：" + v.Reason + " " + string.Join(",", v.SourceDocs));
            v = verify(ok("[1]", "kb").Replace("\"T1\"", "\"T9\""));
            if (v.Reason != SupportRules.IdentityCheckFailed) problems.Add("T9 应 identity_check_failed：" + v.Reason);
            v = verify(ok("[1]", "kb").Replace("大礼堂的穹顶用了多少铜", "大礼堂是谁设计的"));
            if (v.Reason != SupportRules.DuplicateRisk) problems.Add("与已问相同应 duplicate_risk：" + v.Reason);
            // 终审 4：全角数字、超长数字、照抄「[片段i]」标签、负数、用文件名引用
            var odd = new[]
            {
                new KeyValuePair<string, string>("[\"片段２\"]", null), new KeyValuePair<string, string>("[12345678901]", null),
                new KeyValuePair<string, string>("[\"[片段1]\",\"[片段3]\"]", "dlt_01.md,dlt_03.md"), new KeyValuePair<string, string>("[-1]", null),
                new KeyValuePair<string, string>("[\"gate_04_特别之处.md\"]", null), new KeyValuePair<string, string>("[\"片段 2\"]", "dlt_02.md"),
            };
            foreach (var kv in odd)
            {
                FollowupProtocol.Verdict ov = null;
                try { ov = verify(ok(kv.Key, "kb")); }
                catch (Exception e) { problems.Add(kv.Key + " 抛了异常 " + e.GetType().Name); continue; }
                if (kv.Value == null && (ov.Qualified || ov.Reason != SupportRules.SourceCheckFailed)) problems.Add(kv.Key + " 应 source_check_failed：" + ov.Reason + " " + string.Join(",", ov.SourceDocs));
                if (kv.Value != null && (!ov.Qualified || string.Join(",", ov.SourceDocs) != kv.Value)) problems.Add(kv.Key + " 应合格、来源 " + kv.Value + "：" + ov.Reason + " " + string.Join(",", ov.SourceDocs));
            }
            var old = FollowupProtocol.Verify(parse(ok("[]", "model")), reference, config, "seu_dlt_01", turns, asked, pars);
            if (old.Qualified || old.Reason != SupportRules.SourceCheckFailed) problems.Add("RAGFlow 规则下 [] 仍应 source_check_failed：" + old.Reason);
            lines.Add(Line(problems.Count == 0, "DeepSeek 核对：来源可空；编号 1 起精确对应（0、越界拒收，重复只算一次，「片段2」取出 2）；接续、重复照旧；RAGFlow 规则不变；全角 / 超长 / 负数 / 文件名编号拒收，「[片段1]」「片段 2」写法能取出编号", problems));
            return lines;
        }

        // ---------------------------------------------------------------- 任务 5：FollowupClient 的 DeepSeek 后端

        internal const string TestDeepseekKey = "sk-test-deepseek-0001";

        static IEnumerator RunDeepseekClient(List<string> report)
        {
            ResearchTestKit.ResetAll();
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var client = UnityEngine.Object.FindObjectOfType<FollowupClient>(true);
            if (qa == null || client == null) { report.Add(Line(false, "DeepSeek 追问客户端", new[] { "缺少 QAPanelController / FollowupClient" })); yield break; }
            bool mock = qa.useMockResponse;
            // 终审 1：电脑上的 qa_config.json 里有（看起来真的）Key 时，ResetAll 之后追问也不联网
            {
                var guard = new FakeRagflowServer();
                string realLike = System.IO.Path.GetFullPath("Library/TourResearchTest/qa_config_realkey.json");
                System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(realLike));
                System.IO.File.WriteAllText(realLike, "{\n  \"followupBackend\": \"deepseek\",\n  \"deepseekApiKey\": \"sk-looks-real-0000\",\n  \"deepseekBaseUrl\": \"" + guard.Url + "/deepseek\"\n}\n");
                QAServerConfig.PathOverride = realLike;
                QAServerConfig.Apply(true);
                ResearchTestKit.ResetAll();
                var guardResults = new Dictionary<int, FollowupResponse>();
                int z = client.Send("测试消息", "seu_dlt_01", 5f, (id, r) => guardResults[id] = r);
                for (int w = 0; w < 30; w++) yield return TourEditorRegression.Frames(1);
                var guardProblems = new List<string>();
                if (FollowupClient.DeepseekKey != "") guardProblems.Add("ResetAll 之后 DeepseekKey 应为空串");
                if (!guardResults.ContainsKey(z) || guardResults[z].Error != "unset") guardProblems.Add("应回 unset：" + Describe(guardResults, z));
                if (guard.Requests.Count != 0) guardProblems.Add("回归里不该联网（收到 " + guard.Requests.Count + " 个请求）");
                report.Add(Line(guardProblems.Count == 0, "DeepSeek 追问客户端：回归里即使电脑上的 qa_config.json 有 Key，ResetAll 之后也不联网（unset）", guardProblems));
                UseRealQaConfig(guard);
            }
            // 终审小问题 2：Play Mode 下「问答服务器地址」窗口第 4 节按 Effective() 显示和检查，要带上追问后端、助手 ID 和 DeepSeek 几项
            {
                string windowPath = System.IO.Path.GetFullPath("Library/TourResearchTest/qa_config_window.json");
                System.IO.File.WriteAllText(windowPath, "{\n  \"followupChatId\": \"abcdef12\",\n  \"followupBackend\": \"ragflow\",\n  \"deepseekModel\": \"deepseek-v4-pro\",\n"
                    + "  \"deepseekBaseUrl\": \"http://127.0.0.1:9/deepseek\",\n  \"deepseekApiKey\": \"sk-window-test-0001\"\n}\n");
                QAServerConfig.PathOverride = windowPath;
                QAServerConfig.Apply(true);
                var windowProblems = new List<string>();
                var method = typeof(QAServerWindow).GetMethod("Effective", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                var effective = method != null ? method.Invoke(null, null) as QAServerConfig.Result : null;
                var current = QAServerConfig.Current;
                if (effective == null || current == null) windowProblems.Add("取不到 QAServerWindow.Effective() 或 QAServerConfig.Current");
                else
                {
                    if (effective.followupBackend != QAServerConfig.FollowupBackend.Ragflow || effective.followupChatId != "abcdef12") windowProblems.Add("追问后端 / 助手 ID：" + effective.followupBackend + " " + effective.followupChatId);
                    if (effective.deepseekApiKey.Length == 0 || effective.deepseekApiKey != current.deepseekApiKey) windowProblems.Add("DeepSeek Key 没带上（长度 " + effective.deepseekApiKey.Length + "）");
                    if (effective.deepseekModel != "deepseek-v4-pro" || effective.deepseekBaseUrl != "http://127.0.0.1:9/deepseek") windowProblems.Add("模型 / 地址：" + effective.deepseekModel + " " + effective.deepseekBaseUrl);
                }
                report.Add(Line(windowProblems.Count == 0, "DeepSeek 服务器地址窗口：Play Mode 下第 4 节用的设置带上追问后端、助手 ID、DeepSeek Key / 模型 / 地址（取自 QAServerConfig.Current）", windowProblems));
                UseRealQaConfig(null);
            }
            var server = UseFakeDeepseek(qa);
            int mark = ResearchLog.Mark;
            var unityLogs = new List<string>();
            Application.LogCallback onLog = (message, stack, type) => unityLogs.Add(message + "\n" + stack);
            Application.logMessageReceived += onLog;
            var results = new Dictionary<int, FollowupResponse>();
            Action<int, FollowupResponse> done = (id, r) => results[id] = r;
            var problems = new List<string>();

            if (FollowupClient.CurrentBackend != QAServerConfig.FollowupBackend.Deepseek) problems.Add("后端应为 DeepSeek：" + FollowupClient.CurrentBackend);
            if (FollowupClient.DeepseekKey != TestDeepseekKey) problems.Add("DeepseekKey 没读到测试 Key");
            server.DeepseekMode = "ok_kb";
            var dlt = FollowupKnowledge.Load().ChunksOf("seu_dlt_01");
            const string msg = "测试消息 DeepSeek\n[T1] 游客问：测试";
            int a = client.Send(msg, "seu_dlt_01", 5f, done);
            for (int w = 0; w < 600 && !results.ContainsKey(a); w++) yield return TourEditorRegression.Frames(1);
            FollowupResponse ra;
            if (!results.TryGetValue(a, out ra) || !ra.Ok) problems.Add("ok_kb：" + Describe(results, a));
            else
            {
                if (ra.Backend != "deepseek" || ra.Model != "deepseek-flash" || ra.FinishReason != "stop") problems.Add("Backend / Model / FinishReason：" + ra.Backend + " " + ra.Model + " " + ra.FinishReason);
                if (ra.SentChunks != dlt.Count || ra.Sources.Length != dlt.Count) problems.Add("片段数：发出 " + ra.SentChunks + "、来源 " + ra.Sources.Length + "、大礼堂 " + dlt.Count);
                if (ra.PromptTokens != 10 || ra.CacheHitTokens != 3 || ra.CompletionTokens != 5) problems.Add("token：" + ra.PromptTokens + "/" + ra.CacheHitTokens + "/" + ra.CompletionTokens);
                FollowupProtocol.Result parsed;
                string error;
                if (!FollowupProtocol.TryParse(ra.Content, out parsed, out error) || parsed.Basis != "kb") problems.Add("返回的正文解析不了：" + error);
            }
            var bodies = server.DeepseekBodies();
            if (bodies.Count != 1) problems.Add("假 DeepSeek 应收到 1 个请求，实际 " + bodies.Count);
            else
            {
                if (!bodies[0].Contains("\"thinking\":{\"type\":\"disabled\"}") || !bodies[0].Contains("\"json_object\"")) problems.Add("请求没关思考或没开 JSON 模式");
                var request = JsonUtility.FromJson<DsRequest>(bodies[0]);
                string system = request != null && request.messages != null && request.messages.Length == 2 ? request.messages[0].content : "";
                if (!system.Contains("[片段1]（dlt_") || system.Contains("（gate_") || system.Contains("（mei_") || system.Contains("（qian_")) problems.Add("system 里应只有大礼堂的片段");
                if (request == null || request.messages == null || request.messages.Length != 2 || request.messages[1].content != msg) problems.Add("user 内容应原样是发出的消息");
            }
            if (!server.Requests.Any(r => r.Key.StartsWith("/deepseek/chat/completions") && r.Key.EndsWith("+Authorization"))) problems.Add("请求没带 Authorization");
            if (server.DeepseekWrongAuth != 0) problems.Add("Authorization 不是 DeepSeek 的 Key（" + server.DeepseekWrongAuth + " 次）");
            if (server.BodiesTo(TestFollowupChatId).Count != 0) problems.Add("DeepSeek 后端不该再请求 RAGFlow 追问助手");
            report.Add(Line(problems.Count == 0, "DeepSeek 追问客户端：请求发到 /chat/completions（带 DeepSeek Key、关思考、JSON 模式、system 只有本站片段、user 原样），返回带后端、模型、片段数和 token 用量", problems));

            problems = new List<string>();
            var expect = new[] { new[] { "http400", "bad_request" }, new[] { "http401", "auth" }, new[] { "http402", "balance" }, new[] { "http429", "rate_limit" },
                new[] { "http500", "server_error" }, new[] { "http503", "server_error" }, new[] { "empty", "empty" } };
            foreach (var e in expect)
            {
                server.DeepseekMode = e[0];
                int id = client.Send(msg, "seu_dlt_01", 5f, done);
                for (int w = 0; w < 600 && !results.ContainsKey(id); w++) yield return TourEditorRegression.Frames(1);
                FollowupResponse r;
                if (!results.TryGetValue(id, out r) || r.Ok || r.Error != e[1]) problems.Add(e[0] + " 应为 " + e[1] + "：" + Describe(results, id));
                else if (r.Backend != "deepseek") problems.Add(e[0] + " 的 Backend 应为 deepseek");
            }
            server.DeepseekMode = "garbled";
            int g = client.Send(msg, "seu_dlt_01", 5f, done);
            for (int w = 0; w < 600 && !results.ContainsKey(g); w++) yield return TourEditorRegression.Frames(1);
            FollowupProtocol.Result gp;
            string ge;
            if (!results.ContainsKey(g) || !results[g].Ok || FollowupProtocol.TryParse(results[g].Content, out gp, out ge)) problems.Add("garbled 应 Ok 但正文解析失败：" + Describe(results, g));
            server.DeepseekMode = "hang";
            int h = client.Send(msg, "seu_dlt_01", 2f, done);
            for (int w = 0; w < 1200 && !results.ContainsKey(h); w++) yield return TourEditorRegression.Frames(1);
            if (!results.ContainsKey(h) || results[h].Ok || results[h].Error != "timeout") problems.Add("2 s 不回应为 timeout：" + Describe(results, h));
            int c = client.Send(msg, "seu_dlt_01", 5f, done);
            yield return TourEditorRegression.Frames(3);
            client.Cancel(c);
            server.ReleaseHeld();
            yield return TourEditorRegression.Seconds(1.0);
            if (results.ContainsKey(c)) problems.Add("取消后还回调了");
            report.Add(Line(problems.Count == 0, "DeepSeek 追问客户端：400 / 401 / 402 / 429 / 500 / 503 / 空内容分别记 bad_request / auth / balance / rate_limit / server_error / empty；坏 JSON 交给解析；超时 timeout；取消后不回调", problems));

            problems = new List<string>();
            FollowupClient.DeepseekKeyForTests = "";
            int before = server.Requests.Count;
            int u = client.Send(msg, "seu_dlt_01", 5f, done);
            if (!results.ContainsKey(u) || results[u].Ok || results[u].Error != "unset") problems.Add("没有 Key 应立刻回 unset：" + Describe(results, u));
            yield return TourEditorRegression.Frames(5);
            if (server.Requests.Count != before) problems.Add("没有 Key 时不该联网");
            FollowupClient.DeepseekKeyForTests = null;
            FollowupClient.BackendForTests = QAServerConfig.FollowupBackend.Ragflow;
            server.FollowupMode = "ok";
            int rg = client.Send(msg, "seu_dlt_01", 5f, done);
            for (int w = 0; w < 600 && !results.ContainsKey(rg); w++) yield return TourEditorRegression.Frames(1);
            if (!results.ContainsKey(rg) || !results[rg].Ok || results[rg].Backend != "ragflow" || server.BodiesTo(TestFollowupChatId).Count != 1) problems.Add("切回 RAGFlow 后端应请求 followupChatId 助手：" + Describe(results, rg));
            FollowupClient.BackendForTests = null;
            Application.logMessageReceived -= onLog;
            foreach (string line in ResearchLog.Since(mark)) if (line.Contains(TestDeepseekKey)) { problems.Add("研究日志里出现了 DeepSeek Key"); break; }
            if (unityLogs.Any(l => l.Contains(TestDeepseekKey))) problems.Add("Unity 日志里出现了 DeepSeek Key");
            report.Add(Line(problems.Count == 0, "DeepSeek 追问客户端：没有 Key 立刻回 unset、不联网；BackendForTests = Ragflow 时走原「AR追问」；研究日志和 Unity 日志里都没有 Key", problems));

            client.CancelAll();
            UseRealQaConfig(server);
            qa.useMockResponse = mock;
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 6：SupportController 接 DeepSeek

        /// <summary>同 StartC，但问答连假 RAGFlow、追问走假 DeepSeek。</summary>
        static FakeClock StartCDeepseek(string code, out FakeRagflowServer server)
        {
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            server = UseFakeDeepseek(qa);
            ResearchFlow.Instance.StartSession(TourMode.C, code);
            PanelManager.Instance.CloseCurrent();
            var fake = new FakeClock { Now = ResearchClock.Now };
            ResearchClock.Current = fake;
            return fake;
        }

        static string LastUserContent(FakeRagflowServer server)
        {
            var bodies = server.DeepseekBodies();
            if (bodies.Count == 0) return "";
            var request = JsonUtility.FromJson<DsRequest>(bodies[bodies.Count - 1]);
            return request != null && request.messages != null && request.messages.Length == 2 ? request.messages[1].content ?? "" : "";
        }

        static IEnumerator RunDeepseekPath(List<string> report)
        {
            FakeRagflowServer server;
            var fake = StartCDeepseek("P003", out server);
            yield return TourEditorRegression.Frames(3);
            var support = SupportController.Instance;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            if (support == null || support.card == null || qa == null)
            {
                report.Add(Line(false, "DeepSeek 追问路径", new[] { "缺少 SupportController / 卡片 / 问答" }));
                EndC(server);
                yield break;
            }
            var card = support.card;
            var dlt = FollowupKnowledge.Load().ChunksOf("seu_dlt_01");
            foreach (var w in GoTo("seu_dlt_01")) yield return w;
            server.DeepseekMode = "ok_kb";
            foreach (var w in AskOnce(qa, support, fake, "测试问题 1")) yield return w; // 有了 T1；它产生的卡已收掉

            // 合格（kb）→ 出卡 → 「问这个」走假 RAGFlow
            var problems = new List<string>();
            server.FixedQuestion = "大礼堂测试追问：穹顶用了多少铜";
            int m1 = ResearchLog.Mark;
            int before = server.DeepseekBodies().Count;
            foreach (var w in FollowupOpportunity(support, fake)) yield return w;
            string result = LastOf(m1, "support_prepare_result");
            if (server.DeepseekBodies().Count != before + 1) problems.Add("假 DeepSeek 应收到 1 个请求，实际 " + (server.DeepseekBodies().Count - before));
            if (!LastUserContent(server).Contains("[T1] 游客问：测试问题 1")) problems.Add("user 消息里没有本站对话：" + LastUserContent(server));
            if (!card.Showing || card.CurrentKind != InvitationCard.Kind.Followup || card.FollowupQuestion != "大礼堂测试追问：穹顶用了多少铜？") problems.Add("应出追问卡：" + card.Showing + " " + card.FollowupQuestion + " " + support.LastMainReason);
            var expect = new Dictionary<string, string> { { "result", "qualified" }, { "backend", "deepseek" }, { "model", "deepseek-flash" }, { "basis", "kb" }, { "basisInferred", "false" },
                { "sentChunks", dlt.Count.ToString() }, { "promptTokens", "10" }, { "docs", dlt.Count > 0 ? dlt[0].doc : "?" } };
            foreach (var kv in expect) if (FieldValue(result, kv.Key) != kv.Value) problems.Add(kv.Key + " 应为 " + kv.Value + "，实际 " + FieldValue(result, kv.Key));
            if (FieldValue(result, "question").Length > 0 || result.Contains("穹顶用了多少铜") || !result.Contains("\"basis\"")) problems.Add("不同意保存额外内容时不该记问句，但要记 basis：" + result);
            string prepId = FieldValue(result, "prepId");
            int requests = CountType(m1, "qa_request");
            card.OnAcceptClicked();
            yield return TourEditorRegression.Frames(3);
            string req = LastOf(m1, "qa_request");
            if (CountType(m1, "qa_request") != requests + 1 || FieldValue(req, "origin") != "followup" || FieldValue(req, "prepId") != prepId) problems.Add("qa_request：" + req);
            for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
            if (!server.BodiesTo(TestChatId).Any(b => b.Contains("穹顶用了多少铜"))) problems.Add("「问这个」应把问句发给 RAGFlow 问答");
            report.Add(Line(problems.Count == 0, "DeepSeek 追问路径：本轮结束 → 请求带本站对话 → 合格出卡；准备日志记 backend / model / basis / sentChunks / token / 被引文档，不同意时不记问句；「问这个」交给 RAGFlow", problems));
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            for (int i = 0; i < 600 && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
            fake.Advance(2.0);
            yield return TourEditorRegression.Frames(3);
            if (card.Showing) card.Cancel("test");
            yield return TourEditorRegression.Frames(1);

            // 大模型题（sources []）→ 合格出卡，docs 为空
            problems = new List<string>();
            server.DeepseekMode = "ok_model";
            server.FixedQuestion = "大礼堂测试追问：两翼是哪一年加建的";
            int m2 = ResearchLog.Mark;
            foreach (var w in FollowupOpportunity(support, fake)) yield return w;
            result = LastOf(m2, "support_prepare_result");
            if (FieldValue(result, "result") != "qualified" || FieldValue(result, "basis") != "model" || FieldValue(result, "docs") != "") problems.Add("大模型题：" + result);
            if (!card.Showing || card.FollowupQuestion != "大礼堂测试追问：两翼是哪一年加建的？") problems.Add("大模型题应照常出卡：" + card.Showing + " " + support.LastMainReason);
            if (card.Showing) card.OnCloseClicked();
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(problems.Count == 0, "DeepSeek 追问路径：依据是大模型（来源为空）也合格出卡，docs 为空", problems));

            // 编号越界 → source_check_failed；余额不足 → failed / balance；都不出卡
            problems = new List<string>();
            server.DeepseekMode = "bad_index";
            server.FixedQuestion = "大礼堂测试追问：营造厂在哪里";
            int m3 = ResearchLog.Mark;
            foreach (var w in FollowupOpportunity(support, fake)) yield return w;
            result = LastOf(m3, "support_prepare_result");
            if (FieldValue(result, "result") != "rejected" || FieldValue(result, "reason") != SupportRules.SourceCheckFailed || card.Showing || CountType(m3, "invitation_shown") != 0) problems.Add("编号越界：" + result);
            server.DeepseekMode = "http402";
            int m4 = ResearchLog.Mark;
            foreach (var w in FollowupOpportunity(support, fake)) yield return w;
            result = LastOf(m4, "support_prepare_result");
            if (FieldValue(result, "result") != "failed" || FieldValue(result, "detail") != "balance" || support.LastDetail != "balance" || card.Showing || CountType(m4, "invitation_shown") != 0) problems.Add("余额不足：" + result + " LastDetail=" + support.LastDetail);
            report.Add(Line(problems.Count == 0, "DeepSeek 追问路径：编号越界记 source_check_failed、余额不足记 failed / balance，都不出卡", problems));

            // 迟到：准备中游客发新问题 → question_started 作废；放行后不出卡
            problems = new List<string>();
            server.DeepseekMode = "hang";
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.3);
            int m5 = ResearchLog.Mark;
            support.OnOpportunity(SupportController.KindNarrationEnd, null);
            yield return TourEditorRegression.Frames(2);
            bool wasPreparing = support.PreparingFollowup;
            string latePrep = FieldValue(LastOf(m5, "support_prepare_start"), "prepId");
            qa.questionInput.text = "测试问题 2";
            qa.SendQuestion();
            yield return TourEditorRegression.Frames(3);
            string cancelled = ResearchLog.Since(m5).FirstOrDefault(l => l.Contains("\"type\":\"support_cancelled\"") && FieldValue(l, "prepId") == latePrep) ?? "";
            if (!wasPreparing || FieldValue(cancelled, "reason") != "question_started") problems.Add("准备中=" + wasPreparing + "，作废原因 " + FieldValue(cancelled, "reason"));
            for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            support.CancelAll("test");
            server.DeepseekMode = "ok_kb";
            server.ReleaseHeld();
            yield return TourEditorRegression.Seconds(0.5);
            fake.Advance(3.0);
            yield return TourEditorRegression.Frames(3);
            string late = ResearchLog.Since(m5).FirstOrDefault(l => l.Contains("\"type\":\"support_prepare_result\"") && FieldValue(l, "prepId") == latePrep) ?? "";
            if (card.Showing || CountType(m5, "invitation_shown") != 0 || (late.Length > 0 && FieldValue(late, "result") != "stale")) problems.Add("放行后不应出卡（准备结果 " + FieldValue(late, "result") + "）");
            report.Add(Line(problems.Count == 0, "DeepSeek 追问路径：DeepSeek 还没回来时游客发新问题 → question_started 作废；放行后不出卡", problems));

            // 「未找到」：接受追问后 RAGFlow 答「知识库中未找到您要的答案！」→ qa_answer_returned 的 notFound=1；普通回答为 0
            problems = new List<string>();
            server.AnswerNotFound = true;
            server.DeepseekMode = "ok_model";
            server.FixedQuestion = "大礼堂测试追问：涌泉池有什么寓意";
            int m6 = ResearchLog.Mark;
            foreach (var w in FollowupOpportunity(support, fake)) yield return w;
            if (!card.Showing) problems.Add("应出追问卡：" + support.LastMainReason + " " + LastOf(m6, "support_prepare_result"));
            else
            {
                card.OnAcceptClicked();
                yield return TourEditorRegression.Frames(3);
                for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
                string answer = LastOf(m6, "qa_answer_returned");
                if (FieldValue(answer, "notFound") != "1") problems.Add("RAGFlow 未找到时 notFound 应为 1：" + answer);
            }
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            for (int i = 0; i < 600 && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
            if (card.Showing) card.Cancel("test");
            server.AnswerNotFound = false;
            int m7 = ResearchLog.Mark;
            foreach (var w in AskOnce(qa, support, fake, "测试问题 3")) yield return w;
            if (FieldValue(LastOf(m7, "qa_answer_returned"), "notFound") != "0") problems.Add("普通回答 notFound 应为 0：" + LastOf(m7, "qa_answer_returned"));
            report.Add(Line(problems.Count == 0, "DeepSeek 追问路径：接受的追问 RAGFlow 答「未找到」时 qa_answer_returned 记 notFound=1，普通回答记 0", problems));

            EndC(server);
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 7：开始页、助手快照、session_start

        static List<string> StartDeepseekRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var ok = UnityEngine.Networking.UnityWebRequest.Result.Success;
            var con = UnityEngine.Networking.UnityWebRequest.Result.ConnectionError;
            var pro = UnityEngine.Networking.UnityWebRequest.Result.ProtocolError;
            const string available = "{\"is_available\":true,\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"10.00\"}]}";
            const string empty = "{\"is_available\":false,\"balance_infos\":[{\"currency\":\"CNY\",\"total_balance\":\"0.00\"}]}";
            var cases = new[]
            {
                new KeyValuePair<FollowupStatus, FollowupState>(StartGuard.ClassifyDeepseekBalance(ok, 200, available), FollowupState.Ready),
                new KeyValuePair<FollowupStatus, FollowupState>(StartGuard.ClassifyDeepseekBalance(ok, 200, empty), FollowupState.LowBalance),
                new KeyValuePair<FollowupStatus, FollowupState>(StartGuard.ClassifyDeepseekBalance(pro, 401, "{}"), FollowupState.BadKey),
                new KeyValuePair<FollowupStatus, FollowupState>(StartGuard.ClassifyDeepseekBalance(pro, 402, "{}"), FollowupState.LowBalance),
                new KeyValuePair<FollowupStatus, FollowupState>(StartGuard.ClassifyDeepseekBalance(con, 0, ""), FollowupState.Offline),
                new KeyValuePair<FollowupStatus, FollowupState>(StartGuard.ClassifyDeepseekBalance(ok, 200, "<html>"), FollowupState.Offline),
            };
            for (int i = 0; i < cases.Length; i++) if (cases[i].Key.State != cases[i].Value) problems.Add("第 " + (i + 1) + " 种应为 " + cases[i].Value + "，实际 " + cases[i].Key.State);
            if (cases[4].Key.Detail != "连不上") problems.Add("连不上的说明：" + cases[4].Key.Detail);
            if (cases[5].Key.Detail != "回应读不了") problems.Add("读不了的说明：" + cases[5].Key.Detail);
            var low = new FollowupStatus { State = FollowupState.LowBalance };
            if (low.LogValue != "low_balance" || low.Text != "追问助手：DeepSeek 余额不足") problems.Add("LowBalance：" + low.LogValue + " " + low.Text);
            lines.Add(Line(problems.Count == 0, "DeepSeek 开始页：余额接口 200 可用 → 就绪、不可用或 402 → 余额不足、401 → Key 不对、连不上 / 读不了 → 连不上", problems));

            problems = new List<string>();
            var table = TestTableV2();
            var online = new QaServerStatus { State = QaServerState.Online, Host = "h" };
            var vc = StartGuard.Evaluate("003", table, null, online, low);
            if (!vc.CanStart || !vc.NeedsConfirm || !vc.Warnings.Contains("followup_low_balance")) problems.Add("C + 余额不足应要再点一次：" + string.Join("+", vc.Warnings.ToArray()));
            if (StartGuard.Evaluate("002", table, null, online, low).NeedsConfirm) problems.Add("B 不受追问助手影响");
            var fields = StartGuard.StartFields(vc, table, online, low);
            string joined = string.Join("|", fields);
            var kb = FollowupKnowledge.Load();
            foreach (string expect in new[] { "followupAssistant|low_balance", "followupBackend|", "kbVersion|" + kb.KbVersion, "kbSha|" + kb.Sha256, "promptVersion|" + DeepseekProtocol.PromptVersion })
                if (!joined.Contains(expect)) problems.Add("session_start 字段缺 " + expect + "：" + joined);
            int at = Array.IndexOf(fields, "followupBackend");
            string backend = at >= 0 && at + 1 < fields.Length ? fields[at + 1] : "";
            int modelAt = Array.IndexOf(fields, "followupModel");
            string model = modelAt >= 0 && modelAt + 1 < fields.Length ? fields[modelAt + 1] : null;
            bool isDeepseek = FollowupClient.CurrentBackend == QAServerConfig.FollowupBackend.Deepseek;
            if (backend != (isDeepseek ? "deepseek" : "ragflow")) problems.Add("followupBackend = " + backend);
            if (model == null || (isDeepseek ? model != FollowupClient.DeepseekModel : model != "")) problems.Add("followupModel = " + model);
            lines.Add(Line(problems.Count == 0, "DeepSeek 开始页：C 组余额不足要再点一次（followup_low_balance）；session_start 加 followupBackend / followupModel / kbVersion / kbSha / promptVersion", problems));

            problems = new List<string>();
            var withKey = QAServerConfig.Resolve("http://h:1", 60, 0, QAPanelController.QaProtocol.Ragflow, "chat", "{\"deepseekApiKey\":\"sk-snapshot-123456\"}");
            var noKey = QAServerConfig.Resolve("http://h:1", 60, 0, QAPanelController.QaProtocol.Ragflow, "chat", "{}");
            string a = AssistantSnapshot.DescribeDeepseek(withKey, kb);
            string b = AssistantSnapshot.DescribeDeepseek(noKey, kb);
            foreach (string expect in new[] { "\"status\":\"ok\"", "\"backend\":\"deepseek\"", "\"model\":\"deepseek-flash\"", "\"baseUrl\":\"https://api.deepseek.com\"", "\"promptVersion\":\"" + DeepseekProtocol.PromptVersion + "\"",
                "\"promptSha\":\"" + DeepseekProtocol.PromptSha256 + "\"", "\"kbVersion\":\"" + kb.KbVersion + "\"", "\"kbSha\":\"" + kb.Sha256 + "\"", "\"keySet\":true" })
                if (!a.Contains(expect)) problems.Add("有 Key 的快照缺 " + expect + "：" + a);
            if (!b.Contains("\"status\":\"unavailable\"") || !b.Contains("\"error\":\"no_deepseek_key\"") || !b.Contains("\"keySet\":false") || !b.Contains("\"model\":\"deepseek-flash\"")) problems.Add("没有 Key 的快照：" + b);
            if (a.Contains("sk-snapshot-123456")) problems.Add("快照里出现了 Key 原文");
            var missing = MissingGlyphs(new[] { low.Text, "qa_config.json 里没有 deepseekApiKey", "检查 DeepSeek Key 和余额（GET /user/balance，不花钱）" });
            if (missing.Count > 0) problems.Add("Full 字体缺字：" + string.Join("", missing.ToArray()));
            lines.Add(Line(problems.Count == 0, "DeepSeek 助手快照：后端、模型、地址、提示词与知识库版本，Key 只记是否设置；新文字都在 Full 字体里", problems));
            return lines;
        }

        static IEnumerator RunDeepseekStartPage(List<string> report)
        {
            ResearchTestKit.ResetAll();
            ResearchLog.RootOverride = "Library/TourResearchTestStart/ds_" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture);
            ResearchAllocation.TestOverride = TestTableV2();
            ResearchStartPanel.FollowupStatusForTests = null; // 真的去查（假 DeepSeek 的余额接口）
            var flow = ResearchFlow.Instance;
            var panel = flow != null ? flow.startPanel : null;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            if (panel == null || qa == null)
            {
                report.Add(Line(false, "DeepSeek 开始页", new[] { "缺少开始页 / 问答" }));
                ResearchTestKit.ResetAll();
                yield break;
            }
            bool mock = qa.useMockResponse;
            var server = UseFakeDeepseek(qa);
            var unityLogs = new List<string>();
            Application.LogCallback onLog = (message, stack, type) => { if (message.Contains("[ResearchStart]")) unityLogs.Add(message); };
            Application.logMessageReceived += onLog;
            var problems = new List<string>();

            server.BalanceMode = "ok";
            flow.ShowStartPage();
            for (int i = 0; i < 600 && (panel.Followup == null || panel.Followup.State == FollowupState.Checking); i++) yield return TourEditorRegression.Frames(1);
            TypeDigits(panel, "003");
            yield return TourEditorRegression.Frames(2);
            if (panel.Followup == null || panel.Followup.State != FollowupState.Ready) problems.Add("余额可用应为就绪：" + (panel.Followup != null ? panel.Followup.State.ToString() : "null"));
            if (!server.Requests.Any(r => r.Key == "/deepseek/user/balance +Authorization")) problems.Add("应带 Key 请求 /deepseek/user/balance");
            if (server.DeepseekWrongAuth != 0) problems.Add("余额请求带的不是 DeepSeek 的 Key");
            if (panel.Confirming || !panel.Verdict.CanStart || panel.Verdict.NeedsConfirm) problems.Add("就绪时 C 组应一次就能开始");
            report.Add(Line(problems.Count == 0, "DeepSeek 开始页：C 组编号时用 DeepSeek Key 查 /user/balance，余额可用显示就绪、一次就能开始", problems));

            problems = new List<string>();
            server.BalanceMode = "low";
            flow.ShowStartPage();
            for (int i = 0; i < 600 && (panel.Followup == null || panel.Followup.State == FollowupState.Checking); i++) yield return TourEditorRegression.Frames(1);
            TypeDigits(panel, "003");
            yield return TourEditorRegression.Frames(2);
            if (panel.Followup == null || panel.Followup.State != FollowupState.LowBalance) problems.Add("余额不可用应为余额不足：" + (panel.Followup != null ? panel.Followup.State.ToString() : "null"));
            ClickButton(panel.startButton);
            yield return TourEditorRegression.Frames(2);
            if (ResearchSession.Current != null || !panel.Confirming) problems.Add("余额不足时第一次点应只进入确认");
            int mark = ResearchLog.Mark;
            ClickButton(panel.startButton);
            yield return TourEditorRegression.Frames(3);
            string start = ResearchLog.Since(mark).FirstOrDefault(l => l.Contains("\"type\":\"session_start\"")) ?? "";
            if (ResearchSession.Current == null || FieldValue(start, "followupAssistant") != "low_balance" || !FieldValue(start, "warnings").Contains("followup_low_balance") || FieldValue(start, "followupBackend") != "deepseek")
                problems.Add("确认后应开始 C 组，session_start：" + start);
            flow.EndSession("test");
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(problems.Count == 0, "DeepSeek 开始页：余额不足显示「追问助手：DeepSeek 余额不足」，C 组要再点一次；session_start 记 low_balance 和后端", problems));

            problems = new List<string>();
            FollowupClient.DeepseekKeyForTests = "";
            int before = server.Requests.Count(r => r.Key.StartsWith("/deepseek/user/balance"));
            flow.ShowStartPage();
            yield return TourEditorRegression.Frames(3);
            if (panel.Followup == null || panel.Followup.State != FollowupState.NotSet || panel.Followup.Detail != "qa_config.json 里没有 deepseekApiKey") problems.Add("没有 Key：" + (panel.Followup != null ? panel.Followup.State + " " + panel.Followup.Detail : "null"));
            if (server.Requests.Count(r => r.Key.StartsWith("/deepseek/user/balance")) != before) problems.Add("没有 Key 时不该联网");
            FollowupClient.DeepseekKeyForTests = null;
            // 头显现状：qa_config.json 只有问答四项（Review Focus 1）
            string path = System.IO.Path.GetFullPath("Library/TourResearchTest/qa_config_headset_like.json");
            System.IO.File.WriteAllText(path, "{\n  \"qaApiUrl\": \"" + server.Url + "\",\n  \"protocol\": \"ragflow\",\n  \"qaBackend\": \"ragflow\",\n  \"chatId\": \"" + TestChatId + "\",\n  \"apiKey\": \"" + TestKey + "\"\n}\n");
            QAServerConfig.PathOverride = path;
            QAServerConfig.Apply(true);
            flow.ShowStartPage();
            yield return TourEditorRegression.Frames(3);
            TypeDigits(panel, "003");
            yield return TourEditorRegression.Frames(2);
            if (panel.Followup == null || panel.Followup.State != FollowupState.NotSet) problems.Add("头显现状应为未设置：" + (panel.Followup != null ? panel.Followup.State.ToString() : "null"));
            if (qa.qaApiUrl != server.Url) problems.Add("问答地址受了影响：" + qa.qaApiUrl);
            ClickButton(panel.startButton);
            yield return TourEditorRegression.Frames(2);
            if (ResearchSession.Current != null || !panel.Confirming) problems.Add("头显现状下 C 组第一次点应只进入确认");
            Application.logMessageReceived -= onLog;
            if (unityLogs.Any(l => l.Contains(TestDeepseekKey) || l.Contains("total_balance") || l.Contains("10.00"))) problems.Add("开始页日志里出现了 Key 或余额：" + string.Join(" / ", unityLogs.ToArray()));
            report.Add(Line(problems.Count == 0, "DeepSeek 开始页：没有 Key → 未设置（不联网）；头显现状（只有问答四项）→ 未设置、问答照旧、C 组要再点一次；日志不露 Key 和余额", problems));

            if (ResearchSession.Current != null) flow.EndSession("test");
            UseRealQaConfig(server);
            qa.useMockResponse = mock;
            ResearchAllocation.TestOverride = null;
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 8：「未找到」

        static List<string> NotFoundRules()
        {
            var problems = new List<string>();
            if (!RagflowProtocol.IsNotFound("知识库中未找到您要的答案！")) problems.Add("「知识库中未找到您要的答案！」应算未找到");
            if (RagflowProtocol.IsNotFound("这里没有找到")) problems.Add("「这里没有找到」不该算");
            if (RagflowProtocol.IsNotFound(null) || RagflowProtocol.IsNotFound("")) problems.Add("空回答不该算");
            if (RagflowProtocol.NotFoundMarker != "知识库中未找到您要的答案") problems.Add("NotFoundMarker = " + RagflowProtocol.NotFoundMarker);
            return new List<string> { Line(problems.Count == 0, "DeepSeek 统计：RAGFlow 的固定回答「知识库中未找到您要的答案」算未找到，别的回答不算", problems) };
        }

        // ---------------------------------------------------------------- 终审小问题 5、6：注释位置、错误细分清单

        static List<string> CommentRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            string root = System.IO.Directory.GetCurrentDirectory();
            var ragflow = System.IO.File.ReadAllLines(System.IO.Path.Combine(root, "Assets/Script/Tour/RagflowProtocol.cs"), System.Text.Encoding.UTF8);
            for (int i = 0; i + 1 < ragflow.Length; i++)
            {
                string a = ragflow[i].Trim(), b = ragflow[i + 1].Trim();
                if (a.StartsWith("/// <summary>") && a.EndsWith("</summary>") && b.StartsWith("/// <summary>")) problems.Add("第 " + (i + 1) + " 行的注释后面紧跟另一段注释（挂错了地方）：" + a);
            }
            int mask = Array.FindIndex(ragflow, l => l.Contains("public static string Mask(string key)"));
            if (mask < 1 || ragflow[mask - 1].Trim() != "/// <summary>日志里只显示 Key 的末 4 位。</summary>") problems.Add("Mask 上一行应是它自己的注释「日志里只显示 Key 的末 4 位。」");
            lines.Add(Line(problems.Count == 0, "DeepSeek 注释：RagflowProtocol 里 Mask 的注释挂在 Mask 上，没有两段注释叠在一起", problems));

            problems = new List<string>();
            var client = System.IO.File.ReadAllLines(System.IO.Path.Combine(root, "Assets/Script/Tour/Research/FollowupClient.cs"), System.Text.Encoding.UTF8);
            int at = Array.FindIndex(client, l => l.Contains("public sealed class FollowupResponse"));
            string summary = at >= 1 ? client[at - 1] : "";
            var protocol = System.IO.File.ReadAllLines(System.IO.Path.Combine(root, "Assets/Script/Tour/Research/DeepseekProtocol.cs"), System.Text.Encoding.UTF8);
            int errorFor = Array.FindIndex(protocol, l => l.Contains("public static string ErrorFor("));
            string errorSummary = errorFor >= 1 ? protocol[errorFor - 1] : "";
            Func<string, string, bool> lists = (text, code) => System.Text.RegularExpressions.Regex.IsMatch(text, "(?<![a-z_])" + System.Text.RegularExpressions.Regex.Escape(code) + "(?![a-z_])");
            foreach (string code in new[] { "unset", "network", "timeout", "bad_request", "auth", "balance", "rate_limit", "server_error", "http_", "empty", "bad_response" })
                if (!lists(summary, code)) problems.Add("FollowupResponse 的说明缺 " + code);
            if (!lists(errorSummary, "bad_response")) problems.Add("ErrorFor 的说明缺 bad_response");
            lines.Add(Line(problems.Count == 0, "DeepSeek 注释：FollowupResponse.Error 的说明列全 unset / network / timeout / bad_request / auth / balance / rate_limit / server_error / http_<码> / empty / bad_response，ErrorFor 的说明含 bad_response", problems));
            return lines;
        }

        // ---------------------------------------------------------------- 任务 9：离线核查工具与 App 的 system 逐字相同

        static List<string> ProbeSystemRule()
        {
            var lines = new List<string>();
            string root = System.IO.Directory.GetCurrentDirectory();
            string expected = DeepseekProtocol.SystemPrompt(FollowupKnowledge.Load().ChunksOf("seu_dlt_01")).Replace("\r\n", "\n").TrimEnd('\n');
            string output = null, error = null;
            try
            {
                var info = new System.Diagnostics.ProcessStartInfo("python", "-I \"" + System.IO.Path.Combine(root, "ResearchTools/followup_probe.py") + "\" --dump-system seu_dlt_01")
                {
                    UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8, StandardErrorEncoding = System.Text.Encoding.UTF8,
                };
                info.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
                using (var process = System.Diagnostics.Process.Start(info))
                {
                    output = process.StandardOutput.ReadToEnd();
                    error = process.StandardError.ReadToEnd();
                    process.WaitForExit(20000);
                }
            }
            catch (Exception e)
            {
                lines.Add("SKIP ABC DeepSeek 离线核查工具：找不到 python，不能比对 system（" + e.Message + "）");
                return lines;
            }
            output = (output ?? "").Replace("\r\n", "\n").TrimEnd('\n');
            var problems = new List<string>();
            if (output != expected) problems.Add("不一致：\n--- App ---\n" + expected + "\n--- followup_probe.py ---\n" + output + (string.IsNullOrEmpty(error) ? "" : "\n--- stderr ---\n" + error));
            lines.Add(Line(problems.Count == 0, "DeepSeek 离线核查工具：大礼堂的 system（提示词 + 本站片段），App（DeepseekProtocol.SystemPrompt）和 followup_probe.py --dump-system 逐字相同", problems));
            return lines;
        }

        /// <summary>坏知识库用例里另外三站各一个正常片段（JSON 片段，前面带逗号）。</summary>
        static string RestPlaces()
        {
            var sb = new System.Text.StringBuilder();
            foreach (string id in PlaceIds.Skip(1))
                sb.Append(",{\"placeId\":\"").Append(id).Append("\",\"chunks\":[{\"id\":\"").Append(id).Append("#1\",\"doc\":\"").Append(id).Append(".md\",\"text\":\"乙\"}]}");
            return sb.ToString();
        }
    }
}
#endif
