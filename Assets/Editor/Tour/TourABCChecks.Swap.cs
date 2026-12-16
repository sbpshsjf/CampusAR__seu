#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SRTP.Tour.Research;
using SRTP.Tour.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 追问卡换一个（2026-10-28，设计 docs/superpowers/specs/2026-10-28-追问卡换一个-design.md，草稿 2）：
    /// 卡片三种排版只有「问这个 / 换一个 / 不用了」，对话时是叮东右侧的竖长卡；思考中、换题结果；「换一个」流程。
    /// 与 TourABCChecks 同一个类（分部）；例程在 Register() 末尾注册。
    /// </summary>
    static partial class TourABCChecks
    {
        const string SwapQuestion = "大礼堂的穹顶为什么用铜来做？";

        /// <summary>卡片上正在显示的按钮（不含类别按钮）。</summary>
        static List<Button> VisibleCardButtons(InvitationCard card)
        {
            return new[] { card.acceptButton, card.backButton, card.skipButton, card.closeButton, card.pauseSiteButton, card.quietButton, card.swapButton }
                .Where(b => b != null && b.gameObject.activeSelf).ToList();
        }

        static string Names(IEnumerable<Button> buttons)
        {
            return string.Join("、", buttons.Select(b => b.name).ToArray());
        }

        /// <summary>按钮在卡片底板里的矩形（底板中心为原点）。</summary>
        static Rect InFrame(Component c)
        {
            var r = (RectTransform)c.transform;
            return new Rect(r.anchoredPosition - r.rect.size / 2f, r.rect.size);
        }

        /// <summary>某个 RectTransform 在 Question 本地坐标里的矩形（用四个角）。</summary>
        static Rect InQuestion(RectTransform rect, Transform question)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            foreach (var c in corners)
            {
                var p = question.InverseTransformPoint(c);
                xMin = Mathf.Min(xMin, p.x); xMax = Mathf.Max(xMax, p.x);
                yMin = Mathf.Min(yMin, p.y); yMax = Mathf.Max(yMax, p.y);
            }
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        static List<string> ThreeButtons(InvitationCard card, string where)
        {
            var problems = new List<string>();
            var shown = VisibleCardButtons(card);
            var want = new[] { card.acceptButton, card.swapButton, card.closeButton };
            if (shown.Count != 3 || want.Any(b => !shown.Contains(b))) problems.Add(where + " 显示的按钮：" + Names(shown) + "（应只有问这个 / 换一个 / 不用了）");
            if (LabelOf(card.acceptButton) != InvitationCard.AcceptLabel || LabelOf(card.swapButton) != InvitationCard.SwapLabel || LabelOf(card.closeButton) != InvitationCard.DeclineLabel)
                problems.Add(where + " 按钮文字：「" + LabelOf(card.acceptButton) + "」「" + LabelOf(card.swapButton) + "」「" + LabelOf(card.closeButton) + "」");
            var frame = new Rect(-card.frame.rect.size / 2f, card.frame.rect.size);
            foreach (var b in want)
                if (b != null && !frame.Contains(InFrame(b).min) || b != null && !frame.Contains(InFrame(b).max)) problems.Add(where + " " + b.name + " 超出卡片 " + InFrame(b));
            if (card.noteText != null && card.noteText.gameObject.activeSelf && !card.Restored) problems.Add(where + " 没恢复时不该有说明行");
            return problems;
        }

        static IEnumerator RunSwapCardUI(List<string> report)
        {
            FakeRagflowServer server;
            var fake = StartC("P003", out server);
            yield return TourEditorRegression.Frames(3);
            var support = SupportController.Instance;
            var card = support != null ? support.card : null;
            var config = ResearchConfig.Load();
            var chat = ChatModeView.Instance != null ? ChatModeView.Instance : UnityEngine.Object.FindObjectOfType<ChatModeView>(true);
            if (card == null || config == null || card.frame == null || card.swapButton == null || card.swapCountText == null || card.thinkingDots == null || chat == null)
            {
                report.Add(Line(false, "追问卡排版", new[] { "缺少 SupportController / 卡片 / 配置 / 换一个按钮 / 计数 / 思考圆点 / ChatModeView" }));
                EndC(server);
                yield break;
            }
            support.enabled = false; // 直接调卡片
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Seconds(0.5);
            NarrationTracker.Instance.Stop("test");
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);
            int closed = 0, swaps = 0;
            Action<string, string, string> onClosed = (id, outcome, reason) => closed++;
            Action<string> onSwap = id => swaps++;
            card.Closed += onClosed;
            card.SwapRequested += onSwap;
            var glyphs = new List<string> { InvitationCard.AcceptLabel, InvitationCard.SwapLabel, InvitationCard.DeclineLabel, InvitationCard.ThinkingText, InvitationCard.RestoredNote, string.Format(InvitationCard.SwapsLeftFormat, 2) };
            var question = chat.transform;

            // 1. 对话时（Chat）：竖长卡、不缩放、三个按钮竖排
            var problems = new List<string>();
            PanelManager.Instance.Open(PanelManager.QaId);
            for (int i = 0; i < 600 && !chat.Ready; i++) yield return TourEditorRegression.Frames(1);
            bool shown = card.ShowFollowup(SwapQuestion, "sw_a", double.PositiveInfinity, InvitationCard.Placement.Chat, 2);
            yield return TourEditorRegression.Seconds(0.4);
            if (!shown || !card.Showing) problems.Add("没出追问卡");
            if (Vector2.Distance(card.frame.anchoredPosition, InvitationCard.ChatPosition) > 0.5f || Vector2.Distance(card.frame.sizeDelta, InvitationCard.ChatSize) > 0.5f || Mathf.Abs(card.frame.localScale.x - 1f) > 0.001f)
                problems.Add("底板 " + card.frame.anchoredPosition + " " + card.frame.sizeDelta + " 缩放 " + card.frame.localScale.x + "（应为 " + InvitationCard.ChatPosition + " " + InvitationCard.ChatSize + " 缩放 1）");
            problems.AddRange(ThreeButtons(card, "Chat"));
            var a = InFrame(card.acceptButton); var s = InFrame(card.swapButton); var c = InFrame(card.closeButton);
            if (Mathf.Abs(a.center.x - s.center.x) > 0.5f || Mathf.Abs(a.center.x - c.center.x) > 0.5f || !(a.center.y > s.center.y && s.center.y > c.center.y)) problems.Add("三个按钮应竖排（问这个在上）：" + a.center + " " + s.center + " " + c.center);
            foreach (var r in new[] { a, s, c }) if (Mathf.Abs(r.width - 424f) > 0.5f || Mathf.Abs(r.height - 72f) > 0.5f) problems.Add("按钮尺寸 " + r.size + "（应为 424×72）");
            if (Mathf.Abs((a.yMin - s.yMax) - 16f) > 0.5f || Mathf.Abs((s.yMin - c.yMax) - 16f) > 0.5f) problems.Add("按钮间距 " + (a.yMin - s.yMax) + " / " + (s.yMin - c.yMax) + "（应为 16）");
            if (!card.swapCountText.gameObject.activeInHierarchy || card.swapCountText.text != string.Format(InvitationCard.SwapsLeftFormat, 2)) problems.Add("计数「" + card.swapCountText.text + "」显示=" + card.swapCountText.gameObject.activeInHierarchy);
            report.Add(Line(problems.Count == 0, "追问卡排版：对话时叮东右侧竖长卡 " + InvitationCard.ChatSize + "、不缩放，只有「问这个 / 换一个 / 不用了」竖排（424×72、间距 16），「还能换 2 次」", problems));

            // 2. 对话时不压叮东、回答气泡、底部按钮，在画面上下 ±21° 内
            problems = new List<string>();
            var frameQ = InQuestion(card.frame, question);
            var others = new List<RectTransform> { chat.stand, question.Find("TextCard") as RectTransform, chat.view != null ? (RectTransform)chat.view.voiceButton.transform : null, question.Find("QACloseButton") as RectTransform };
            foreach (var o in others)
                if (o != null && frameQ.Overlaps(InQuestion(o, question))) problems.Add("压到 " + o.name + "：卡 " + frameQ + "，" + o.name + " " + InQuestion(o, question));
            if (others.Any(o => o == null)) problems.Add("缺少比较对象（stand / TextCard / 语音按钮 / 结束对话）");
            if (frameQ.yMin < -771f || frameQ.yMax > 771f) problems.Add("超出画面上下：" + frameQ);
            report.Add(Line(problems.Count == 0, "追问卡排版：对话时卡片不压叮东、回答气泡、「点我说话」「结束对话」，在画面上下 ±21° 内", problems));
            TourEditorRegression.PanelShot("320_ABC_追问卡_对话竖排");

            // 5. 思考中：按钮都不可点、点了也没反应
            problems = new List<string>();
            int closed0 = closed;
            card.OnSwapClicked();
            yield return TourEditorRegression.Frames(2);
            if (!card.Thinking || !card.Showing) problems.Add("点「换一个」后应在思考中：Thinking=" + card.Thinking + " Showing=" + card.Showing);
            if (closed != closed0 + 1 || card.LastOutcome != InvitationCard.OutcomeSwap || swaps != 1) problems.Add("应先以 swap 结束旧卡、再请求换题：closed+" + (closed - closed0) + " outcome=" + card.LastOutcome + " swaps=" + swaps);
            if (card.headText.text != InvitationCard.ThinkingText || !card.thinkingDots.activeInHierarchy) problems.Add("思考中文字「" + card.headText.text + "」圆点=" + card.thinkingDots.activeInHierarchy);
            foreach (var b in new[] { card.acceptButton, card.swapButton, card.closeButton }) if (b.interactable) problems.Add(b.name + " 思考中应不可点");
            int closed1 = closed;
            card.OnAcceptClicked(); card.OnCloseClicked(); card.OnSwapClicked();
            yield return TourEditorRegression.Frames(1);
            if (closed != closed1 || swaps != 1 || !card.Thinking) problems.Add("思考中点按钮不该有反应：closed+" + (closed - closed1) + " swaps=" + swaps + " Thinking=" + card.Thinking);
            TourEditorRegression.PanelShot("321_ABC_追问卡_思考中");
            report.Add(Line(problems.Count == 0, "追问卡排版：点「换一个」先以 swap 结束旧卡再进入思考中（「叮东在想下一个问题...」+ 圆点），三个按钮不可点、点了没反应", problems));

            // 6. 换题结果：计数减少、换满变灰、恢复上一题
            problems = new List<string>();
            if (!card.ShowSwapResult("大礼堂测试追问：两翼是哪一年加建的？", "sw_b", 1, false)) problems.Add("ShowSwapResult 返回 false");
            yield return TourEditorRegression.Frames(2);
            if (card.Thinking || card.InvitationId != "sw_b" || card.FollowupQuestion != "大礼堂测试追问：两翼是哪一年加建的？" || card.SwapsLeft != 1) problems.Add("换题结果：Thinking=" + card.Thinking + " id=" + card.InvitationId + " left=" + card.SwapsLeft);
            if (card.swapCountText.text != string.Format(InvitationCard.SwapsLeftFormat, 1) || !card.swapButton.interactable || !card.acceptButton.interactable) problems.Add("还能换 1 次时：「" + card.swapCountText.text + "」swap 可点=" + card.swapButton.interactable);
            card.OnSwapClicked();
            yield return TourEditorRegression.Frames(1);
            card.ShowSwapResult("大礼堂测试追问：营造厂在哪里？", "sw_c", 0, false);
            yield return TourEditorRegression.Frames(2);
            if (card.SwapsLeft != 0 || card.swapButton.interactable || card.swapCountText.gameObject.activeInHierarchy) problems.Add("换满：left=" + card.SwapsLeft + " swap 可点=" + card.swapButton.interactable + " 计数显示=" + card.swapCountText.gameObject.activeInHierarchy);
            TourEditorRegression.PanelShot("322_ABC_追问卡_换满");
            card.Cancel("test");
            yield return TourEditorRegression.Frames(1);
            card.ShowFollowup(SwapQuestion, "sw_d", double.PositiveInfinity, InvitationCard.Placement.Chat, 2);
            yield return TourEditorRegression.Frames(2);
            card.OnSwapClicked();
            yield return TourEditorRegression.Frames(1);
            card.ShowSwapResult(SwapQuestion, "sw_e", 2, true);
            yield return TourEditorRegression.Frames(2);
            if (!card.Restored || card.SwapsLeft != 0 || card.swapButton.interactable || card.noteText == null || !card.noteText.gameObject.activeInHierarchy || card.noteText.text != InvitationCard.RestoredNote)
                problems.Add("恢复上一题：Restored=" + card.Restored + " left=" + card.SwapsLeft + " 说明「" + (card.noteText != null ? card.noteText.text : "null") + "」");
            TourEditorRegression.PanelShot("323_ABC_追问卡_恢复上一题");
            card.Cancel("test");
            yield return TourEditorRegression.Frames(1);
            report.Add(Line(problems.Count == 0, "追问卡排版：换题后计数减少，换满后「换一个」变灰、不显示次数；失败恢复上一题时显示「没想到别的，先看看这个吧」、不能再换", problems));
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            if (AvatarPresenter.Instance != null) AvatarPresenter.Instance.FinishChatNow();

            // 3. 主界面（Main）和面板下方（Panel）：三个按钮横排
            problems = new List<string>();
            foreach (var placement in new[] { InvitationCard.Placement.Main, InvitationCard.Placement.Panel })
            {
                if (placement == InvitationCard.Placement.Panel) { PanelManager.Instance.Open(PanelManager.DetailId); yield return TourEditorRegression.Seconds(0.4); }
                card.ShowFollowup(SwapQuestion, "sw_" + placement, double.PositiveInfinity, placement, 2);
                yield return TourEditorRegression.Seconds(0.4);
                problems.AddRange(ThreeButtons(card, placement.ToString()));
                var ra = InFrame(card.acceptButton); var rs = InFrame(card.swapButton); var rc = InFrame(card.closeButton);
                if (Mathf.Abs(ra.center.y - rs.center.y) > 0.5f || Mathf.Abs(ra.center.y - rc.center.y) > 0.5f || !(ra.center.x < rs.center.x && rs.center.x < rc.center.x)) problems.Add(placement + " 三个按钮应横排：" + ra.center + " " + rs.center + " " + rc.center);
                if (rs.xMin - ra.xMax < 16f || rc.xMin - rs.xMax < 16f) problems.Add(placement + " 按钮间距 " + (rs.xMin - ra.xMax) + " / " + (rc.xMin - rs.xMax));
                if (card.swapCountText.gameObject.activeInHierarchy) problems.Add(placement + " 不该显示次数");
                glyphs.AddRange(CardTexts(card));
                report.AddRange(TourEditorRegression.CheckButtons("ABC 追问卡（" + placement + "）"));
                TourEditorRegression.PanelShot(placement == InvitationCard.Placement.Main ? "324_ABC_追问卡_主界面" : "325_ABC_追问卡_面板下方");
                card.Cancel("test");
                yield return TourEditorRegression.Frames(1);
                if (placement == InvitationCard.Placement.Panel) { PanelManager.Instance.CloseCurrent(); yield return TourEditorRegression.Seconds(0.4); }
            }
            report.Add(Line(problems.Count == 0, "追问卡排版：主界面和面板下方只有「问这个 / 换一个 / 不用了」横排、间距 ≥ 16，没有暂停本站邀请 / 全程安静 / 次数", problems));

            // 4. 起始问题卡：没有暂停 / 安静，「跳过」叫「不用了」
            problems = new List<string>();
            var starters = config.StartersOf("seu_dlt_01");
            card.ShowStarter(starters, config.PlaceName("seu_dlt_01"), "sw_s", fake.Now + 30.0);
            yield return TourEditorRegression.Seconds(0.4);
            var step1 = VisibleCardButtons(card);
            if (step1.Contains(card.pauseSiteButton) || step1.Contains(card.quietButton) || step1.Contains(card.swapButton) || step1.Contains(card.closeButton)) problems.Add("第 1 步按钮：" + Names(step1));
            if (!step1.Contains(card.skipButton) || LabelOf(card.skipButton) != InvitationCard.DeclineLabel) problems.Add("第 1 步应有「不用了」：「" + LabelOf(card.skipButton) + "」");
            card.OnCategoryClicked("0");
            yield return TourEditorRegression.Frames(2);
            var step2 = VisibleCardButtons(card);
            if (!step2.Contains(card.acceptButton) || !step2.Contains(card.backButton) || !step2.Contains(card.skipButton) || step2.Contains(card.pauseSiteButton) || step2.Contains(card.quietButton) || step2.Contains(card.swapButton)) problems.Add("第 2 步按钮：" + Names(step2));
            glyphs.AddRange(CardTexts(card));
            card.Cancel("test");
            yield return TourEditorRegression.Frames(1);
            report.Add(Line(problems.Count == 0, "追问卡排版：起始问题卡没有「暂停本站邀请」「全程安静」，「跳过」改叫「不用了」，第 2 步保留「换一类」", problems));

            // 7. 新文字在 Full 字体里
            var missing = MissingGlyphs(glyphs);
            report.Add(Line(missing.Count == 0, "追问卡排版：新文字都在 Full 字体里", missing));

            card.Closed -= onClosed;
            card.SwapRequested -= onSwap;
            support.enabled = true;
            EndC(server);
            yield return TourEditorRegression.Frames(2);
        }

        /// <summary>出一张追问卡：给一次机会（本站之前已经问过）。</summary>
        static IEnumerable<object> SwapFirstCard(SupportController support, FakeClock fake, FakeRagflowServer server, string question)
        {
            server.DeepseekMode = "ok_kb";
            server.FixedQuestion = question;
            foreach (var w in FollowupOpportunity(support, fake)) yield return w;
        }

        /// <summary>点「换一个」，等换题结束（新题、恢复或超时）。</summary>
        static IEnumerable<object> SwapAndWait(InvitationCard card, SupportController support, double seconds = 8)
        {
            card.OnSwapClicked();
            yield return TourEditorRegression.Frames(2);
            double until = UnityEditor.EditorApplication.timeSinceStartup + seconds;
            while ((support.Swapping || card.Thinking) && UnityEditor.EditorApplication.timeSinceStartup < until) yield return TourEditorRegression.Frames(1);
            yield return TourEditorRegression.Frames(2);
        }

        static string ShownPrep(int mark)
        {
            return FieldValue(LastOf(mark, "invitation_shown"), "prepId");
        }

        static IEnumerator RunSwapFlow(List<string> report)
        {
            FakeRagflowServer server;
            var fake = StartCDeepseek("P003", out server);
            yield return TourEditorRegression.Frames(3);
            var support = SupportController.Instance;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var card = support != null ? support.card : null;
            var config = ResearchConfig.Load();
            if (support == null || card == null || qa == null || config == null || card.swapButton == null)
            {
                report.Add(Line(false, "换一个", new[] { "缺少 SupportController / 卡片 / 问答 / 配置 / 换一个按钮" }));
                EndC(server);
                yield break;
            }
            int max = config.Data.parameters.followupMaxSwaps;
            float savedTimeout = config.Data.parameters.followupTimeoutSeconds;
            foreach (var w in GoTo("seu_dlt_01")) yield return w;
            var dlt = ResearchSession.Current.Places.Get("seu_dlt_01");
            foreach (var w in AskOnce(qa, support, fake, "测试问题 1")) yield return w;

            // 1. 成功
            var problems = new List<string>();
            int m0 = ResearchLog.Mark;
            foreach (var w in SwapFirstCard(support, fake, server, "大礼堂换题测试：穹顶用了多少铜")) yield return w;
            string qA = card.FollowupQuestion, idA = card.InvitationId;
            string shownA = LastOf(m0, "invitation_shown"); // 换之前取：换之后 m0 以来最后一条是新卡 B
            if (!card.Showing || card.SwapsLeft != max) problems.Add("第一张卡：Showing=" + card.Showing + " left=" + card.SwapsLeft + "（应为 " + max + "）");
            int m1 = ResearchLog.Mark;
            int ds0 = server.DeepseekBodies().Count;
            server.FixedQuestion = "大礼堂换题测试：两翼是哪一年加建的";
            foreach (var w in SwapAndWait(card, support)) yield return w;
            string qB = card.FollowupQuestion, idB = card.InvitationId;
            if (server.DeepseekBodies().Count != ds0 + 1) problems.Add("假 DeepSeek 应再收到 1 个请求，实际 " + (server.DeepseekBodies().Count - ds0));
            string body = LastUserContent(server);
            if (!body.Contains("已跳过的推荐问题：") || !body.Contains(qA.TrimEnd('？'))) problems.Add("换题请求里「已跳过」没有问题A");
            if (!qB.StartsWith("大礼堂换题测试：两翼") || card.SwapsLeft != max - 1 || card.Thinking) problems.Add("新题：「" + qB + "」left=" + card.SwapsLeft + " Thinking=" + card.Thinking);
            string closedA = ResearchLog.Since(m1).FirstOrDefault(l => l.Contains("\"type\":\"invitation_closed\"") && FieldValue(l, "invitationId") == idA) ?? "";
            string prep = LastOf(m1, "support_prepare_result");
            // 终审 Important 1：换题那次准备的事件带 swap=true（统计不把它算进主漏斗的按机会计数）
            if (FieldValue(prep, "swap") != "true" || FieldValue(LastOf(m1, "support_prepare_start"), "swap") != "true") problems.Add("换题的准备事件应带 swap=true：" + prep);
            string shownB = LastOf(m1, "invitation_shown");
            if (FieldValue(closedA, "outcome") != InvitationCard.OutcomeSwap) problems.Add("旧卡应以 swap 结束：" + closedA);
            if (FieldValue(prep, "result") != "qualified") problems.Add("换题准备：" + prep);
            if (FieldValue(shownB, "invitationId") != idB || FieldValue(shownB, "swapOf") != idA || FieldValue(shownB, "swapIndex") != "1" || FieldValue(shownB, "swapRestored").Length != 0
                || FieldValue(shownB, "prepId") != FieldValue(prep, "prepId") || FieldValue(shownB, "prepId") == FieldValue(shownA, "prepId") || FieldValue(shownB, "oppId") != FieldValue(shownA, "oppId"))
                problems.Add("新卡日志：" + shownB);
            if (!dlt.SkippedQuestions.Contains(qA)) problems.Add("问题A应记进已跳过");
            report.Add(Line(problems.Count == 0, "换一个：旧卡以 swap 结束、问句记已跳过，再请求一次（「已跳过」里有它），同一张卡显示新题，次数减 1；新卡日志同一机会、新 prepId、swapOf / swapIndex", problems));

            // 2. 换满；下一轮重置
            problems = new List<string>();
            for (int k = card.SwapsLeft; k > 0; k--)
            {
                server.FixedQuestion = "大礼堂换题测试：倒数第 " + k + " 次换来的题";
                foreach (var w in SwapAndWait(card, support)) yield return w;
            }
            if (card.SwapsLeft != 0 || card.swapButton.interactable || !card.Showing) problems.Add("换满：left=" + card.SwapsLeft + " 可点=" + card.swapButton.interactable);
            if (FieldValue(LastOf(m1, "invitation_shown"), "swapIndex") != max.ToString()) problems.Add("最后一次 swapIndex 应为 " + max + "：" + LastOf(m1, "invitation_shown"));
            int m2 = ResearchLog.Mark, ds1 = server.DeepseekBodies().Count;
            card.OnSwapClicked();
            yield return TourEditorRegression.Frames(3);
            if (server.DeepseekBodies().Count != ds1 || ResearchLog.Since(m2).Count != 0 || card.Thinking) problems.Add("换满后再点不该有请求或日志");
            card.OnCloseClicked();
            yield return TourEditorRegression.Frames(1);
            foreach (var w in AskOnce(qa, support, fake, "测试问题 2")) yield return w;
            foreach (var w in SwapFirstCard(support, fake, server, "大礼堂换题测试：下一轮的第一题")) yield return w;
            if (!card.Showing || card.SwapsLeft != max) problems.Add("下一轮的新卡次数应重置为 " + max + "：" + card.SwapsLeft);
            report.Add(Line(problems.Count == 0, "换一个：每轮最多换 " + max + " 次，换满后「换一个」变灰、再点不发请求不记日志；下一轮重置", problems));

            // 3. 失败恢复：余额不足、重复题、超时
            problems = new List<string>();
            foreach (var mode in new[] { "http402", "dup", "hang" })
            {
                if (card.Showing) card.OnCloseClicked();
                yield return TourEditorRegression.Frames(1);
                foreach (var w in AskOnce(qa, support, fake, "测试问题 失败 " + mode)) yield return w;
                int mOld = ResearchLog.Mark;
                // 三轮的第一题要彼此差得够远：前一轮的题已记进已跳过 / 显示过没接受，只差一个词会被当成重复
                string first = mode == "http402" ? "大礼堂换题测试：礼堂的座椅是什么木头做的" : mode == "dup" ? "大礼堂换题测试：正门台阶一共有多少级" : "大礼堂换题测试：穹顶上的避雷针是哪年装的";
                foreach (var w in SwapFirstCard(support, fake, server, first)) yield return w;
                if (!card.Showing || !card.FollowupQuestion.StartsWith(first)) { problems.Add(mode + "：第一题没出（前置条件）：" + support.LastMainReason); continue; }
                string qOld = card.FollowupQuestion, idOld = card.InvitationId, prepOld = ShownPrep(mOld);
                int m3 = ResearchLog.Mark;
                if (mode == "dup") server.FixedQuestion = "测试问题 1";
                else server.DeepseekMode = mode;
                if (mode == "hang") config.Data.parameters.followupTimeoutSeconds = 2f;
                foreach (var w in SwapAndWait(card, support, 10)) yield return w;
                config.Data.parameters.followupTimeoutSeconds = savedTimeout;
                server.DeepseekMode = "ok_kb";
                if (mode == "hang") server.ReleaseHeld();
                string shownR = LastOf(m3, "invitation_shown");
                string checkR = LastOf(m3, "support_display_check");
                if (checkR.Length > 0 && FieldValue(checkR, "swap") != "true") problems.Add(mode + "：换题没出的检查应带 swap=true：" + checkR);
                if (FieldValue(LastOf(m3, "support_prepare_result"), "swap") != "true" && mode != "hang") problems.Add(mode + "：换题准备结果应带 swap=true");
                if (!card.Showing || card.FollowupQuestion != qOld || !card.Restored || card.SwapsLeft != 0 || card.swapButton.interactable) problems.Add(mode + "：应恢复上一题「" + card.FollowupQuestion + "」Restored=" + card.Restored + " left=" + card.SwapsLeft);
                if (FieldValue(shownR, "swapRestored") != "true" || FieldValue(shownR, "swapOf") != idOld || FieldValue(shownR, "prepId") != prepOld) problems.Add(mode + " 恢复日志：" + shownR + "（prepId 应为 " + prepOld + "）");
                if (mode == "hang" && card.Showing)
                {
                    int reqs = CountType(m3, "qa_request");
                    card.OnAcceptClicked();
                    yield return TourEditorRegression.Frames(3);
                    string req = LastOf(m3, "qa_request");
                    if (CountType(m3, "qa_request") != reqs + 1 || FieldValue(req, "prepId") != prepOld || FieldValue(req, "origin") != "followup") problems.Add("恢复后「问这个」：" + req);
                    for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
                    PanelManager.Instance.CloseCurrent();
                    yield return TourEditorRegression.Seconds(0.4);
                    if (AvatarPresenter.Instance != null) AvatarPresenter.Instance.FinishChatNow();
                    for (int i = 0; i < 600 && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
                    fake.Advance(2.0);
                    yield return TourEditorRegression.Frames(3);
                }
            }
            report.Add(Line(problems.Count == 0, "换一个：余额不足 / 重复题 / 超时 → 恢复上一题（swapRestored、原 prepId）、不能再换；恢复后「问这个」问的是这一题", problems));

            // 5. 思考中打开「详情」：卡片跟着换位置，结果显示在当前位置（对话时菜单隐藏，只有主界面的卡能这样）
            problems = new List<string>();
            if (card.Showing) card.OnCloseClicked();
            yield return TourEditorRegression.Frames(1);
            foreach (var w in AskOnce(qa, support, fake, "测试问题 换位置")) yield return w;
            foreach (var w in SwapFirstCard(support, fake, server, "大礼堂换题测试：换位置用的题")) yield return w;
            server.DeepseekMode = "hang";
            card.OnSwapClicked();
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.Open(PanelManager.DetailId);
            yield return TourEditorRegression.Seconds(0.4);
            if (!card.Thinking || card.CurrentPlacement != InvitationCard.Placement.Panel) problems.Add("打开详情后：Thinking=" + card.Thinking + " 位置 " + card.CurrentPlacement);
            server.FixedQuestion = "大礼堂换题测试：换位置后的新题";
            server.DeepseekMode = "ok_kb";
            server.ReleaseHeld();
            for (int i = 0; i < 600 && (support.Swapping || card.Thinking); i++) yield return TourEditorRegression.Frames(1);
            if (card.Thinking || !card.FollowupQuestion.StartsWith("大礼堂换题测试：换位置后") || card.CurrentPlacement != InvitationCard.Placement.Panel) problems.Add("结果：Thinking=" + card.Thinking + "「" + card.FollowupQuestion + "」位置 " + card.CurrentPlacement);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            report.Add(Line(problems.Count == 0, "换一个：思考中打开「详情」卡片跟着挪到面板下方、仍在思考，新题显示在当前位置", problems));

            // 7. 「不用了」记 close 进显示过没接受
            problems = new List<string>();
            if (card.Showing) card.OnCloseClicked();
            yield return TourEditorRegression.Frames(1);
            foreach (var w in AskOnce(qa, support, fake, "测试问题 不用了")) yield return w;
            foreach (var w in SwapFirstCard(support, fake, server, "大礼堂换题测试：不用了的题")) yield return w;
            string qD = card.FollowupQuestion;
            card.OnCloseClicked();
            yield return TourEditorRegression.Frames(1);
            if (card.LastOutcome != InvitationCard.OutcomeClose || !dlt.ShownNotAccepted.Contains(qD)) problems.Add("「不用了」：" + card.LastOutcome);
            report.Add(Line(problems.Count == 0, "换一个：追问卡「不用了」记 close、问句进「显示过没接受」", problems));

            // 4. 思考中被打断：提问、结束对话、离开地点、结束参观（最后一个会结束会话）
            problems = new List<string>();
            foreach (var how in new[] { "ask", "end_chat", "leave", "end_session" })
            {
                if (card.Showing) card.Cancel("test");
                yield return TourEditorRegression.Frames(1);
                if (RegionController.Instance.CurrentPlaceId != "seu_dlt_01") foreach (var w in GoTo("seu_dlt_01")) yield return w;
                foreach (var w in AskOnce(qa, support, fake, "测试问题 打断 " + how)) yield return w;
                foreach (var w in SwapFirstCard(support, fake, server, "大礼堂换题测试：打断用的题 " + how)) yield return w;
                if (how == "end_chat")
                {
                    PanelManager.Instance.Open(PanelManager.QaId);
                    yield return TourEditorRegression.Seconds(0.4);
                }
                server.DeepseekMode = "hang";
                int m4 = ResearchLog.Mark;
                card.OnSwapClicked();
                yield return TourEditorRegression.Frames(3);
                if (!support.Swapping) problems.Add(how + "：没有进入换题");
                if (how == "ask") { PanelManager.Instance.Open(PanelManager.QaId); yield return TourEditorRegression.Seconds(0.3); qa.questionInput.text = "测试问题 打断提问"; qa.SendQuestion(); }
                else if (how == "end_chat") PanelManager.Instance.CloseCurrent();
                else if (how == "leave") RegionController.Instance.Leave("user_leave");
                else ResearchFlow.Instance.EndSession("test");
                yield return TourEditorRegression.Frames(3);
                server.DeepseekMode = "ok_kb";
                server.ReleaseHeld();
                yield return TourEditorRegression.Seconds(0.6);
                fake.Advance(2.0);
                yield return TourEditorRegression.Frames(3);
                if (card.Thinking || support.Swapping) problems.Add(how + "：还在换题 Thinking=" + card.Thinking);
                if (how != "ask" && card.Showing) problems.Add(how + "：卡片应收起");
                string cancelled = ResearchLog.Since(m4).FirstOrDefault(l => l.Contains("\"type\":\"support_cancelled\"") && FieldValue(l, "swap") == "true") ?? "";
                if (cancelled.Length == 0) problems.Add(how + "：作废的换题应记 support_cancelled swap=true");
                if (ResearchLog.Since(m4).Any(l => l.Contains("\"type\":\"invitation_shown\"") && FieldValue(l, "swapOf").Length > 0)) problems.Add(how + "：迟到的换题结果不该显示");
                for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
                if (PanelManager.Instance.CurrentId != "") { PanelManager.Instance.CloseCurrent(); yield return TourEditorRegression.Seconds(0.4); }
                if (AvatarPresenter.Instance != null) AvatarPresenter.Instance.FinishChatNow();
            }
            report.Add(Line(problems.Count == 0, "换一个：思考中提问、结束对话、离开地点、结束参观 → 换题作废，迟到的结果不显示", problems));
            EndC(server);
            yield return TourEditorRegression.Frames(2);

            // 6. 练习点：不调 AI，直接恢复同一题
            problems = new List<string>();
            var server2 = UseFakeDeepseek(qa);
            fake = new FakeClock { Now = ResearchClock.Now };
            ResearchClock.Current = fake;
            ResearchFlow.Instance.StartPractice(TourMode.C, "P003", false);
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            NarrationTracker.Instance.Stop("test");
            string scripted = config.Data.practice.followupQuestion;
            foreach (var w in AskOnceKeep(qa, "测试练习问题")) yield return w;
            for (int i = 0; i < 600 && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
            fake.Advance(2.0);
            yield return TourEditorRegression.Frames(3);
            if (!card.Showing || card.FollowupQuestion != scripted) problems.Add("练习追问没出：" + support.LastMainReason);
            else
            {
                int m6 = ResearchLog.Mark, ds6 = server2.DeepseekBodies().Count;
                foreach (var w in SwapAndWait(card, support)) yield return w;
                if (server2.DeepseekBodies().Count != ds6) problems.Add("练习点换题不该调 DeepSeek");
                if (!card.Showing || card.FollowupQuestion != scripted || !card.Restored || FieldValue(LastOf(m6, "invitation_shown"), "swapRestored") != "true") problems.Add("练习点应恢复同一题：「" + card.FollowupQuestion + "」Restored=" + card.Restored);
            }
            if (card.Showing) card.Cancel("test");
            report.Add(Line(problems.Count == 0, "换一个：练习点（固定追问）不调 AI，直接恢复同一题并提示", problems));
            EndC(server2);
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 进入问答就出起始问题（2026-10-28，用户在头显上提出）

        /// <summary>打开问答（和叮东对话）并等叮东到位。</summary>
        static IEnumerable<object> OpenChat()
        {
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.3);
            var chat = ChatModeView.Instance;
            for (int i = 0; i < 600 && chat != null && !chat.Ready; i++) yield return TourEditorRegression.Frames(1);
            yield return TourEditorRegression.Frames(3);
        }

        static IEnumerable<object> CloseChat()
        {
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            if (AvatarPresenter.Instance != null) AvatarPresenter.Instance.FinishChatNow();
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunChatStarter(List<string> report)
        {
            FakeRagflowServer server;
            var fake = StartCDeepseek("P003", out server);
            yield return TourEditorRegression.Frames(3);
            var support = SupportController.Instance;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var card = support != null ? support.card : null;
            var config = ResearchConfig.Load();
            if (support == null || card == null || qa == null || config == null)
            {
                report.Add(Line(false, "进入问答出起始问题", new[] { "缺少 SupportController / 卡片 / 问答 / 配置" }));
                EndC(server);
                yield break;
            }
            var session = ResearchSession.Current;

            // 1. 本站还没提问：进入问答、叮东到位后马上出卡（对话位置），是本站第一条可推的起始问题
            var problems = new List<string>();
            foreach (var w in GoTo("seu_dlt_01")) yield return w;
            var dlt = session.Places.Get("seu_dlt_01");
            var eligible = SupportRules.EligibleStarters(config, dlt, "seu_dlt_01");
            int m1 = ResearchLog.Mark;
            foreach (var w in OpenChat()) yield return w;
            var first = card.SelectedStarter;
            if (!card.Showing || card.CurrentKind != InvitationCard.Kind.Starter || card.CurrentPlacement != InvitationCard.Placement.Chat) problems.Add("进入问答没出起始问题卡：Showing=" + card.Showing + " " + card.CurrentKind + " " + card.CurrentPlacement + " " + support.LastMainReason);
            else
            {
                if (eligible.Count == 0 || first == null || first.entryId != eligible[0].entryId) problems.Add("应是第一条可推的起始问题：" + (first != null ? first.entryId : "null"));
                if (card.headText.text != (first != null ? first.question : "") || card.tagText.text != (first != null ? first.category : "")) problems.Add("卡上问句「" + card.headText.text + "」标签「" + card.tagText.text + "」");
                var shown = VisibleCardButtons(card);
                if (shown.Count != 3 || !shown.Contains(card.acceptButton) || !shown.Contains(card.swapButton) || !shown.Contains(card.skipButton)) problems.Add("按钮：" + Names(shown) + "（应为问这个 / 换一个 / 不用了）");
                if (LabelOf(card.skipButton) != InvitationCard.DeclineLabel) problems.Add("第三个按钮应叫「不用了」：" + LabelOf(card.skipButton));
                if (card.SwapsLeft != Mathf.Min(eligible.Count - 1, config.Data.parameters.followupMaxSwaps)) problems.Add("还能换 " + card.SwapsLeft + " 次（可推 " + eligible.Count + " 条）");
                string opp = LastOf(m1, "support_opportunity");
                string shownLog = LastOf(m1, "invitation_shown");
                if (FieldValue(opp, "kind") != SupportController.KindChatOpen || FieldValue(opp, "branch") != SupportRules.BranchStarter) problems.Add("机会：" + opp);
                if (FieldValue(shownLog, "branch") != SupportRules.BranchStarter || FieldValue(shownLog, "placement") != "chat" || FieldValue(shownLog, "entryId") != (first != null ? first.entryId : "?")) problems.Add("显示日志：" + shownLog);
            }
            report.Add(Line(problems.Count == 0, "进入问答出起始问题：本站还没提问时叮东到位就出卡（对话位置、本站分类做标签），按钮问这个 / 换一个 / 不用了，机会 chat_open", problems));

            // 2. 换一个：马上换成下一条（不调 AI），旧的记已跳过
            problems = new List<string>();
            int m2 = ResearchLog.Mark, ds2 = server.DeepseekBodies().Count;
            string idFirst = card.InvitationId;
            int left = card.SwapsLeft;
            card.OnSwapClicked();
            yield return TourEditorRegression.Frames(3);
            var second = card.SelectedStarter;
            if (card.Thinking || !card.Showing || second == null || first == null || second.entryId == first.entryId) problems.Add("换一个后：Thinking=" + card.Thinking + " 现在 " + (second != null ? second.entryId : "null"));
            if (server.DeepseekBodies().Count != ds2) problems.Add("起始问题换一个不该调 DeepSeek");
            if (card.SwapsLeft != left - 1) problems.Add("次数 " + card.SwapsLeft + "（应为 " + (left - 1) + "）");
            if (first != null && !dlt.StarterSkipped.Contains(first.entryId)) problems.Add("换掉的起始问题应记已跳过");
            string closed2 = LastOf(m2, "invitation_closed");
            string shown2 = LastOf(m2, "invitation_shown");
            if (FieldValue(closed2, "outcome") != InvitationCard.OutcomeSwap || FieldValue(closed2, "invitationId") != idFirst) problems.Add("旧卡终态：" + closed2);
            if (FieldValue(shown2, "swapOf") != idFirst || FieldValue(shown2, "entryId") != (second != null ? second.entryId : "?") || FieldValue(shown2, "branch") != SupportRules.BranchStarter) problems.Add("新卡日志：" + shown2);
            report.Add(Line(problems.Count == 0, "进入问答出起始问题：「换一个」马上换成本站另一条起始问题（不调 AI），旧的记已跳过，日志 swap / swapOf", problems));

            // 3. 问这个：按起始问题提问；回答出来后换成 AI 追问卡
            problems = new List<string>();
            int m3 = ResearchLog.Mark;
            server.DeepseekMode = "ok_kb";
            server.FixedQuestion = "大礼堂起始后的追问：穹顶的颜色有什么讲究";
            card.OnAcceptClicked();
            yield return TourEditorRegression.Frames(2);
            string req = LastOf(m3, "qa_request");
            if (FieldValue(req, "origin") != "starter" || FieldValue(req, "entryId") != (second != null ? second.entryId : "?")) problems.Add("提问：" + req);
            for (int i = 0; i < 600 && qa.State == QAPanelController.QaState.Sending; i++) yield return TourEditorRegression.Frames(1);
            for (int i = 0; i < 600 && (support.PreparingFollowup || !card.Showing); i++) yield return TourEditorRegression.Frames(1);
            fake.Advance(2.0);
            yield return TourEditorRegression.Frames(3);
            if (!card.Showing || card.CurrentKind != InvitationCard.Kind.Followup || !card.FollowupQuestion.StartsWith("大礼堂起始后的追问")) problems.Add("回答后应出 AI 追问卡：" + card.CurrentKind + "「" + card.FollowupQuestion + "」" + support.LastMainReason);
            report.Add(Line(problems.Count == 0, "进入问答出起始问题：「问这个」按起始问题提问（origin=starter、entryId），回答后换成 AI 追问卡", problems));
            if (card.Showing) card.OnCloseClicked();
            foreach (var w in CloseChat()) yield return w;

            // 4. 本站已经问过：再进问答不出起始问题卡，也不记 chat_open 机会
            problems = new List<string>();
            int m4 = ResearchLog.Mark;
            foreach (var w in OpenChat()) yield return w;
            if (card.Showing) problems.Add("问过之后再进问答不该出卡：" + card.CurrentKind);
            if (ResearchLog.Since(m4).Any(l => l.Contains("\"type\":\"support_opportunity\"") && FieldValue(l, "kind") == SupportController.KindChatOpen)) problems.Add("问过之后不该记 chat_open 机会");
            foreach (var w in CloseChat()) yield return w;
            report.Add(Line(problems.Count == 0, "进入问答出起始问题：本站已经问过时再进问答不出卡、不记机会", problems));

            // 5. 不用了：本站起始问题都记已跳过，再进问答不出卡；结束对话时卡片收起
            problems = new List<string>();
            foreach (var w in GoTo("seu_mei_01")) yield return w;
            var mei = session.Places.Get("seu_mei_01");
            foreach (var w in OpenChat()) yield return w;
            if (!card.Showing || card.CurrentKind != InvitationCard.Kind.Starter) problems.Add("梅庵进入问答没出卡（前置条件）：" + support.LastMainReason);
            foreach (var w in CloseChat()) yield return w;
            if (card.Showing) problems.Add("结束对话后起始问题卡应收起");
            foreach (var w in OpenChat()) yield return w;
            if (!card.Showing) problems.Add("梅庵再进问答应再出卡（结束对话不算跳过）");
            int eligibleMei = SupportRules.EligibleStarters(config, mei, "seu_mei_01").Count;
            card.OnSkipClicked();
            yield return TourEditorRegression.Frames(2);
            if (card.Showing || card.LastOutcome != InvitationCard.OutcomeSkip || SupportRules.EligibleStarters(config, mei, "seu_mei_01").Count != 0) problems.Add("「不用了」：" + card.LastOutcome + "，还剩可推 " + SupportRules.EligibleStarters(config, mei, "seu_mei_01").Count + "（原 " + eligibleMei + "）");
            foreach (var w in CloseChat()) yield return w;
            int m5 = ResearchLog.Mark;
            foreach (var w in OpenChat()) yield return w;
            if (card.Showing || ResearchLog.Since(m5).Any(l => l.Contains("\"type\":\"support_opportunity\"") && FieldValue(l, "kind") == SupportController.KindChatOpen)) problems.Add("「不用了」后再进问答不该出卡、不该记机会");
            foreach (var w in CloseChat()) yield return w;
            report.Add(Line(problems.Count == 0, "进入问答出起始问题：结束对话时卡片收起（下次进来再出）；「不用了」后本站不再出起始问题", problems));
            EndC(server);
            yield return TourEditorRegression.Frames(2);

            // 6. 普通导览：进入问答不出卡
            problems = new List<string>();
            ResearchFlow.Instance.StartSession(TourMode.Demo, "");
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);
            foreach (var w in GoTo("seu_dlt_01")) yield return w;
            foreach (var w in OpenChat()) yield return w;
            if (card.Showing) problems.Add("普通导览进入问答不该出卡");
            foreach (var w in CloseChat()) yield return w;
            ResearchFlow.Instance.EndSession("test");
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(problems.Count == 0, "进入问答出起始问题：普通导览不出卡", problems));
            // B 组详情资料卡（2026-10-28）：例程顺序变了以后它排在最后；结束会话会弹出开始页，要复位（回到旧检查用的无会话状态）
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }
    }
}
#endif
