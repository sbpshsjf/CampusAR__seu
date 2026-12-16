using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SRTP.Tour.Research
{
    /// <summary>
    /// C 组 AI 关联追问的请求和返回（A/B/C 2026-10-17，方案 §6.3），纯函数：
    /// - BuildUserMessage：发给「AR追问」助手的用户消息（地标、已播放的讲解、编号对话（回答只含已呈现部分）、已问 / 已跳过 / 显示过没接受的问题）；
    /// - TryParse：宽松解析助手返回的 JSON（去掉 &lt;think&gt;、```json 围栏、[ID:n] 引用标记，取第一个配平的 {…}）；
    /// - Verify：App 的核对（方案 §6.3.4 第 3–7 步：none 归类 → 来源属于本站 → 接续已有轮次 → 明显重复 → 问句 4～40 字），通过时补全角问号。
    /// ResearchTools/followup_probe.py 用同样的消息格式（回归检查逐字比对）。
    /// DeepSeek 追问（2026-10-18，方案 §5.2–5.3）：返回多一个 basis（kb / model / mixed）；SourceRule.Deepseek 下来源可以为空，
    /// 非空时编号按 1 起精确对应本次发出的片段，本站归属由「只发本站片段」保证，不再按文档名前缀判断。
    /// </summary>
    public static class FollowupProtocol
    {
        public const string LastLine = "请按系统提示只输出 JSON。";

        public sealed class Input
        {
            public string PlaceId = "";
            public string LandmarkName = "";
            public string NarrationHeard = "";
            public IList<DialogTurn> Turns = new List<DialogTurn>();
            public IList<string> Asked = new List<string>();
            public IList<string> SkippedQuestions = new List<string>();
            public IList<string> ShownNotAccepted = new List<string>();
            /// <summary>这一轮带完整回答，不截到已呈现部分（追问随回答出现时，回答才刚开始呈现）；空串 = 都按已呈现。</summary>
            public string FullAnswerTurnId = "";
        }

        public sealed class Result
        {
            public string Status = "";
            public string Question = "";
            public string Continues = "";
            public string Reason = "";
            public string[] NewPoints = new string[0];
            public int[] Sources = new int[0];
            /// <summary>kb / model / mixed。</summary>
            public string Basis = "";
            /// <summary>返回里没有 basis 或写错时为 true（按来源推断：有来源 kb，没来源 model）。</summary>
            public bool BasisInferred;
        }

        /// <summary>来源核对规则：Ragflow = 原规则（来源必填、按文档名前缀判断本站）；Deepseek = 来源可空、编号 1 起精确对应。</summary>
        public enum SourceRule { Ragflow, Deepseek }

        public sealed class Verdict
        {
            public bool Qualified;
            /// <summary>不合格时是 SupportRules 的细分原因；合格时为空串，或 "index_base_1"（来源编号按 1 起解释）。</summary>
            public string Reason = "";
            public string Question = "";
            public string[] SourceDocs = new string[0];
            public string[] SourceChunks = new string[0];
            /// <summary>被引用的片段（去重，按出现顺序）。</summary>
            public RagflowProtocol.Source[] Cited = new RagflowProtocol.Source[0];
            public string Basis = "";
            public bool BasisInferred;
        }

        // ---------------------------------------------------------------- 请求

        static string JoinOrNone(IList<string> items)
        {
            var list = new List<string>();
            if (items != null)
                foreach (string s in items)
                    if (!string.IsNullOrEmpty(s)) list.Add(s.Trim());
            return list.Count == 0 ? "（无）" : string.Join("；", list.ToArray());
        }

        /// <summary>对话最多带最近 maxTurns 轮；回答只带已呈现部分，每轮最多 maxAnswerChars 字。</summary>
        public static string BuildUserMessage(Input input, int maxTurns, int maxAnswerChars)
        {
            input = input ?? new Input();
            var sb = new StringBuilder();
            sb.Append("当前地标：").Append(input.LandmarkName).Append("（").Append(input.PlaceId).Append("）\n");
            sb.Append("固定讲解（已播放部分）：").Append(string.IsNullOrEmpty(input.NarrationHeard) ? "（没有播放）" : input.NarrationHeard).Append('\n');
            sb.Append("本站对话：\n");
            var turns = input.Turns ?? new List<DialogTurn>();
            int first = Math.Max(0, turns.Count - Math.Max(0, maxTurns));
            if (turns.Count == 0 || maxTurns <= 0) sb.Append("（还没有提问）\n");
            for (int i = first; i < turns.Count && maxTurns > 0; i++)
            {
                var t = turns[i];
                sb.Append('[').Append(t.TurnId).Append("] 游客问：").Append(t.Question);
                if (t.Outcome == "answered")
                {
                    string answer = !string.IsNullOrEmpty(input.FullAnswerTurnId) && t.TurnId == input.FullAnswerTurnId ? t.Answer ?? "" : t.PresentedText;
                    if (maxAnswerChars > 0 && answer.Length > maxAnswerChars) answer = answer.Substring(0, maxAnswerChars);
                    sb.Append("；已呈现的回答：").Append(answer.Length > 0 ? answer : "（游客还没看到）");
                    if (t.SourceDocs != null && t.SourceDocs.Length > 0) sb.Append("（来源：").Append(string.Join("、", t.SourceDocs)).Append('）');
                }
                else if (t.Outcome == "failed" || t.Outcome == "rejected") sb.Append("；回答失败");
                else if (t.Outcome == "cancelled" || t.Outcome == "dropped") sb.Append("；已取消");
                else sb.Append("；还在回答");
                sb.Append('\n');
            }
            sb.Append("已问问题（含失败、取消的）：").Append(JoinOrNone(input.Asked)).Append('\n');
            sb.Append("已跳过的推荐问题：").Append(JoinOrNone(input.SkippedQuestions)).Append('\n');
            sb.Append("显示过但游客没接受的推荐问题：").Append(JoinOrNone(input.ShownNotAccepted)).Append('\n');
            sb.Append(LastLine);
            return sb.ToString();
        }

        // ---------------------------------------------------------------- 返回

        [Serializable]
        sealed class Raw
        {
            public string status;
            public string question;
            public string continues;
            public string reason;
            public string[] newPoints;
            public string basis;
        }

        static readonly Regex Think = new Regex(@"<think>[\s\S]*?</think>", RegexOptions.IgnoreCase);
        static readonly Regex Fence = new Regex(@"```[a-zA-Z]*", RegexOptions.None);
        static readonly Regex Citation = new Regex(@"\s*\[ID:\s*\d+\]|##\d+\$\$", RegexOptions.IgnoreCase);
        static readonly Regex SourcesKey = new Regex(@"""sources""\s*:\s*\[");
        /// <summary>一项来源编号：1、"1"、"ID:3"、"[片段1]"、"片段 2"（只认半角数字，最多 6 位）。别的写法（全角、负数、文件名……）当作 -1，核对时拒收。</summary>
        static readonly Regex SourceItem = new Regex(@"^\[?(?:片段|ID\s*[:：]?)?\s*([0-9]{1,6})\s*\]?$", RegexOptions.IgnoreCase);

        /// <summary>"sources" 数组各项的原文（字符串去掉引号）。按括号和字符串配对，不会停在字符串里的「]」上。没有 sources 时返回空表。</summary>
        static List<string> SourceItems(string json)
        {
            var items = new List<string>();
            var m = SourcesKey.Match(json ?? "");
            if (!m.Success) return items;
            var sb = new StringBuilder();
            bool inString = false, escaped = false, quoted = false;
            int depth = 0;
            Action flush = () =>
            {
                string t = sb.ToString().Trim();
                if (t.Length > 0 || quoted) items.Add(t);
                sb.Length = 0;
                quoted = false;
            };
            for (int i = m.Index + m.Length; i < json.Length; i++)
            {
                char c = json[i];
                if (inString)
                {
                    if (escaped) { sb.Append(c); escaped = false; }
                    else if (c == '\\') escaped = true;
                    else if (c == '"') inString = false;
                    else sb.Append(c);
                    continue;
                }
                if (c == '"') { inString = true; quoted = true; }
                else if (c == '[') { depth++; sb.Append(c); }
                else if (c == ']') { if (depth == 0) { flush(); break; } depth--; sb.Append(c); }
                else if (c == ',' && depth == 0) flush();
                else sb.Append(c);
            }
            return items;
        }

        static int SourceNumber(string item)
        {
            var m = SourceItem.Match((item ?? "").Trim());
            int n;
            return m.Success && int.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out n) ? n : -1;
        }

        /// <summary>取第一个配平的 {…}（跳过字符串里的括号和转义）；没有时返回 null。</summary>
        static string FirstObject(string text)
        {
            int start = text.IndexOf('{');
            if (start < 0) return null;
            int depth = 0;
            bool inString = false, escaped = false;
            for (int i = start; i < text.Length; i++)
            {
                char c = text[i];
                if (inString)
                {
                    if (escaped) escaped = false;
                    else if (c == '\\') escaped = true;
                    else if (c == '"') inString = false;
                    continue;
                }
                if (c == '"') inString = true;
                else if (c == '{') depth++;
                else if (c == '}' && --depth == 0) return text.Substring(start, i - start + 1);
            }
            return null;
        }

        public static bool TryParse(string content, out Result result, out string error)
        {
            result = null;
            error = "";
            if (string.IsNullOrWhiteSpace(content)) { error = "空内容"; return false; }
            string text = Think.Replace(content, "");
            text = Fence.Replace(text, "");
            text = Citation.Replace(text, "");
            string json = FirstObject(text);
            if (json == null) { error = "找不到完整的 JSON 对象"; return false; }
            Raw raw;
            try { raw = JsonUtility.FromJson<Raw>(json); }
            catch (Exception e) { error = "JSON 读不了：" + e.Message; return false; }
            if (raw == null) { error = "JSON 读不了"; return false; }
            string status = (raw.status ?? "").Trim().ToLowerInvariant();
            if (status != "ok" && status != "none") { error = "status 不是 ok / none：" + raw.status; return false; }
            var sources = new List<int>(); // 终审 4：逐项严格解析，解析不了的记 -1（核对时 source_check_failed），不会抛异常
            foreach (string item in SourceItems(json)) sources.Add(SourceNumber(item));
            result = new Result
            {
                Status = status,
                Question = (raw.question ?? "").Trim(),
                Continues = (raw.continues ?? "").Trim(),
                Reason = (raw.reason ?? "").Trim(),
                NewPoints = raw.newPoints ?? new string[0],
                Sources = sources.ToArray(),
            };
            string basis = (raw.basis ?? "").Trim().ToLowerInvariant();
            if (basis == "kb" || basis == "model" || basis == "mixed") result.Basis = basis;
            else
            {
                result.Basis = sources.Count > 0 ? "kb" : "model";
                result.BasisInferred = true;
            }
            return true;
        }

        // ---------------------------------------------------------------- 核对

        public static Verdict Verify(Result r, RagflowProtocol.Source[] reference, ResearchConfig config, string placeId, IList<DialogTurn> turns, IEnumerable<string> duplicatesAgainst, ResearchParameters p)
        {
            return Verify(r, reference, config, placeId, turns, duplicatesAgainst, p, SourceRule.Ragflow);
        }

        public static Verdict Verify(Result r, RagflowProtocol.Source[] reference, ResearchConfig config, string placeId, IList<DialogTurn> turns, IEnumerable<string> duplicatesAgainst, ResearchParameters p, SourceRule rule)
        {
            p = p ?? new ResearchParameters();
            reference = reference ?? new RagflowProtocol.Source[0];
            var v = new Verdict();
            if (r == null) { v.Reason = SupportRules.ParseError; return v; }
            v.Basis = r.Basis ?? "";
            v.BasisInferred = r.BasisInferred;
            if (r.Status == "none")
            {
                v.Reason = (r.Reason ?? "").Contains("重复") ? SupportRules.DuplicateRisk : SupportRules.NoNewContent;
                return v;
            }

            // 来源。RAGFlow：编号要在 reference 里（0 起；全部越界时试一次 1 起），文档要属于本站。
            // DeepSeek：可以为空；非空时编号 1 起、在发出的片段数之内（本站归属由「只发本站片段」保证）。
            var sources = r.Sources ?? new int[0];
            int offset = 0;
            if (rule == SourceRule.Deepseek)
            {
                if (!Array.TrueForAll(sources, i => i >= 1 && i <= reference.Length)) { v.Reason = SupportRules.SourceCheckFailed; return v; }
                offset = 1;
            }
            else
            {
                if (sources.Length == 0) { v.Reason = SupportRules.SourceCheckFailed; return v; }
                bool allIn = Array.TrueForAll(sources, i => i >= 0 && i < reference.Length);
                if (!allIn)
                {
                    bool allOut = Array.TrueForAll(sources, i => i < 0 || i >= reference.Length);
                    bool oneBased = allOut && Array.TrueForAll(sources, i => i - 1 >= 0 && i - 1 < reference.Length);
                    if (!oneBased) { v.Reason = SupportRules.SourceCheckFailed; return v; }
                    offset = 1;
                }
            }
            var docs = new List<string>();
            var chunks = new List<string>();
            var cited = new List<RagflowProtocol.Source>();
            foreach (int index in sources)
            {
                var s = reference[index - offset];
                string doc = s != null ? s.document_name ?? "" : "";
                if (rule == SourceRule.Ragflow && (config == null || !config.DocBelongsTo(placeId, doc))) { v.Reason = SupportRules.SourceCheckFailed; return v; }
                if (!docs.Contains(doc)) docs.Add(doc);
                if (s != null && !string.IsNullOrEmpty(s.id) && !chunks.Contains(s.id)) chunks.Add(s.id);
                if (s != null && !cited.Contains(s)) cited.Add(s);
            }

            // 记录身份：接续的轮次要在本站对话里
            bool known = false;
            if (turns != null && !string.IsNullOrEmpty(r.Continues))
                foreach (var t in turns)
                    if (t != null && t.TurnId == r.Continues) { known = true; break; }
            if (!known) { v.Reason = SupportRules.IdentityCheckFailed; return v; }

            // 明显重复
            if (SupportRules.IsDuplicate(r.Question, duplicatesAgainst, p.duplicateThreshold)) { v.Reason = SupportRules.DuplicateRisk; return v; }

            // 格式：问句 4～40 字（不计问号）
            int length = SupportRules.QuestionLength(r.Question);
            if (length < p.minQuestionChars || length > p.maxQuestionChars) { v.Reason = SupportRules.ParseError; return v; }

            string q = r.Question.Trim().TrimEnd('?', '？').Trim();
            v.Qualified = true;
            v.Reason = offset == 1 && rule == SourceRule.Ragflow ? "index_base_1" : "";
            v.Question = q + "？";
            v.SourceDocs = docs.ToArray();
            v.SourceChunks = chunks.ToArray();
            v.Cited = cited.ToArray();
            return v;
        }
    }
}
