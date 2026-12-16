#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SRTP.Tour.Research;
using SRTP.Tour.UI;
using UnityEngine;

namespace SRTP.Tour.Editor
{
    /// <summary>叮东对话问答 · 任务 9：对话中追问卡摆在叮东右侧（Placement.Chat）。</summary>
    static partial class TourChatModeChecks
    {
        static Rect AngleRect(RectTransform rect)
        {
            Rect zone;
            return TourViewZones.Angles(rect, Camera.main.transform, out zone) ? zone : new Rect();
        }

        static bool Overlap(Rect a, Rect b) { return a.xMax > b.xMin && a.xMin < b.xMax && a.yMax > b.yMin && a.yMin < b.yMax; }

        static IEnumerator RunChatFollowup(List<string> report)
        {
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            var qa = Object.FindObjectOfType<QAPanelController>(true);
            var view = QuestionRoot().GetComponent<QAPanelView>();
            var chat = view.GetComponent<ChatModeView>();
            var manager = PanelManager.Instance;
            var pr = AvatarPresenter.Instance;
            bool mock = qa.useMockResponse;
            bool largeText = TourSettings.LargeText;
            qa.useMockResponse = false;
            var server = new TourABCChecks.FakeRagflowServer();
            var p = new List<string>();
            try
            {
                WriteConfig(FakeQaConfig(server, ",\n  \"timeoutSeconds\": 10,\n  \"retryCount\": 0"));
                FollowupClient.DeepseekKeyForTests = null; // 追问也用测试配置里的 DeepSeek Key（指向假服务器）
                ResearchFlow.Instance.StartSession(TourMode.C, "P003");
                manager.CloseCurrent();
                var fake = new FakeClock { Now = ResearchClock.Now };
                ResearchClock.Current = fake;
                yield return TourEditorRegression.Frames(3);
                var support = SupportController.Instance;
                var card = support.card;
                RegionController.Instance.Activate("seu_dlt_01", "test");
                yield return TourEditorRegression.Frames(2);
                NarrationTracker.Instance.Stop("test");
                yield return TourEditorRegression.Frames(2);
                manager.Open(PanelManager.QaId);
                for (var w = Stopwatch.StartNew(); Waiting(() => chat.Ready, w, 4000);) yield return TourEditorRegression.Frames(1);

                // 1. 回答一出现，追问卡就在对话位置
                server.DeepseekMode = "ok_kb";
                const string followupQuestion = "大礼堂的铜质穹顶为什么要做成现在的形状，顶部的采光设计又有什么作用";
                TourSettings.LargeText = false;
                server.FixedQuestion = followupQuestion;
                int mark = ResearchLog.Mark;
                qa.questionInput.text = "测试问题 1";
                qa.SendQuestion();
                for (var w = Stopwatch.StartNew(); Waiting(() => qa.State == QAPanelController.QaState.Answered, w, 6000);) yield return TourEditorRegression.Frames(1);
                yield return TourEditorRegression.Frames(3);
                for (int i = 0; i < 600 && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
                fake.Advance(2.0);
                yield return TourEditorRegression.Frames(4);
                if (!card.Showing || card.CurrentKind != InvitationCard.Kind.Followup) p.Add("回答出现后应出追问卡：" + card.Showing + " " + support.LastMainReason);
                else
                {
                    if (card.CurrentPlacement != InvitationCard.Placement.Chat) p.Add("位置应为 Chat：" + card.CurrentPlacement);
                    if ((card.frame.anchoredPosition - InvitationCard.ChatPosition).magnitude > 0.5f || Mathf.Abs(card.frame.localScale.x - 1f) > 1e-3f /* 追问卡换一个：对话时不再缩小 */) p.Add("对话位置 / 缩放 " + card.frame.anchoredPosition + " " + card.frame.localScale.x);
                    var cardZone = AngleRect(card.frame);
                    float w = pr.LastHeight * pr.widthRatio;
                    var body = new Rect(pr.LastAzimuth - w / 2f, pr.LastElevation - pr.LastHeight / 2f, w, pr.LastHeight);
                    if (Overlap(cardZone, body)) p.Add("追问卡压到叮东：卡 " + cardZone + " 叮东 " + body);
                    var bubble = AngleRect((RectTransform)QuestionRoot().Find("TextCard"));
                    if (Overlap(cardZone, bubble)) p.Add("追问卡压到回答气泡");
                    string shown = ResearchLog.Since(mark).LastOrDefault(l => l.Contains("\"type\":\"invitation_shown\"")) ?? "";
                    if (TourABCChecks.FieldValue(shown, "placement") != "chat") p.Add("invitation_shown placement：" + TourABCChecks.FieldValue(shown, "placement"));
                }
                report.Add(Line(p.Count == 0, "追问卡：对话中回答一出现就显示在叮东右侧（不压叮东和气泡），记 placement chat", p));

                // 2. 点「问这个」：问句进游客气泡、按追问发出
                p = new List<string>();
                int requests = ResearchLog.Since(mark).Count(l => l.Contains("\"type\":\"qa_request\""));
                server.FixedQuestion = "大礼堂测试追问：礼堂能坐多少人";
                card.OnAcceptClicked();
                yield return TourEditorRegression.Frames(3);
                string req = ResearchLog.Since(mark).LastOrDefault(l => l.Contains("\"type\":\"qa_request\"")) ?? "";
                if (ResearchLog.Since(mark).Count(l => l.Contains("\"type\":\"qa_request\"")) != requests + 1 || TourABCChecks.FieldValue(req, "origin") != "followup") p.Add("qa_request：" + req);
                CheckVisitorLayout(chat, followupQuestion + "？", ChatModeView.VisitorFontSize, true, p);
                TourEditorRegression.PanelShot("点击较长追问卡");
                report.Add(Line(p.Count == 0, "追问卡：点「问这个」后问句进游客气泡、按追问发出", p));

                // 3. 新回答的追问顶替旧卡，仍在对话位置
                p = new List<string>();
                for (var w = Stopwatch.StartNew(); Waiting(() => qa.State == QAPanelController.QaState.Answered, w, 6000);) yield return TourEditorRegression.Frames(1);
                yield return TourEditorRegression.Frames(3);
                for (int i = 0; i < 600 && support.PreparingFollowup; i++) yield return TourEditorRegression.Frames(1);
                fake.Advance(2.0);
                yield return TourEditorRegression.Frames(4);
                if (!card.Showing || card.CurrentPlacement != InvitationCard.Placement.Chat) p.Add("新追问卡应在对话位置：" + card.Showing + " " + card.CurrentPlacement);
                report.Add(Line(p.Count == 0, "追问卡：新回答的追问卡照样出现在对话位置", p));

                // 4. 结束对话：追问卡随对话收起（10-30：不再挪回主界面）
                p = new List<string>();
                if (view.speech != null) view.speech.Stop("test");
                manager.CloseCurrent();
                yield return TourEditorRegression.Frames(4);
                if (card.Showing) p.Add("结束对话后追问卡应收起：" + card.CurrentPlacement);
                else if (card.LastOutcome != InvitationCard.OutcomeCancel || card.LastReason != InvitationCard.ReasonPanelClosed)
                    p.Add("终态应为 cancel/panel_closed：" + card.LastOutcome + "/" + card.LastReason);
                if (card.Showing) card.OnCloseClicked();
                report.Add(Line(p.Count == 0, "追问卡：结束对话后收起（cancel/panel_closed）", p));
            }
            finally
            {
                if (manager.CurrentId.Length > 0) manager.CloseCurrent();
                if (ResearchSession.Current != null) ResearchFlow.Instance.EndSession("test");
                server.Dispose();
                QAServerConfig.PathOverride = null;
                QAServerConfig.Apply(true);
                qa.useMockResponse = mock;
                TourSettings.LargeText = largeText;
                ResearchTestKit.ResetAll();
            }
            for (int i = 0; i < 300 && pr.InChat; i++) yield return TourEditorRegression.Frames(1);
        }
    }
}
#endif
