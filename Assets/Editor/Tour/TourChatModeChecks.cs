#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SRTP.Tour.Research;
using UnityEditor;
using UnityEngine;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 叮东对话问答（2026-10-25）的检查：DeepSeek 问答协议（纯函数）、配置与后端、研究记录、菜单、叮东对话站位、对话模式界面、追问卡位置。
    /// 静态检查在第一个例程开头一起跑（照 TourLonglingChecks 的写法）。
    /// </summary>
    static partial class TourChatModeChecks
    {
        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("对话问答：协议", RunProtocol);
            TourEditorRegression.RegisterRoutine("对话问答：DeepSeek 后端", RunDeepseekQa);
            TourEditorRegression.RegisterRoutine("对话问答：研究记录", RunResearch);
            TourEditorRegression.RegisterRoutine("对话问答：叮东走动", RunWalk);
            TourEditorRegression.RegisterRoutine("对话问答：菜单", RunMenu);
            TourEditorRegression.RegisterRoutine("对话问答：对话模式", RunChat);
            TourEditorRegression.RegisterRoutine("对话问答：练习点对话", RunChatPractice);
            TourEditorRegression.RegisterRoutine("对话问答：追问卡位置", RunChatFollowup);
            TourEditorRegression.RegisterRoutine("对话问答：实拍截图", RunChatShots);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "对话问答 " + title, problems);
        }

        [MenuItem("SRTP/编辑器回归/对话问答检查（静态）")]
        static void StaticMenu()
        {
            var lines = StaticChecks();
            Debug.Log("[TourChatModeChecks] " + (lines.Any(l => l.StartsWith("FAIL ")) ? "FAIL" : "PASS") + "\n" + string.Join("\n", lines));
        }

        public static List<string> StaticChecks()
        {
            var lines = new List<string>();
            lines.Add(PromptBasics());
            lines.Add(BuildRequest());
            lines.Add(TrimRules());
            lines.Add(CleanRules());
            lines.Add(ParseRules());
            lines.Add(PromptContent());
            lines.Add(ConfigBackend());
            lines.Add(FailureKinds());
            lines.Add(StartGuardDeepseek());
            lines.Add(WalkMath());
            lines.Add(MenuRules());
            lines.Add(MenuScene());
            lines.Add(ChatScene());
            return lines;
        }

        static IEnumerator RunProtocol(List<string> report)
        {
            report.AddRange(StaticChecks());
            yield break;
        }

        // ---------------------------------------------------------------- 任务 2：协议

        static KbChunk Chunk(string id, string doc, string text) { return new KbChunk { id = id, doc = doc, text = text }; }

        static string PromptBasics()
        {
            var problems = new List<string>();
            string v = QaDeepseekProtocol.PromptVersion;
            if (!v.StartsWith("qa-") || v.Length != 11) problems.Add("PromptVersion：" + v);
            string p = QaDeepseekProtocol.SystemPrompt(new[] { Chunk("a#1", "a.md", "甲"), Chunk("b#1", "b.md", "乙") });
            string first = p.Split('\n')[0].Trim();
            if (first != QaDeepseekProtocol.PromptMarker) problems.Add("第一行不是标记：" + first);
            if (!p.Contains("[片段1]（a.md）甲") || !p.Contains("[片段2]（b.md）乙")) problems.Add("片段列表写法不对");
            if (p.Contains(QaDeepseekProtocol.ChunksPlaceholder)) problems.Add("占位符没替换");
            if (!QaDeepseekProtocol.SystemPrompt(new KbChunk[0]).Contains(DeepseekProtocol.NoChunksLine)) problems.Add("没有片段时应写「" + DeepseekProtocol.NoChunksLine + "」");
            return Line(problems.Count == 0, "协议：提示词版本 qa-xxxxxxxx、第一行是【叮东问答】、片段编号写法", problems);
        }

        [Serializable] sealed class RqMessage { public string role, content; }
        [Serializable] sealed class RqType { public string type; }
        [Serializable] sealed class Rq { public string model; public RqMessage[] messages; public bool stream = true; public int max_tokens; public float temperature; public RqType thinking; public RqType response_format; }

        static string BuildRequest()
        {
            var problems = new List<string>();
            var history = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("user", "当前地标：大礼堂。用户问题：第一问"),
                new KeyValuePair<string, string>("assistant", "第一答"),
                new KeyValuePair<string, string>("user", "当前地标：大礼堂。用户问题：第二问"),
                new KeyValuePair<string, string>("assistant", "第二答"),
            };
            var req = QaDeepseekProtocol.Build("deepseek-flash", "seu_dlt_01", "大礼堂", "谁设计的", history);
            Rq r = null;
            try { r = JsonUtility.FromJson<Rq>(req.json); } catch (Exception e) { problems.Add("JSON 读不回：" + e.Message); }
            if (r != null)
            {
                if (r.model != "deepseek-flash") problems.Add("model " + r.model);
                if (r.thinking == null || r.thinking.type != "disabled") problems.Add("thinking 没关");
                if (r.response_format == null || r.response_format.type != "json_object") problems.Add("response_format 不是 json_object");
                if (r.stream) problems.Add("stream 应为 false");
                if (r.max_tokens != 300) problems.Add("max_tokens " + r.max_tokens);
                if (Mathf.Abs(r.temperature - 0.7f) > 1e-4f) problems.Add("temperature " + r.temperature);
                string roles = r.messages == null ? "" : string.Join(",", r.messages.Select(m => m.role).ToArray());
                if (roles != "system,user,assistant,user,assistant,user") problems.Add("角色顺序 " + roles);
                else
                {
                    if (r.messages[5].content != RagflowProtocol.Question("大礼堂", "谁设计的")) problems.Add("最后一条：" + r.messages[5].content);
                    if (r.messages[2].content != "{\"answer\": \"第一答\"}") problems.Add("历史里的回答应写成 JSON（否则模型会跟着用纯文字回答）：" + r.messages[2].content);
                    if (r.messages[1].content != "当前地标：大礼堂。用户问题：第一问") problems.Add("历史里的问题应原样带上");
                    if (!r.messages[0].content.StartsWith(QaDeepseekProtocol.PromptMarker)) problems.Add("system 不是问答提示词");
                }
            }
            var expected = FollowupKnowledge.Load().ChunksOf("seu_dlt_01");
            if (req.chunks == null || req.chunks.Length != expected.Count || expected.Count == 0) problems.Add("片段数 " + (req.chunks == null ? -1 : req.chunks.Length) + " / " + expected.Count);
            else if (req.chunks[0].id != expected[0].id) problems.Add("片段顺序不对");
            var none = QaDeepseekProtocol.Build("deepseek-flash", "", "", "随便问", null);
            if (none.chunks == null || none.chunks.Length != 0) problems.Add("没有地点时应没有片段");
            var noneRq = JsonUtility.FromJson<Rq>(none.json);
            if (noneRq.messages == null || noneRq.messages.Length != 2 || noneRq.messages[1].content != "随便问") problems.Add("没有地点时问题里不该带地标");
            return Line(problems.Count == 0, "协议：请求体（关思考、JSON 输出、不流式、max_tokens 300、历史在中间且回答写成 JSON、最后一条带地标）、本站片段", problems);
        }

        static string Repeat(string unit, int count) { var sb = new System.Text.StringBuilder(); for (int i = 0; i < count; i++) sb.Append(unit); return sb.ToString(); }

        static string TrimRules()
        {
            var problems = new List<string>();
            bool trimmed;
            string s80 = Repeat("字", 80);
            if (QaDeepseekProtocol.Trim(s80, 100, out trimmed) != s80 || trimmed) problems.Add("80 字应原样");
            string s100 = Repeat("字", 100);
            if (QaDeepseekProtocol.Trim(s100, 100, out trimmed) != s100 || trimmed) problems.Add("恰好 100 字应原样");
            // 第 60、95 个字是「。」（下标 59、94）
            var chars = Repeat("字", 120).ToCharArray();
            chars[59] = '。'; chars[94] = '。';
            string s120 = new string(chars);
            string cut = QaDeepseekProtocol.Trim(s120, 100, out trimmed);
            if (cut != s120.Substring(0, 95) || !trimmed) problems.Add("应截到第 95 个字：" + cut.Length);
            string noPunct = QaDeepseekProtocol.Trim(Repeat("字", 120), 100, out trimmed);
            if (noPunct != Repeat("字", 99) + "。" || !trimmed) problems.Add("没有句末标点应为 99 字 +「。」：" + noPunct.Length);
            var bang = Repeat("字", 120).ToCharArray(); bang[70] = '！';
            if (QaDeepseekProtocol.Trim(new string(bang), 100, out trimmed).Length != 71) problems.Add("「！」也算句末");
            return Line(problems.Count == 0, "协议：回答超过 100 字时截到最后一个句末标点，没有就 99 字加「。」", problems);
        }

        static string CleanRules()
        {
            var problems = new List<string>();
            string a = QaDeepseekProtocol.Clean("**大礼堂**\n1. 建于1931年\n- 很美");
            if (a != "大礼堂，建于1931年，很美") problems.Add("Markdown：" + a);
            string b = QaDeepseekProtocol.Clean("  第一句。\n第二句  ");
            if (b != "第一句。第二句") problems.Add("换行：" + b);
            string c = QaDeepseekProtocol.Clean("# 标题\n> 引用`代码`");
            if (c.Contains("#") || c.Contains(">") || c.Contains("`")) problems.Add("符号没去掉：" + c);
            return Line(problems.Count == 0, "协议：去掉 Markdown 符号和列表编号，换行接成一段", problems);
        }

        static string Envelope(string inner, string finish = "stop")
        {
            string content = inner == null ? "null" : "\"" + inner.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n") + "\"";
            return "{\"choices\":[{\"index\":0,\"message\":{\"role\":\"assistant\",\"content\":" + content + "},\"finish_reason\":\"" + finish + "\"}],"
                + "\"usage\":{\"prompt_tokens\":120,\"completion_tokens\":30,\"prompt_cache_hit_tokens\":64}}";
        }

        static string ParseRules()
        {
            var problems = new List<string>();
            var ok = QaDeepseekProtocol.Parse(Envelope("{\"answer\":\"测试回答。\",\"basis\":\"kb\",\"sources\":[1,2]}"), 16);
            if (ok.outcome != QaDeepseekProtocol.Outcome.Answer || ok.answer != "测试回答。" || ok.basis != "kb" || string.Join(",", ok.sources.Select(i => i.ToString()).ToArray()) != "1,2")
                problems.Add("正常：" + ok.outcome + " " + ok.answer + " " + ok.basis);
            if (ok.promptTokens != 120 || ok.completionTokens != 30 || ok.cacheHitTokens != 64 || ok.finishReason != "stop") problems.Add("用量没带回");
            var bad = QaDeepseekProtocol.Parse(Envelope("{\"answer\":\"甲\",\"basis\":\"xx\",\"sources\":[0,2,2,99]}"), 16);
            if (string.Join(",", bad.sources.Select(i => i.ToString()).ToArray()) != "2") problems.Add("来源过滤：" + string.Join(",", bad.sources.Select(i => i.ToString()).ToArray()));
            if (bad.basis != "unknown") problems.Add("basis 应为 unknown：" + bad.basis);
            foreach (var inner in new[] { "{\"basis\":\"kb\",\"sources\":[]}", "{\"answer\":\"  \",\"basis\":\"kb\"}", "{不完整的 JSON", "   ", null })
                if (QaDeepseekProtocol.Parse(Envelope(inner), 16).outcome != QaDeepseekProtocol.Outcome.Empty) problems.Add("应为 Empty：" + (inner ?? "null"));
            var plain = QaDeepseekProtocol.Parse(Envelope("**大礼堂**是1931年建成的。\n很壮观！"), 16);
            if (plain.outcome != QaDeepseekProtocol.Outcome.Answer || plain.answer != "大礼堂是1931年建成的。很壮观！" || plain.basis != "unknown" || plain.sources.Length != 0)
                problems.Add("不是 JSON 的纯文字应直接当回答（清理后、basis unknown）：" + plain.outcome + " " + plain.answer + " " + plain.basis);
            if (QaDeepseekProtocol.Parse("不是 JSON", 16).outcome != QaDeepseekProtocol.Outcome.BadResponse) problems.Add("外层坏应为 BadResponse");
            var longOne = QaDeepseekProtocol.Parse(Envelope("{\"answer\":\"" + Repeat("字", 150) + "\",\"basis\":\"model\",\"sources\":[]}"), 16);
            if (longOne.answer.Length != 100 || !longOne.trimmed) problems.Add("超长应截断并记 trimmed：" + longOne.answer.Length);
            var md = QaDeepseekProtocol.Parse(Envelope("{\"answer\":\"**甲**\\n- 乙\",\"basis\":\"kb\",\"sources\":[1]}"), 16);
            if (md.answer.Contains("*") || md.answer.Contains("\n")) problems.Add("回答没清理：" + md.answer);
            var src = QaDeepseekProtocol.SourcesFor(new[] { 2 }, new[] { Chunk("a#1", "a.md", "甲"), Chunk("b#1", "b.md", "乙") });
            if (src.Length != 1 || src[0].id != "b#1" || src[0].document_name != "b.md") problems.Add("SourcesFor 不对");
            return Line(problems.Count == 0, "协议：解析回答（answer / basis / sources 过滤 / 用量）、纯文字回答直接用、空和坏的返回、超长截断、Markdown 清理", problems);
        }

        static string PromptContent()
        {
            var problems = new List<string>();
            string t = QaDeepseekProtocol.PromptTemplate ?? "";
            if (t.Contains("RAGFlow") || t.Contains("知识库中未找到")) problems.Add("提示词里不该提 RAGFlow");
            if (!t.Contains("100")) problems.Add("没写 100 字上限");
            if (!t.Contains("这个我还不太清楚呢")) problems.Add("没写不确定时的说法");
            if (!t.Contains(QaDeepseekProtocol.ChunksPlaceholder)) problems.Add("没有片段占位符");
            return Line(problems.Count == 0, "协议：提示词内容（100 字上限、不确定就说不清楚、不提 RAGFlow）", problems);
        }
    }
}
#endif
