using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// RAGFlow 接入（2026-10-08）：RAGFlow 问答接口（OpenAI 兼容）的地址、请求体和返回解析。全是纯函数，回归检查直接调用。
    ///
    /// 接口来自队友的《Unity / PICO 4 接入本机 RAGFlow》和其中的 RagflowArClient.cs（请求格式、引用标记清理、来源去重沿用它的写法）：
    /// - POST {服务器}/api/v1/openai/{Chat ID}/chat/completions，头部 Authorization: Bearer {RAGFlow API Key}；
    /// - 请求体 {"model":"model","messages":[{"role":"user","content":"当前地标：梅庵。用户问题：…"}],"stream":false,"extra_body":{"reference":true}}；
    /// - 回答在 choices[0].message.content，其中的 [ID:n] 对应 choices[0].message.reference[n]（来源文档 document_name）；
    /// - 出错时返回 {"code":…,"message":…}：Key 不对是 HTTP 401 + code 401（2026-10-08 对队友服务器实测），
    ///   也可能是 HTTP 200 + code≠0。
    /// 另外两个只读接口用于「测试」（不调用大模型）：GET /api/v1/system/healthz、GET /api/v1/chats?id=…（要 Key）。
    /// </summary>
    public static class RagflowProtocol
    {
        public const string Model = "model";
        public const string HealthPath = "/api/v1/system/healthz";
        /// <summary>RAGFlow 写在回答开头的出错标记。</summary>
        public const string ErrorPrefix = "**ERROR**";

        [Serializable]
        public sealed class Source
        {
            public string id;
            public string document_id;
            public string document_name;
            public string dataset_id;
            // A/C 实验（2026-10-16）：来源显示要用的字段。positions 是二维数组（JsonUtility 解析不了），Parse 用正则按顺序补进 positionsText。
            public string content;
            public float similarity;
            [NonSerialized] public string positionsText = "";
        }

        [Serializable] sealed class ChatMessage { public string role; public string content; }
        [Serializable] sealed class ExtraBody { public bool reference; }

        [Serializable]
        sealed class CompletionRequest
        {
            public string model;
            public ChatMessage[] messages;
            public bool stream;
            public ExtraBody extra_body;
        }

        [Serializable] sealed class Answer { public string content; public Source[] reference; }
        [Serializable] sealed class Choice { public Answer message; }

        /// <summary>code 用 int.MinValue 表示"返回里没有 code"（正常回答是 OpenAI 格式，没有这一项）。</summary>
        [Serializable]
        sealed class CompletionResponse
        {
            public Choice[] choices;
            public int code = int.MinValue;
            public string message;
        }

        [Serializable] sealed class ChatInfo { public string id; public string name; }

        /// <summary>助手列表的旧格式：data 是数组。</summary>
        [Serializable]
        sealed class ChatsResponse
        {
            public int code = int.MinValue;
            public string message;
            public ChatInfo[] data;
        }

        /// <summary>助手列表的新格式（2026-10-08 队友服务器实测，带 X-Api-Source: go）：data 是 {"total":1,"chats":[…]}。</summary>
        [Serializable] sealed class ChatsPage { public int total; public ChatInfo[] chats; }

        [Serializable]
        sealed class ChatsPageResponse
        {
            public int code = int.MinValue;
            public string message;
            public ChatsPage data;
        }

        // ---------------------------------------------------------------- 地址

        /// <summary>
        /// 问答请求的完整地址。服务器地址三种写法都可以：
        /// 根地址（http://192.0.2.12:9380）、OpenAI Base URL（…/api/v1/openai/{id}）、完整 POST 地址（…/chat/completions）。
        /// </summary>
        public static string CompletionsUrl(string server, string chatId)
        {
            string url = (server ?? "").Trim();
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return url;
            string path = uri.AbsolutePath.TrimEnd('/');
            if (path.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)) return url;
            if (path.Length == 0) return RootUrl(url) + "/api/v1/openai/" + Uri.EscapeDataString((chatId ?? "").Trim()) + "/chat/completions";
            return url.TrimEnd('/') + "/chat/completions";
        }

        /// <summary>只保留 http(s)://主机:端口。</summary>
        public static string RootUrl(string server)
        {
            Uri uri;
            return Uri.TryCreate((server ?? "").Trim(), UriKind.Absolute, out uri) ? uri.GetLeftPart(UriPartial.Authority) : (server ?? "").Trim().TrimEnd('/');
        }

        public static string HealthUrl(string server)
        {
            return RootUrl(server) + HealthPath;
        }

        public static string ChatsUrl(string server, string chatId)
        {
            return RootUrl(server) + "/api/v1/chats?id=" + Uri.EscapeDataString((chatId ?? "").Trim()) + "&page=1&page_size=1";
        }

        // ---------------------------------------------------------------- 请求

        /// <summary>把地标名称拼进问题，补足「它」之类的指代（队友的说明：检索仍由助手关联的全部知识库完成）。</summary>
        public static string Question(string landmarkName, string question)
        {
            string q = (question ?? "").Trim();
            return string.IsNullOrWhiteSpace(landmarkName) ? q : "当前地标：" + landmarkName.Trim() + "。用户问题：" + q;
        }

        public static string RequestJson(string content)
        {
            return JsonUtility.ToJson(new CompletionRequest
            {
                model = Model,
                messages = new[] { new ChatMessage { role = "user", content = content ?? "" } },
                stream = false,
                extra_body = new ExtraBody { reference = true },
            });
        }

        /// <summary>
        /// A/B/C（2026-10-17）：带上下文的请求体。messages 依次是 (role, content)，role 为 user / assistant，最后一条必须是 user（当前问题）；
        /// 空列表或最后一条不是 user 时抛 ArgumentException。stream、extra_body.reference 与单轮相同。
        /// </summary>
        public static string RequestJson(IList<KeyValuePair<string, string>> messages)
        {
            if (messages == null || messages.Count == 0) throw new ArgumentException("messages 不能为空");
            if (messages[messages.Count - 1].Key != "user") throw new ArgumentException("最后一条 message 必须是 user（当前问题）");
            var list = new ChatMessage[messages.Count];
            for (int i = 0; i < messages.Count; i++) list[i] = new ChatMessage { role = messages[i].Key, content = messages[i].Value ?? "" };
            return JsonUtility.ToJson(new CompletionRequest { model = Model, messages = list, stream = false, extra_body = new ExtraBody { reference = true } });
        }

        /// <summary>DeepSeek 追问（2026-10-18，方案 §7）：RAGFlow 助手查不到资料时的固定回答（系统提示词规定）。</summary>
        public const string NotFoundMarker = "知识库中未找到您要的答案";

        /// <summary>回答是不是 RAGFlow 的「未找到」。</summary>
        public static bool IsNotFound(string answer)
        {
            return !string.IsNullOrEmpty(answer) && answer.Contains(NotFoundMarker);
        }

        /// <summary>日志里只显示 Key 的末 4 位。</summary>
        public static string Mask(string key)
        {
            key = (key ?? "").Trim();
            if (key.Length == 0) return "（未设置）";
            return "****" + (key.Length > 8 ? key.Substring(key.Length - 4) : "") + "（" + key.Length + " 位）";
        }

        // ---------------------------------------------------------------- 返回

        public enum Outcome { Answer, Auth, ServerError, Empty, ParseError }

        public sealed class Parsed
        {
            public Outcome outcome;
            /// <summary>去掉引用标记后的回答（显示用）。</summary>
            public string answer = "";
            /// <summary>原始回答（带 [ID:n]）。</summary>
            public string rawAnswer = "";
            public Source[] sources = new Source[0];
            /// <summary>返回里的 code；没有时为 0。</summary>
            public int code;
            /// <summary>服务器的出错说明（例如 "Invalid access token"）。</summary>
            public string message = "";
        }

        /// <summary>Key 不对、没有权限一类的 code（HTTP 状态码同样适用）。</summary>
        public static bool IsAuthCode(long code)
        {
            return code == 401 || code == 403 || code == 108 || code == 109;
        }

        /// <summary>解析问答接口的返回。httpCode 为 401 / 403 时一律算 Key 的问题。</summary>
        public static Parsed Parse(string body, long httpCode)
        {
            var result = new Parsed();
            var response = new CompletionResponse();
            bool parsed = false;
            if (!string.IsNullOrWhiteSpace(body))
            {
                try { JsonUtility.FromJsonOverwrite(body, response); parsed = true; }
                catch (Exception) { }
            }
            bool hasCode = parsed && response.code != int.MinValue;
            result.code = hasCode ? response.code : 0;
            result.message = parsed && response.message != null ? response.message : "";

            if (IsAuthCode(httpCode) || (hasCode && IsAuthCode(response.code)))
            {
                result.outcome = Outcome.Auth;
                return result;
            }
            if (string.IsNullOrWhiteSpace(body))
            {
                result.outcome = Outcome.Empty;
                return result;
            }
            if (!parsed)
            {
                result.outcome = Outcome.ParseError;
                return result;
            }
            var first = response.choices != null && response.choices.Length > 0 ? response.choices[0] : null;
            string content = first != null && first.message != null ? first.message.content : null;
            // RAGFlow 把大模型那一步的出错写在回答里、HTTP 仍是 200，例如（2026-10-08 实测）：
            // "**ERROR**: prompt uses 2685 tokens, leaving no completion capacity for model max_tokens 1000"
            string trimmed = (content ?? "").TrimStart();
            if (trimmed.StartsWith(ErrorPrefix, StringComparison.Ordinal))
            {
                result.outcome = Outcome.ServerError;
                result.rawAnswer = content;
                result.message = trimmed.Substring(ErrorPrefix.Length).TrimStart(':', '：', ' ').Trim();
                return result;
            }
            if (!string.IsNullOrWhiteSpace(content) && (!hasCode || response.code == 0))
            {
                result.outcome = Outcome.Answer;
                result.rawAnswer = content;
                result.answer = CleanAnswer(content);
                result.sources = first.message.reference ?? new Source[0];
                FillPositions(body, result.sources);
                if (result.answer.Length == 0) result.outcome = Outcome.Empty;
                return result;
            }
            if (hasCode && response.code != 0)
            {
                result.outcome = Outcome.ServerError;
                return result;
            }
            result.outcome = first != null ? Outcome.Empty : Outcome.ParseError;
            return result;
        }

        static readonly Regex Citation = new Regex(@"\[ID:\s*\d+\]|##\d+\$\$", RegexOptions.IgnoreCase);
        static readonly Regex Think = new Regex(@"<think>[\s\S]*?</think>", RegexOptions.IgnoreCase);
        static readonly Regex SpaceBeforePunctuation = new Regex(@"[ \t]+(?=[，。！？；：、）」』,.!?;:)])");
        static readonly Regex Spaces = new Regex(@"[ \t]{2,}");

        /// <summary>
        /// 显示和朗读用的回答：去掉引用标记 [ID:n]（旧版的 ##n$$）和推理模型的 &lt;think&gt;…&lt;/think&gt;，
        /// 再把标记留下的「 。」之类的空格收拢。
        /// </summary>
        public static string CleanAnswer(string text)
        {
            text = Think.Replace(text ?? "", "");
            text = Citation.Replace(text, "");
            text = SpaceBeforePunctuation.Replace(text, "");
            text = Spaces.Replace(text, " ");
            return text.Trim();
        }

        /// <summary>来源文档名去重后用「、」连接（日志用）；没有时返回空字符串。</summary>
        public static string SourceNames(Source[] sources)
        {
            var names = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (sources != null)
                foreach (var source in sources)
                    if (source != null && !string.IsNullOrEmpty(source.document_name) && seen.Add(source.document_name))
                        names.Add(source.document_name);
            return string.Join("、", names.ToArray());
        }

        // ---------------------------------------------------------------- A/C 实验：来源显示（2026-10-16，两组相同）

        public const string SourcesHeading = "【资料来源】";
        public const string NoSourcesText = "【本回答没有引用资料】";

        static readonly Regex PositionsField = new Regex(@"""positions""\s*:\s*(\[\s*\]|\[\s*\[.*?\]\s*\])");

        /// <summary>按引用的顺序把每条的 positions 原文（例如 [[2,1,1,1,1]]）补进 positionsText；条数对不上时不补。</summary>
        static void FillPositions(string body, Source[] sources)
        {
            if (sources == null || sources.Length == 0 || string.IsNullOrEmpty(body)) return;
            var matches = PositionsField.Matches(body);
            if (matches.Count != sources.Length) return;
            for (int i = 0; i < sources.Length; i++)
                if (sources[i] != null) sources[i].positionsText = Regex.Replace(matches[i].Groups[1].Value, @"\s+", "");
        }

        public sealed class SourceLine
        {
            public string documentName = "";
            public string chunkIds = "";
            public string excerpt = "";
        }

        /// <summary>按片段 id 去重（没有 id 时按文档 id + 正文），保持接口顺序。实测同一片段会在引用里重复好几次。</summary>
        public static Source[] Distinct(Source[] sources)
        {
            var list = new List<Source>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            if (sources != null)
                foreach (var s in sources)
                {
                    if (s == null) continue;
                    string key = !string.IsNullOrEmpty(s.id) ? "id:" + s.id : "doc:" + s.document_id + "|" + s.content;
                    if (seen.Add(key)) list.Add(s);
                }
            return list.ToArray();
        }

        /// <summary>
        /// 显示用的来源行：先按片段 id 去重，再把「文档名 + 正文」相同的合成一行（实测同一文档在 seu_mei_01 和 seu_global 各有一份），
        /// 片段编号取前 6 位、用「、」连接；摘录取正文（问答体取「答：」后面的部分），最多 excerptChars 字，超出用 ... 结尾。
        /// </summary>
        public static List<SourceLine> SourceLines(Source[] sources, int excerptChars = 40)
        {
            var rows = new List<SourceLine>();
            var keys = new List<string>();
            foreach (var s in Distinct(sources))
            {
                string excerpt = Excerpt(s.content, excerptChars);
                string name = string.IsNullOrEmpty(s.document_name) ? "（未命名文档）" : s.document_name;
                string key = name + "|" + Excerpt(s.content, 100000);
                string id = string.IsNullOrEmpty(s.id) ? "" : (s.id.Length > 6 ? s.id.Substring(0, 6) : s.id);
                int index = keys.IndexOf(key);
                if (index >= 0)
                {
                    if (id.Length > 0) rows[index].chunkIds = rows[index].chunkIds.Length > 0 ? rows[index].chunkIds + "、" + id : id;
                    continue;
                }
                keys.Add(key);
                rows.Add(new SourceLine { documentName = name, chunkIds = id, excerpt = excerpt });
            }
            return rows;
        }

        static readonly Regex QaPrefix = new Regex(@"^\s*(问|答|Q|A)\s*[：:]\s*");

        /// <summary>片段正文的摘录：去掉 # 和换行；问答体只取答案；最多 max 字，超出时截短并以 ... 结尾。</summary>
        public static string Excerpt(string content, int max)
        {
            var lines = (content ?? "").Replace("\r", "").Split('\n');
            string answer = null;
            var parts = new List<string>();
            foreach (string raw in lines)
            {
                string line = raw.Trim().TrimStart('#').Trim();
                if (line.Length == 0) continue;
                var m = QaPrefix.Match(line);
                if (m.Success)
                {
                    string kind = m.Groups[1].Value;
                    line = line.Substring(m.Length);
                    if ((kind == "答" || kind == "A") && answer == null) answer = line;
                    if (kind == "问" || kind == "Q") continue;
                }
                parts.Add(line);
            }
            string text = Spaces.Replace(answer ?? string.Join(" ", parts.ToArray()), " ").Trim();
            var info = new System.Globalization.StringInfo(text);
            if (info.LengthInTextElements <= max) return text;
            return info.SubstringByTextElements(0, Math.Max(1, max - 3)) + "...";
        }

        /// <summary>回答后面显示的来源文字；没有引用时如实说明（不编造）。</summary>
        public static string SourceBlock(Source[] sources)
        {
            var rows = SourceLines(sources);
            if (rows.Count == 0) return NoSourcesText;
            var sb = new System.Text.StringBuilder(SourcesHeading);
            for (int i = 0; i < rows.Count; i++)
            {
                sb.Append('\n').Append(i + 1).Append(". ").Append(rows[i].documentName);
                if (rows[i].chunkIds.Length > 0) sb.Append("（片段 ").Append(rows[i].chunkIds).Append('）');
                if (rows[i].excerpt.Length > 0) sb.Append("\n「").Append(rows[i].excerpt).Append('」');
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- 「测试」用的只读接口

        static readonly Regex HealthOk = new Regex("\"status\"\\s*:\\s*\"ok\"");

        public static bool IsHealthy(string body)
        {
            return HealthOk.IsMatch(body ?? "");
        }

        public enum ChatCheck { Ok, BadKey, NoChat, Error }

        static readonly Regex DataIsObject = new Regex("\"data\"\\s*:\\s*\\{");

        /// <summary>
        /// 解析 GET /api/v1/chats?id=… 的返回：Key 有效且能看到这个助手时为 Ok，name 是助手名称。
        /// 两种格式都认：data 是数组（旧版），或 data 是 {"total":…,"chats":[…]}（2026-10-08 队友服务器实测）。
        /// </summary>
        public static ChatCheck ParseChats(string body, long httpCode, out string name, out string message)
        {
            name = "";
            message = "";
            int code = int.MinValue;
            ChatInfo[] chats = null;
            bool parsed = false;
            if (!string.IsNullOrWhiteSpace(body))
            {
                try
                {
                    if (DataIsObject.IsMatch(body))
                    {
                        var page = new ChatsPageResponse();
                        JsonUtility.FromJsonOverwrite(body, page);
                        code = page.code;
                        message = page.message ?? "";
                        chats = page.data != null ? page.data.chats : null;
                    }
                    else
                    {
                        var list = new ChatsResponse();
                        JsonUtility.FromJsonOverwrite(body, list);
                        code = list.code;
                        message = list.message ?? "";
                        chats = list.data;
                    }
                    parsed = true;
                }
                catch (Exception) { }
            }
            if (IsAuthCode(httpCode) || (parsed && IsAuthCode(code))) return ChatCheck.BadKey;
            if (!parsed || code == int.MinValue) return ChatCheck.Error;
            if (code == 0 && chats != null && chats.Length > 0)
            {
                name = chats[0] != null ? chats[0].name ?? "" : "";
                return ChatCheck.Ok;
            }
            return code == 0 || code == 102 ? ChatCheck.NoChat : ChatCheck.Error;
        }

        /// <summary>日志用：太长的返回只留前 max 个字。</summary>
        public static string Clip(string text, int max)
        {
            text = text ?? "";
            return text.Length > max ? text.Substring(0, max) + "…（共 " + text.Length + " 字）" : text;
        }
    }
}
