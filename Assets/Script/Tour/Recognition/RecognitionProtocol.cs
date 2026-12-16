using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace SRTP.Tour.Recognition
{
    /// <summary>一次识别请求的结果。Status：ok / unknown / error；error 时 Code 为错误码（方案 §8）。</summary>
    public sealed class RecogResult
    {
        public string Status;
        public string Code;
        public string LandmarkId;
        public int[] Bbox;
        public string View;
        public int PromptTokens, CompletionTokens;
        public long LatencyMs;

        public static RecogResult Error(string code) { return new RecogResult { Status = "error", Code = code }; }
    }

    /// <summary>
    /// 地标识别的 DeepSeek 视觉请求与严格解析（方案 §5，纯函数）：
    /// - 请求：POST {base}/chat/completions，关思考模式、temperature 0、max_tokens 256、JSON 输出、stream false；
    ///   用户消息依次为「身份参考图：&lt;ID&gt;，&lt;中文名&gt;」+ 参考图（每个地标 1 张），然后「当前画面：」+ 当前画面（与 A 包同一种 image_url 写法）。
    /// - 返回：content 必须是恰好含 landmark_id、bbox、view 三个字段的 JSON 对象；任何不符都是 invalid_response，不当作 unknown。
    /// </summary>
    public static class RecognitionProtocol
    {
        public const string PromptVersion = "rg-1";
        public const int MaxTokens = 256;
        public const string Unknown = "unknown";

        public static readonly string[] LandmarkIds = { "seu_sipailou_gate", "seu_qiangongyuan", "seu_meian", "seu_auditorium" };
        static readonly string[] LandmarkNames = { "四牌楼大门", "前工院", "梅庵", "大礼堂" };
        /// <summary>本地地点 ID（TourRouteConfig / TourLandmarkCatalog，2026-10-22 核对）。</summary>
        static readonly string[] PlaceIds = { "seu_door_01", "seu_qian_01", "seu_mei_01", "seu_dlt_01" };

        public static string PlaceIdOf(string landmarkId)
        {
            int i = Array.IndexOf(LandmarkIds, landmarkId);
            return i >= 0 ? PlaceIds[i] : null;
        }

        public static string LandmarkIdOfPlace(string placeId)
        {
            int i = Array.IndexOf(PlaceIds, placeId);
            return i >= 0 ? LandmarkIds[i] : null;
        }

        public static string NameOf(string landmarkId)
        {
            int i = Array.IndexOf(LandmarkIds, landmarkId);
            return i >= 0 ? LandmarkNames[i] : landmarkId;
        }

        public const string ScreenRule = "这是室内验收测试：电脑屏幕、照片或海报上清楚显示的地标外观也算可见，按其中的建筑判断，bbox 按它在整幅当前画面中的位置给出。";

        /// <summary>提示词版本：正式 rg-1；室内验收变体（允许屏幕、照片上的地标）rg-1s。</summary>
        public static string PromptVersionFor(bool acceptScreens) { return acceptScreens ? PromptVersion + "s" : PromptVersion; }

        /// <summary>正式提示词（方案附录 A）。</summary>
        public static string SystemPrompt() { return SystemPrompt(false); }

        /// <summary>
        /// 系统提示词（方案附录 A）；视角列表由 templates.json 生成，每行「ID：说明」。
        /// acceptScreens（仅室内验收，qa_config.json 的 recognitionAcceptScreens）：unknown 的举例去掉「室内」，并加一条 ScreenRule。
        /// </summary>
        public static string SystemPrompt(bool acceptScreens)
        {
            var views = new StringBuilder();
            foreach (var t in OutlineTemplates.All) views.Append('\n').Append(t.Id).Append('：').Append(t.Description);
            return "你是东南大学四牌楼校区导览的建筑识别器。下面先给出四个地标各一张身份参考图，最后一张是游客头显相机拍到的当前画面。" +
                   "判断当前画面中是否清楚可见其中一个地标的外观，只输出 JSON 对象，恰好包含 landmark_id、bbox、view 三个字段。\n" +
                   (acceptScreens ? ScreenRule + "\n" : "") +
                   "- landmark_id：seu_sipailou_gate、seu_qiangongyuan、seu_meian、seu_auditorium 之一；没有清楚可见的地标外观（" +
                   (acceptScreens ? "" : "室内、") + "只有人、只有树、其他建筑、拿不准）时为 unknown。\n" +
                   "- bbox：该地标建筑主体在当前画面中的范围 [左,上,右,下]，0–1000 整数，[0,0] 为左上角；unknown 时为 null。框住建筑主体，不包括喷泉、树和人。\n" +
                   "- view：从下列视角中选最接近的一个；拿不准为 null；unknown 时为 null。" + views + "\n" +
                   "示例：{\"landmark_id\":\"seu_auditorium\",\"bbox\":[312,205,688,742],\"view\":\"auditorium-fountain-clear\"}";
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

        static void AppendText(StringBuilder sb, string text) { sb.Append("{\"type\":\"text\",\"text\":").Append(Quote(text)).Append('}'); }

        static void AppendImage(StringBuilder sb, byte[] jpeg)
        {
            sb.Append("{\"type\":\"image_url\",\"image_url\":{\"url\":\"data:image/jpeg;base64,").Append(Convert.ToBase64String(jpeg ?? new byte[0])).Append("\"}}");
        }

        /// <summary>请求体（不含 Key；Key 只放在 Authorization 头里）。refs：地标 ID → 参考图 JPEG，按给定顺序。</summary>
        public static string BuildBody(string model, IList<KeyValuePair<string, byte[]>> refs, byte[] frameJpeg)
        {
            return BuildBody(model, refs, frameJpeg, false);
        }

        public static string BuildBody(string model, IList<KeyValuePair<string, byte[]>> refs, byte[] frameJpeg, bool acceptScreens)
        {
            var sb = new StringBuilder();
            sb.Append("{\"model\":").Append(Quote(model));
            sb.Append(",\"messages\":[{\"role\":\"system\",\"content\":").Append(Quote(SystemPrompt(acceptScreens))).Append("},{\"role\":\"user\",\"content\":[");
            if (refs != null)
                foreach (var r in refs)
                {
                    AppendText(sb, "身份参考图：" + r.Key + "，" + NameOf(r.Key));
                    sb.Append(',');
                    AppendImage(sb, r.Value);
                    sb.Append(',');
                }
            AppendText(sb, "当前画面：");
            sb.Append(',');
            AppendImage(sb, frameJpeg);
            sb.Append("]}]");
            sb.Append(",\"thinking\":{\"type\":\"disabled\"},\"temperature\":0,\"max_tokens\":").Append(MaxTokens);
            sb.Append(",\"response_format\":{\"type\":\"json_object\"},\"stream\":false}");
            return sb.ToString();
        }

        // ---------------------------------------------------------------- 返回

        [Serializable] sealed class RawMessage { public string role; public string content; }
        [Serializable] sealed class RawChoice { public RawMessage message; public string finish_reason; }
        [Serializable] sealed class RawUsage { public int prompt_tokens; public int completion_tokens; }
        [Serializable] sealed class RawResponse { public RawChoice[] choices; public RawUsage usage; }

        /// <summary>
        /// 超时 → timeout，网络 → network；HTTP 401 auth、402 balance、429 rate、5xx 及其他非 2xx → server；
        /// 200 时严格校验 content（见类说明），不合法 → invalid_response。LatencyMs 由调用方填。
        /// </summary>
        public static RecogResult Parse(long httpCode, string body, bool timedOut, bool networkError)
        {
            if (timedOut) return RecogResult.Error("timeout");
            if (networkError) return RecogResult.Error("network");
            if (httpCode == 401) return RecogResult.Error("auth");
            if (httpCode == 402) return RecogResult.Error("balance");
            if (httpCode == 429) return RecogResult.Error("rate");
            if (httpCode < 200 || httpCode >= 300) return RecogResult.Error("server");

            RawResponse raw = null;
            try { raw = JsonUtility.FromJson<RawResponse>(body ?? ""); }
            catch (Exception) { }
            if (raw == null || raw.choices == null || raw.choices.Length == 0 || raw.choices[0] == null || raw.choices[0].message == null)
                return RecogResult.Error("invalid_response");
            var result = Validate(raw.choices[0].message.content);
            if (raw.usage != null)
            {
                result.PromptTokens = raw.usage.prompt_tokens;
                result.CompletionTokens = raw.usage.completion_tokens;
            }
            return result;
        }

        static RecogResult Validate(string content)
        {
            Dictionary<string, object> o;
            try { o = ParseJson(content ?? "") as Dictionary<string, object>; }
            catch (FormatException) { o = null; }
            if (o == null || o.Count != 3 || !o.ContainsKey("landmark_id") || !o.ContainsKey("bbox") || !o.ContainsKey("view"))
                return RecogResult.Error("invalid_response");
            string landmark = o["landmark_id"] as string;
            object bbox = o["bbox"], view = o["view"];
            if (landmark == Unknown)
                return bbox == null && view == null ? new RecogResult { Status = "unknown" } : RecogResult.Error("invalid_response");
            if (Array.IndexOf(LandmarkIds, landmark) < 0) return RecogResult.Error("invalid_response");

            var list = bbox as List<object>;
            if (list == null || list.Count != 4) return RecogResult.Error("invalid_response");
            var box = new int[4];
            for (int i = 0; i < 4; i++)
            {
                var n = list[i] as JsonNumber;
                int v;
                if (n == null || !n.IsInteger || !int.TryParse(n.Raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v) || v < 0 || v > 1000)
                    return RecogResult.Error("invalid_response");
                box[i] = v;
            }
            if (box[0] >= box[2] || box[1] >= box[3]) return RecogResult.Error("invalid_response");

            string viewId = null;
            if (view != null)
            {
                viewId = view as string;
                var template = viewId != null ? OutlineTemplates.Find(viewId) : null;
                if (template == null || template.LandmarkId != landmark) return RecogResult.Error("invalid_response");
            }
            return new RecogResult { Status = "ok", LandmarkId = landmark, Bbox = box, View = viewId };
        }

        // ---------------------------------------------------------------- 严格 JSON

        /// <summary>JSON 数字的原文；IsInteger 表示没有小数点和指数。</summary>
        public sealed class JsonNumber
        {
            public string Raw;
            public bool IsInteger;
        }

        /// <summary>
        /// 最小的严格 JSON 解析：对象 → Dictionary（重复键报错），数组 → List，字符串 → string，数字 → JsonNumber，true/false → bool，null → null。
        /// 整段必须恰好是一个值（前后只允许空白）；不合法时抛 FormatException。
        /// </summary>
        public static object ParseJson(string text)
        {
            int at = 0;
            object value = ReadValue(text, ref at);
            SkipSpace(text, ref at);
            if (at != text.Length) throw new FormatException("trailing content");
            return value;
        }

        static void SkipSpace(string s, ref int at)
        {
            while (at < s.Length && (s[at] == ' ' || s[at] == '\t' || s[at] == '\n' || s[at] == '\r')) at++;
        }

        static object ReadValue(string s, ref int at)
        {
            SkipSpace(s, ref at);
            if (at >= s.Length) throw new FormatException("unexpected end");
            char c = s[at];
            if (c == '{') return ReadObject(s, ref at);
            if (c == '[') return ReadArray(s, ref at);
            if (c == '"') return ReadString(s, ref at);
            if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber(s, ref at);
            if (Literal(s, ref at, "true")) return true;
            if (Literal(s, ref at, "false")) return false;
            if (Literal(s, ref at, "null")) return null;
            throw new FormatException("unexpected character");
        }

        static bool Literal(string s, ref int at, string word)
        {
            if (string.CompareOrdinal(s, at, word, 0, word.Length) != 0) return false;
            at += word.Length;
            return true;
        }

        static Dictionary<string, object> ReadObject(string s, ref int at)
        {
            var o = new Dictionary<string, object>();
            at++;
            SkipSpace(s, ref at);
            if (at < s.Length && s[at] == '}') { at++; return o; }
            while (true)
            {
                SkipSpace(s, ref at);
                if (at >= s.Length || s[at] != '"') throw new FormatException("key expected");
                string key = ReadString(s, ref at);
                SkipSpace(s, ref at);
                if (at >= s.Length || s[at] != ':') throw new FormatException("colon expected");
                at++;
                if (o.ContainsKey(key)) throw new FormatException("duplicate key");
                o[key] = ReadValue(s, ref at);
                SkipSpace(s, ref at);
                if (at < s.Length && s[at] == ',') { at++; continue; }
                if (at < s.Length && s[at] == '}') { at++; return o; }
                throw new FormatException("comma or brace expected");
            }
        }

        static List<object> ReadArray(string s, ref int at)
        {
            var list = new List<object>();
            at++;
            SkipSpace(s, ref at);
            if (at < s.Length && s[at] == ']') { at++; return list; }
            while (true)
            {
                list.Add(ReadValue(s, ref at));
                SkipSpace(s, ref at);
                if (at < s.Length && s[at] == ',') { at++; continue; }
                if (at < s.Length && s[at] == ']') { at++; return list; }
                throw new FormatException("comma or bracket expected");
            }
        }

        static string ReadString(string s, ref int at)
        {
            var sb = new StringBuilder();
            at++;
            while (at < s.Length)
            {
                char c = s[at++];
                if (c == '"') return sb.ToString();
                if (c < 0x20) throw new FormatException("control character in string");
                if (c != '\\') { sb.Append(c); continue; }
                if (at >= s.Length) break;
                char e = s[at++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        int code;
                        if (at + 4 > s.Length || !int.TryParse(s.Substring(at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out code))
                            throw new FormatException("bad unicode escape");
                        sb.Append((char)code);
                        at += 4;
                        break;
                    default: throw new FormatException("bad escape");
                }
            }
            throw new FormatException("unterminated string");
        }

        static JsonNumber ReadNumber(string s, ref int at)
        {
            int start = at;
            bool integer = true;
            if (s[at] == '-') at++;
            if (at >= s.Length || !char.IsDigit(s[at])) throw new FormatException("bad number");
            if (s[at] == '0') at++;
            else while (at < s.Length && char.IsDigit(s[at])) at++;
            if (at < s.Length && s[at] == '.')
            {
                integer = false;
                at++;
                if (at >= s.Length || !char.IsDigit(s[at])) throw new FormatException("bad number");
                while (at < s.Length && char.IsDigit(s[at])) at++;
            }
            if (at < s.Length && (s[at] == 'e' || s[at] == 'E'))
            {
                integer = false;
                at++;
                if (at < s.Length && (s[at] == '+' || s[at] == '-')) at++;
                if (at >= s.Length || !char.IsDigit(s[at])) throw new FormatException("bad number");
                while (at < s.Length && char.IsDigit(s[at])) at++;
            }
            return new JsonNumber { Raw = s.Substring(start, at - start), IsInteger = integer };
        }
    }
}
