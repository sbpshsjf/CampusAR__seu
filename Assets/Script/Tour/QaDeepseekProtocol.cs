using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using SRTP.Tour.Research;
using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 叮东对话问答（2026-10-25，设计 §6）：问答改由头显直连 DeepSeek，纯函数。
    /// - 提示词：Resources/Research/qa_prompt.txt（第一行是 PromptMarker，测试的假服务器据此区分问答和追问），{片段列表} 换成当前地点的资料片段；
    /// - 请求：POST {base}/chat/completions，system（提示词 + 片段）+ 本站历史 + 「当前地标：X。用户问题：Q」，关思考模式、JSON 输出、stream false、max_tokens 300；
    /// - 返回：内层 JSON {answer, basis, sources}；answer 去掉 Markdown、超过 MaxAnswerChars 时截到最后一个句末标点（记 trimmed）。
    /// </summary>
    public static class QaDeepseekProtocol
    {
        public const string PromptResourcePath = "Research/qa_prompt";
        public const string ChunksPlaceholder = "{片段列表}";
        public const string PromptMarker = "【叮东问答】";
        public const int MaxTokens = 300;
        public const int MaxAnswerChars = 100;
        public const int DefaultTimeoutSeconds = 15;
        /// <summary>没写 retryCount 时自动重试的次数（设计 §6；场景里是 0）。</summary>
        public const int DefaultRetryCount = 1;
        public const float Temperature = 0.7f;

        static string template;
        static string templateSha = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            template = null;
            templateSha = "";
        }

        static void LoadTemplate()
        {
            if (template != null) return;
            var asset = Resources.Load<TextAsset>(PromptResourcePath);
            if (asset == null)
            {
                Debug.LogError("[QA] 找不到问答提示词 Resources/" + PromptResourcePath + ".txt");
                template = "";
                templateSha = "";
                return;
            }
            template = asset.text;
            using (var sha = SHA256.Create())
                templateSha = BitConverter.ToString(sha.ComputeHash(asset.bytes)).Replace("-", "").ToLowerInvariant();
        }

        public static string PromptTemplate { get { LoadTemplate(); return template; } }

        /// <summary>提示词版本：qa- + 提示词文件 SHA-256 的前 8 位（改了提示词就自动变）。</summary>
        public static string PromptVersion { get { LoadTemplate(); return "qa-" + (templateSha.Length >= 8 ? templateSha.Substring(0, 8) : "none0000"); } }

        public static string SystemPrompt(IList<KbChunk> chunks)
        {
            return (PromptTemplate ?? "").Replace(ChunksPlaceholder, DeepseekProtocol.ChunkList(chunks));
        }

        // ---------------------------------------------------------------- 请求

        public sealed class Request
        {
            public string json = "";
            public KbChunk[] chunks = new KbChunk[0];
        }

        /// <summary>拼一次问答请求：system + history（user / assistant 交替）+ 当前问题；locationId 为空时没有片段、问题里也不带地标。</summary>
        public static Request Build(string model, string locationId, string landmark, string question, IList<KeyValuePair<string, string>> history)
        {
            var chunks = new List<KbChunk>();
            if (!string.IsNullOrEmpty(locationId)) chunks.AddRange(FollowupKnowledge.Load().ChunksOf(locationId));
            var sb = new StringBuilder();
            sb.Append("{\"model\":").Append(Quote(model));
            sb.Append(",\"messages\":[{\"role\":\"system\",\"content\":").Append(Quote(SystemPrompt(chunks))).Append('}');
            if (history != null)
                foreach (var turn in history)
                {
                    // 历史里的回答也写成 JSON：写成纯文字时模型会跟着用纯文字回答（2026-10-25 电脑实测：两轮追问 8/8 不是 JSON）
                    string content = turn.Key == "assistant" ? "{\"answer\": " + Quote(turn.Value) + "}" : turn.Value;
                    sb.Append(",{\"role\":").Append(Quote(turn.Key)).Append(",\"content\":").Append(Quote(content)).Append('}');
                }
            string landmarkName = string.IsNullOrEmpty(locationId) ? "" : landmark;
            sb.Append(",{\"role\":\"user\",\"content\":").Append(Quote(RagflowProtocol.Question(landmarkName, question))).Append("}]");
            sb.Append(",\"thinking\":{\"type\":\"disabled\"},\"response_format\":{\"type\":\"json_object\"},\"stream\":false");
            sb.Append(",\"max_tokens\":").Append(MaxTokens).Append(",\"temperature\":").Append(Temperature.ToString("0.0##", CultureInfo.InvariantCulture)).Append('}');
            return new Request { json = sb.ToString(), chunks = chunks.ToArray() };
        }

        static string Quote(string value)
        {
            var sb = new StringBuilder("\"");
            foreach (char c in value ?? "")
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                        else sb.Append(c);
                        break;
                }
            }
            return sb.Append('"').ToString();
        }

        // ---------------------------------------------------------------- 返回

        public enum Outcome { Answer, Empty, BadResponse }

        public sealed class Parsed
        {
            public Outcome outcome = Outcome.BadResponse;
            public string answer = "";
            public string basis = "unknown";
            public int[] sources = new int[0];
            public bool trimmed;
            public string finishReason = "";
            public int promptTokens, cacheHitTokens, completionTokens;
        }

        [Serializable] sealed class Inner { public string answer; public string basis; public int[] sources; }

        public static Parsed Parse(string body, int chunkCount)
        {
            var outer = DeepseekProtocol.Parse(body);
            var parsed = new Parsed
            {
                finishReason = outer.finishReason,
                promptTokens = outer.promptTokens,
                cacheHitTokens = outer.cacheHitTokens,
                completionTokens = outer.completionTokens,
            };
            if (outer.outcome == DeepseekProtocol.Outcome.BadResponse) return parsed;
            parsed.outcome = Outcome.Empty;
            if (outer.outcome == DeepseekProtocol.Outcome.Empty) return parsed;
            string raw = outer.content.Trim();
            Inner inner = null;
            if (raw.StartsWith("{"))
            {
                try { inner = JsonUtility.FromJson<Inner>(raw); }
                catch (Exception) { }
                if (inner == null) return parsed;
            }
            else inner = new Inner { answer = raw, basis = "", sources = new int[0] }; // 不是 JSON 的纯文字：直接当回答，依据记 unknown
            string answer = Clean(inner.answer);
            if (answer.Length == 0) return parsed;
            bool trimmed;
            parsed.answer = Trim(answer, MaxAnswerChars, out trimmed);
            parsed.trimmed = trimmed;
            string basis = (inner.basis ?? "").Trim().ToLowerInvariant();
            parsed.basis = basis == "kb" || basis == "model" || basis == "mixed" ? basis : "unknown";
            var kept = new List<int>();
            if (inner.sources != null)
                foreach (int i in inner.sources)
                    if (i >= 1 && i <= chunkCount && !kept.Contains(i)) kept.Add(i);
            parsed.sources = kept.ToArray();
            parsed.outcome = Outcome.Answer;
            return parsed;
        }

        static readonly Regex ListMarker = new Regex(@"^\s*(?:[-*•]\s+|\d+(?:[.)]\s+|、))"); // 「1.5米」这样的开头不算编号
        static readonly Regex Symbols = new Regex(@"[*#`>]");
        const string SentenceEnds = "。！？!?";
        const string LineEnds = "。！？!?，、；：,;:";

        /// <summary>去掉 Markdown 符号和行首的列表编号，各行接成一段（前一行末尾没有标点时补「，」），去掉首尾空白。</summary>
        public static string Clean(string answer)
        {
            var sb = new StringBuilder();
            foreach (string raw in (answer ?? "").Replace("\r", "").Split('\n'))
            {
                string line = Symbols.Replace(ListMarker.Replace(raw, ""), "").Trim();
                if (line.Length == 0) continue;
                if (sb.Length > 0 && LineEnds.IndexOf(sb[sb.Length - 1]) < 0) sb.Append('，');
                sb.Append(line);
            }
            return sb.ToString().Trim();
        }

        /// <summary>不超过 max 字原样返回；否则截到前 max 字里最后一个句末标点（含），没有句末标点就取前 max-1 字加「。」。</summary>
        public static string Trim(string answer, int max, out bool trimmed)
        {
            answer = answer ?? "";
            trimmed = answer.Length > max;
            if (!trimmed) return answer;
            for (int i = max - 1; i >= 0; i--)
                if (SentenceEnds.IndexOf(answer[i]) >= 0) return answer.Substring(0, i + 1);
            return answer.Substring(0, max - 1) + "。";
        }

        /// <summary>DeepseekProtocol.ErrorFor 的结果 → 问答失败类型：401 Key、402 余额（都不重试）、429 限流，400 / 422 记 ServerError（不重试），其他按 HTTP 自动重试。</summary>
        public static QAPanelController.QaFailureKind FailureKind(string error)
        {
            switch (error ?? "")
            {
                case "auth": return QAPanelController.QaFailureKind.Auth;
                case "balance": return QAPanelController.QaFailureKind.Balance;
                case "rate_limit": return QAPanelController.QaFailureKind.RateLimit;
                case "bad_request": return QAPanelController.QaFailureKind.ServerError;
                case "timeout": return QAPanelController.QaFailureKind.Timeout;
                case "network": return QAPanelController.QaFailureKind.Network;
                default: return QAPanelController.QaFailureKind.Http;
            }
        }

        /// <summary>片段编号（从 1 开始）→ 来源列表，给问答记录和来源行用。</summary>
        public static RagflowProtocol.Source[] SourcesFor(int[] indices, IList<KbChunk> chunks)
        {
            var list = new List<RagflowProtocol.Source>();
            if (indices != null && chunks != null)
                foreach (int i in indices)
                {
                    if (i < 1 || i > chunks.Count || chunks[i - 1] == null) continue;
                    var c = chunks[i - 1];
                    list.Add(new RagflowProtocol.Source { id = c.id, document_name = c.doc, content = c.text });
                }
            return list.ToArray();
        }
    }
}
