using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace SRTP.Tour.Research
{
    /// <summary>
    /// C 组 AI 追问改由 DeepSeek 直连生成（2026-10-18，方案 §5），纯函数：
    /// - 提示词：Resources/Research/followup_prompt.txt（方案附录 A，App 和 ResearchTools/followup_probe.py 共用一份），
    ///   其中的 {片段列表} 换成本站片段「[片段i]（文档名）正文」（从 1 编号，每行一个）；
    /// - 请求：POST {base}/chat/completions，关思考模式、JSON 输出、stream false、max_tokens 400、temperature 0.7；
    /// - 返回：取 choices[0].message.content、finish_reason 和 token 用量；错误按 HTTP 码细分。
    /// 开始页检查用 GET {base}/user/balance（不调用大模型）。
    /// </summary>
    public static class DeepseekProtocol
    {
        public const string PromptResourcePath = "Research/followup_prompt";
        public const string ChunksPlaceholder = "{片段列表}";
        public const string NoChunksLine = "（本站没有资料片段）";
        public const int MaxTokens = 400;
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
                Debug.LogError("[Research] 找不到追问提示词 Resources/" + PromptResourcePath + ".txt");
                template = "";
                templateSha = "";
                return;
            }
            template = asset.text;
            using (var sha = SHA256.Create())
                templateSha = BitConverter.ToString(sha.ComputeHash(asset.bytes)).Replace("-", "").ToLowerInvariant();
        }

        public static string PromptTemplate { get { LoadTemplate(); return template; } }
        public static string PromptSha256 { get { LoadTemplate(); return templateSha; } }

        /// <summary>提示词版本：ds- + 提示词文件 SHA-256 的前 8 位（改了提示词就自动变）。</summary>
        public static string PromptVersion { get { string sha = PromptSha256; return "ds-" + (sha.Length >= 8 ? sha.Substring(0, 8) : "none"); } }

        public static string ChunkList(IList<KbChunk> chunks)
        {
            if (chunks == null || chunks.Count == 0) return NoChunksLine;
            var sb = new StringBuilder();
            for (int i = 0; i < chunks.Count; i++)
            {
                if (i > 0) sb.Append('\n');
                var c = chunks[i];
                sb.Append("[片段").Append(i + 1).Append("]（").Append(c != null ? c.doc : "").Append('）').Append(c != null ? c.text : "");
            }
            return sb.ToString();
        }

        public static string SystemPrompt(IList<KbChunk> chunks)
        {
            return (PromptTemplate ?? "").Replace(ChunksPlaceholder, ChunkList(chunks));
        }

        static string Root(string baseUrl)
        {
            return (baseUrl ?? "").Trim().TrimEnd('/');
        }

        public static string CompletionsUrl(string baseUrl) { return Root(baseUrl) + "/chat/completions"; }
        public static string BalanceUrl(string baseUrl) { return Root(baseUrl) + "/user/balance"; }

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

        public static string RequestJson(string model, string systemPrompt, string userMessage)
        {
            return "{\"model\":" + Quote(model)
                + ",\"messages\":[{\"role\":\"system\",\"content\":" + Quote(systemPrompt) + "},{\"role\":\"user\",\"content\":" + Quote(userMessage) + "}]"
                + ",\"thinking\":{\"type\":\"disabled\"},\"response_format\":{\"type\":\"json_object\"},\"stream\":false"
                + ",\"max_tokens\":" + MaxTokens + ",\"temperature\":" + Temperature.ToString("0.0##", CultureInfo.InvariantCulture) + "}";
        }

        // ---------------------------------------------------------------- 返回

        public enum Outcome { Answer, Empty, BadResponse }

        public sealed class Parsed
        {
            public Outcome outcome = Outcome.BadResponse;
            public string content = "";
            public string finishReason = "";
            public int promptTokens, cacheHitTokens, completionTokens;
        }

        [Serializable] sealed class RawMessage { public string role; public string content; }
        [Serializable] sealed class RawChoice { public RawMessage message; public string finish_reason; }
        [Serializable] sealed class RawUsage { public int prompt_tokens; public int completion_tokens; public int prompt_cache_hit_tokens; }
        [Serializable] sealed class RawResponse { public RawChoice[] choices; public RawUsage usage; }

        public static Parsed Parse(string body)
        {
            var parsed = new Parsed();
            RawResponse raw = null;
            try { raw = JsonUtility.FromJson<RawResponse>(body ?? ""); }
            catch (Exception) { }
            if (raw == null || raw.choices == null || raw.choices.Length == 0 || raw.choices[0] == null) return parsed;
            var choice = raw.choices[0];
            parsed.finishReason = choice.finish_reason ?? "";
            if (raw.usage != null)
            {
                parsed.promptTokens = raw.usage.prompt_tokens;
                parsed.completionTokens = raw.usage.completion_tokens;
                parsed.cacheHitTokens = raw.usage.prompt_cache_hit_tokens;
            }
            parsed.content = choice.message != null ? choice.message.content ?? "" : "";
            parsed.outcome = string.IsNullOrWhiteSpace(parsed.content) ? Outcome.Empty : Outcome.Answer;
            return parsed;
        }

        /// <summary>请求没成功时的细分：timeout / network / bad_request（400、422）/ auth（401）/ balance（402）/ rate_limit（429）/ server_error（500、503）/ http_&lt;码&gt;；
        /// 下载处理出错（DataProcessingError，HTTP 码多半是 200）或没有状态码时 bad_response。</summary>
        public static string ErrorFor(UnityWebRequest.Result result, long code, string error)
        {
            if (result == UnityWebRequest.Result.ConnectionError)
                return (error ?? "").IndexOf("timeout", StringComparison.OrdinalIgnoreCase) >= 0 ? "timeout" : "network";
            if (result == UnityWebRequest.Result.DataProcessingError) return "bad_response"; // 终审小问题 6：不记成 http_200
            switch (code)
            {
                case 400:
                case 422: return "bad_request";
                case 401: return "auth";
                case 402: return "balance";
                case 429: return "rate_limit";
                case 500:
                case 503: return "server_error";
                default: return code > 0 ? "http_" + code : "bad_response";
            }
        }

        /// <summary>本次发出的片段 → 来源列表（下标 i 对应编号 i+1），供 FollowupProtocol.Verify 核对。</summary>
        public static RagflowProtocol.Source[] AsSources(IList<KbChunk> chunks)
        {
            var list = new List<RagflowProtocol.Source>();
            if (chunks != null)
                foreach (var c in chunks)
                    list.Add(new RagflowProtocol.Source { id = c != null ? c.id : "", document_name = c != null ? c.doc : "", content = c != null ? c.text : "" });
            return list.ToArray();
        }
    }
}
