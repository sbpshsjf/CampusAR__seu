using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace SRTP.Tour.Research
{
    /// <summary>
    /// C 组提问支持的纯规则（A/B/C 2026-10-17，方案 §6、§9.2）：没有 Unity 依赖，静态检查直接调用。
    /// - 未显示的细分原因 → 研究稿 7.2 的主要原因（固定顺序：准备失败、无新内容、重复风险、正在输入或播放、暂停或安静、切站、显示故障）；
    /// - 明显重复：去掉标点、空白和「请问」后相同，或字二元组 Dice 系数 ≥ 阈值（只挡明显改写，同主题的不同问题交给模型和人工核查）；
    /// - 起始问题的同义匹配、筛选（去掉已问 / 已展开 / 已跳过），以及本站走起始问题还是追问。
    /// </summary>
    public static class SupportRules
    {
        public const string RequestFailed = "request_failed", ParseError = "parse_error", SourceCheckFailed = "source_check_failed", IdentityCheckFailed = "identity_check_failed",
            NoNewContent = "no_new_content", DuplicateRisk = "duplicate_risk",
            ChannelPanel = "channel_panel", ChannelNarration = "channel_narration", ChannelTts = "channel_tts", ChannelVoice = "channel_voice",
            ChannelSending = "channel_sending", ChannelTyping = "channel_typing", ChannelPrompt = "channel_prompt", ChannelCard = "channel_card",
            SitePaused = "site_paused", GlobalQuiet = "global_quiet",
            Stale = "stale", ContextInvalid = "context_invalid", Left = "left", Stopped = "stopped",
            CardNotVisible = "card_not_visible", NotInteractive = "not_interactive";

        public const string BranchStarter = "starter", BranchFollowup = "followup";

        /// <summary>主要原因的固定顺序（研究稿 7.2）。</summary>
        public static readonly string[] MainOrder = { "准备失败", "无新内容", "重复风险", "正在输入或播放", "暂停或安静", "切站", "显示故障" };

        /// <summary>细分原因属于哪个主要原因；不认识的算「显示故障」。</summary>
        public static string CategoryOf(string reason)
        {
            switch (reason ?? "")
            {
                case RequestFailed: case ParseError: case SourceCheckFailed: case IdentityCheckFailed: return MainOrder[0];
                case NoNewContent: return MainOrder[1];
                case DuplicateRisk: return MainOrder[2];
                case ChannelPanel: case ChannelNarration: case ChannelTts: case ChannelVoice: case ChannelSending: case ChannelTyping: case ChannelPrompt: case ChannelCard: return MainOrder[3];
                case SitePaused: case GlobalQuiet: return MainOrder[4];
                case Stale: case ContextInvalid: case Left: case Stopped: return MainOrder[5];
                default: return MainOrder[6];
            }
        }

        /// <summary>全部细分原因里，类别顺序最靠前的那一个（同类取列表里最先出现的）；没有原因时为空串。</summary>
        public static string MainReason(IList<string> reasons)
        {
            if (reasons == null || reasons.Count == 0) return "";
            string best = reasons[0];
            int bestRank = Array.IndexOf(MainOrder, CategoryOf(best));
            for (int i = 1; i < reasons.Count; i++)
            {
                int rank = Array.IndexOf(MainOrder, CategoryOf(reasons[i]));
                if (rank < bestRank) { best = reasons[i]; bestRank = rank; }
            }
            return best;
        }

        // ---------------------------------------------------------------- 明显重复

        /// <summary>去掉「请问」、全部空白和标点（Unicode 的标点、符号类），英文转小写。</summary>
        public static string Normalize(string question)
        {
            string q = (question ?? "").Replace("请问", "");
            var sb = new StringBuilder(q.Length);
            foreach (char c in q)
            {
                if (char.IsWhiteSpace(c) || char.IsPunctuation(c) || char.IsSymbol(c)) continue;
                sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        /// <summary>归一化后按字二元组算 Dice 系数（0～1）。两句相同为 1；有一方不到 2 个字时，相同才为 1、否则为 0。</summary>
        public static double Dice(string a, string b)
        {
            string x = Normalize(a), y = Normalize(b);
            if (x.Length == 0 && y.Length == 0) return 0.0;
            if (x == y) return 1.0;
            if (x.Length < 2 || y.Length < 2) return 0.0;
            var bigrams = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i + 1 < x.Length; i++)
            {
                string g = x.Substring(i, 2);
                int n;
                bigrams[g] = bigrams.TryGetValue(g, out n) ? n + 1 : 1;
            }
            int common = 0;
            for (int i = 0; i + 1 < y.Length; i++)
            {
                string g = y.Substring(i, 2);
                int n;
                if (bigrams.TryGetValue(g, out n) && n > 0) { common++; bigrams[g] = n - 1; }
            }
            return 2.0 * common / ((x.Length - 1) + (y.Length - 1));
        }

        /// <summary>与列表里任一句明显重复（Dice ≥ threshold）。空串不与任何句子重复。</summary>
        public static bool IsDuplicate(string question, IEnumerable<string> against, double threshold)
        {
            if (Normalize(question).Length == 0 || against == null) return false;
            foreach (string other in against)
                if (Normalize(other).Length > 0 && Dice(question, other) >= threshold) return true;
            return false;
        }

        // ---------------------------------------------------------------- 起始问题

        /// <summary>问句与某条起始问题（问句或任一同义问法）明显重复时返回它的 entryId，否则空串。</summary>
        public static string MatchStarter(string question, IEnumerable<StarterDef> starters, double threshold)
        {
            if (starters == null) return "";
            foreach (var s in starters)
            {
                if (s == null) continue;
                var forms = new List<string> { s.question };
                if (s.synonyms != null) forms.AddRange(s.synonyms);
                if (IsDuplicate(question, forms, threshold)) return s.entryId;
            }
            return "";
        }

        /// <summary>本站还能自动推的起始问题：去掉已问、已展开、已跳过的，保持配置顺序。</summary>
        public static List<StarterDef> EligibleStarters(ResearchConfig config, PlaceState state, string placeId)
        {
            var list = new List<StarterDef>();
            if (config == null) return list;
            foreach (var s in config.StartersOf(placeId))
            {
                if (s == null) continue;
                if (state != null && (state.StarterAsked.Contains(s.entryId) || state.StarterExpanded.Contains(s.entryId) || state.StarterSkipped.Contains(s.entryId))) continue;
                list.Add(s);
            }
            return list;
        }

        /// <summary>本站还没有已问（任何结果的提问都算）→ 起始问题；否则 → 追问。</summary>
        public static string Branch(PlaceState state)
        {
            return state == null || state.Turns.Count == 0 ? BranchStarter : BranchFollowup;
        }

        /// <summary>问句的字数（按 Unicode 文字元素算，不计末尾的问号）。</summary>
        public static int QuestionLength(string question)
        {
            string q = (question ?? "").Trim().TrimEnd('?', '？').Trim();
            return new StringInfo(q).LengthInTextElements;
        }
    }
}
