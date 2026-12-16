using System.Collections.Generic;

namespace SRTP.Tour.Research
{
    /// <summary>
    /// 带上下文提问（A/B/C 2026-10-17，方案 §4.3，B / C / 演示相同）：本站对话 → OpenAI 格式的历史 messages。
    /// 只取成功、而且实际呈现过的轮（最近 maxTurns 轮，按时间顺序）；每轮一对 user（「当前地标：X。用户问题：Q」）和 assistant（已呈现部分，最多 maxAnswerChars 字）。
    /// </summary>
    public static class DialogRules
    {
        public static List<KeyValuePair<string, string>> History(IList<DialogTurn> turns, string landmark, int maxTurns, int maxAnswerChars)
        {
            var picked = new List<DialogTurn>();
            if (turns != null && maxTurns > 0)
                for (int i = turns.Count - 1; i >= 0 && picked.Count < maxTurns; i--)
                {
                    var t = turns[i];
                    if (t != null && t.Outcome == "answered" && t.PresentedChars > 0) picked.Insert(0, t);
                }
            var messages = new List<KeyValuePair<string, string>>();
            foreach (var t in picked)
            {
                string answer = t.PresentedText;
                if (maxAnswerChars > 0 && answer.Length > maxAnswerChars) answer = answer.Substring(0, maxAnswerChars);
                messages.Add(new KeyValuePair<string, string>("user", RagflowProtocol.Question(landmark, t.Question)));
                messages.Add(new KeyValuePair<string, string>("assistant", answer));
            }
            return messages;
        }
    }
}
