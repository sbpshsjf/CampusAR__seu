#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SRTP.Tour.Dev;
using SRTP.Tour.Research;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace SRTP.Tour.Editor
{
    /// <summary>叮东对话问答 · 任务 8：对话模式界面（场景布局、进入 / 退出、自动发送、没听清、打字退路、失败、来源行、大字号分页）。</summary>
    static partial class TourChatModeChecks
    {
        static Transform QuestionRoot()
        {
            var view = UnityEngine.Object.FindObjectsOfType<QAPanelView>(true).FirstOrDefault();
            return view != null ? view.transform : null;
        }

        static string ChatScene()
        {
            var problems = new List<string>();
            var q = QuestionRoot();
            if (q == null) return Line(false, "对话界面：场景", new[] { "没有 QAPanelView" });
            var chat = q.GetComponent<ChatModeView>();
            if (chat == null || chat.view == null || chat.voiceInput == null || chat.stand == null || chat.visitorBubble == null || chat.visitorText == null || chat.typeButton == null || chat.hideWhileChatting.Length != 2)
                problems.Add("ChatModeView 没接好");
            Func<string, RectTransform> child = n => q.Cast<Transform>().FirstOrDefault(t => t.name == n) as RectTransform;
            Action<string, Vector2, Vector2> at = (n, pos, size) =>
            {
                var r = child(n);
                if (r == null) { problems.Add("缺 " + n); return; }
                if ((r.anchoredPosition - pos).magnitude > 0.5f || (r.sizeDelta - size).magnitude > 0.5f) problems.Add(n + " 位置 " + r.anchoredPosition + " 尺寸 " + r.sizeDelta + "（应为 " + pos + " " + size + "）");
            };
            at(ApplyChatMode.StandName, ApplyChatMode.StandPosition, ApplyChatMode.StandSize);
            at("TextCard", ApplyChatMode.BubblePosition, ApplyChatMode.BubbleSize);
            at("VoiceButton", ApplyChatMode.VoicePosition, ApplyChatMode.VoiceSize);
            at(ApplyChatMode.TypeButtonName, ApplyChatMode.VoicePosition, ApplyChatMode.VoiceSize);
            at("QACloseButton", ApplyChatMode.EndPosition, ApplyChatMode.EndSize);
            at("QAPrevButton", ApplyChatMode.PrevPosition, ApplyChatMode.PagerButtonSize);
            at("QANextButton", ApplyChatMode.NextPosition, ApplyChatMode.PagerButtonSize);
            at("QAPageText", ApplyChatMode.PagePosition, ApplyChatMode.PageSize);
            at(ApplyChatMode.SourceLineName, ApplyChatMode.SourcePosition, ApplyChatMode.SourceSize);
            at("QASpeechButton", ApplyChatMode.SpeechPosition, ApplyChatMode.SpeechSize);
            var visitor = child(ApplyChatMode.VisitorName);
            if (visitor == null || Mathf.Abs(visitor.anchoredPosition.y - ApplyChatMode.VisitorY) > 0.5f || Mathf.Abs(visitor.sizeDelta.y - ApplyChatMode.VisitorHeight) > 0.5f) problems.Add("游客气泡位置 / 高度不对");
            if (chat != null && chat.visitorText != null && (chat.visitorText.enableAutoSizing || !chat.visitorText.enableWordWrapping
                || chat.visitorText.overflowMode != TextOverflowModes.Ellipsis || chat.visitorText.fontSize != ChatModeView.VisitorFontSize))
                problems.Add("游客文字应以大字号换行，并限制在气泡内");
            foreach (var n in new[] { "SendButton", "QuestionInput", "QAServerButton", "QAServerEditButton", "QAServerStatus", "QAServerTestButton", "QAServerSaveButton", "VoiceStatusText" })
            {
                var r = child(n);
                if (r != null && r.gameObject.activeSelf) problems.Add(n + " 应隐藏");
            }
            var panelImage = q.GetComponent<Image>();
            if (panelImage != null && panelImage.enabled) problems.Add("原问答面板的底板应关掉（会盖在叮东后面）");
            var card = child("TextCard");
            foreach (var n in new[] { "AssistantHeader", "QAServerKeypad" })
            {
                var t = card != null ? card.Find(n) : null;
                if (t != null && t.gameObject.activeSelf) problems.Add(n + " 应隐藏");
            }
            if (card != null && card.Find(ApplyChatMode.TailName) == null) problems.Add("回答气泡没有尾巴");
            var close = child("QACloseButton");
            var closeLabel = close != null ? close.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault() : null;
            if (closeLabel == null || closeLabel.text != ChatModeView.EndLabel) problems.Add("「结束对话」文字：" + (closeLabel != null ? closeLabel.text : "null"));
            // 叮东站位看起来 22°（相机在原点、Canvas 在 2 m）
            var stand = child(ApplyChatMode.StandName);
            if (stand != null)
            {
                var corners = new Vector3[4];
                stand.GetWorldCorners(corners);
                float top = corners.Max(c => LandmarkTitleCard.Elevation(c)), bottom = corners.Min(c => LandmarkTitleCard.Elevation(c));
                if (Mathf.Abs(top - bottom - 22f) > 1f) problems.Add("叮东站位高 " + (top - bottom).ToString("0.0") + "°");
            }
            // 文字整理
            var sources = new[] { new RagflowProtocol.Source { document_name = "gate_04_特别之处.md" }, new RagflowProtocol.Source { document_name = "hall_02_function.md" }, new RagflowProtocol.Source { document_name = "mei_04_位置.md" } };
            if (QAPanelView.SourceLine(sources) != "资料：特别之处、function") problems.Add("来源行：" + QAPanelView.SourceLine(sources));
            if (QAPanelView.SourceLine(new RagflowProtocol.Source[0]) != "" || QAPanelView.SourceLine(null) != "") problems.Add("没有来源时应为空串");
            if (QAPanelView.SourceLine(new[] { sources[0], sources[0] }) != "资料：特别之处") problems.Add("同一文档只写一次");
            // 新文字在正文字体里（含后备）
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ApplyTourTheme.ThemePath);
            if (theme != null && theme.bodyFont != null)
                foreach (var s in QAPanelView.FixedTexts().Concat(new[] { ChatModeView.GreetLine, ChatModeView.NoSpeechLine, ChatModeView.NoVoiceLine, ChatModeView.EndLabel, ChatModeView.TypeLabel }))
                {
                    uint[] missing;
                    if (!theme.bodyFont.HasCharacters(s, out missing, true, false)) problems.Add("正文字体缺「" + s + "」里的字");
                }
            return Line(problems.Count == 0, "对话界面：气泡、游客气泡、语音 / 打字按钮、结束对话、翻页、来源行按草稿 1 摆放；输入框、发送、服务器、改地址隐藏；叮东站位 22°；来源行；新文字都有字形", problems);
        }

        // ---------------------------------------------------------------- 例程

        static bool Waiting(Func<bool> condition, Stopwatch watch, int ms) { return !condition() && watch.ElapsedMilliseconds < ms; }

        static void CheckVisitorLayout(ChatModeView chat, string question, float fontSize, bool multiline, List<string> problems)
        {
            var label = chat.visitorText;
            if (chat.VisitorQuestion != question) problems.Add("游客气泡文字：" + chat.VisitorQuestion);
            if (label == null || chat.visitorBubble == null || !chat.visitorBubble.activeInHierarchy)
            {
                problems.Add("游客气泡没有显示");
                return;
            }

            label.ForceMeshUpdate();
            var bubble = (RectTransform)chat.visitorBubble.transform;
            if (!Mathf.Approximately(label.fontSize, fontSize) || label.enableAutoSizing) problems.Add("游客文字字号：" + label.fontSize);
            if ((label.textInfo.lineCount > 1) != multiline) problems.Add("游客文字行数：" + label.textInfo.lineCount);
            if (label.isTextTruncated || label.textInfo.characterCount < question.Length) problems.Add("游客文字没有完整显示");
            if (!Mathf.Approximately(bubble.anchoredPosition.x + bubble.rect.xMax, chat.visitorRight)
                || !Mathf.Approximately(bubble.anchoredPosition.y + bubble.rect.yMin, ChatModeView.VisitorBottom))
                problems.Add("游客气泡的右沿或底沿偏移");
            if (bubble.rect.height > ChatModeView.VisitorMaxHeight || bubble.rect.width > ChatModeView.VisitorMaxWidth
                || ApplyChatMode.Overlaps(bubble, (RectTransform)chat.transform.Find("TextCard")))
                problems.Add("游客气泡超出布局范围或挡住回答");
            var labelRect = label.rectTransform;
            for (int i = 0; i < label.textInfo.characterCount; i++)
            {
                var glyph = label.textInfo.characterInfo[i];
                if (!glyph.isVisible) continue;
                var bottomLeft = bubble.InverseTransformPoint(labelRect.TransformPoint(glyph.bottomLeft));
                var topRight = bubble.InverseTransformPoint(labelRect.TransformPoint(glyph.topRight));
                if (bottomLeft.x >= bubble.rect.xMin - 0.5f && bottomLeft.y >= bubble.rect.yMin - 0.5f
                    && topRight.x <= bubble.rect.xMax + 0.5f && topRight.y <= bubble.rect.yMax + 0.5f) continue;
                problems.Add("游客文字有字符超出气泡");
                break;
            }
        }

        static IEnumerator RunChat(List<string> report)
        {
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var q = QuestionRoot();
            var chat = q != null ? q.GetComponent<ChatModeView>() : null;
            var view = q != null ? q.GetComponent<QAPanelView>() : null;
            var pr = AvatarPresenter.Instance;
            var manager = PanelManager.Instance;
            var door = TourTargetSimulator.EnabledObservers().FirstOrDefault(o => o.TargetName == "door8");
            if (qa == null || chat == null || view == null || pr == null || manager == null || door == null) { report.Add(Line(false, "对话 准备", new[] { "缺少 QAPanelController / ChatModeView / AvatarPresenter / PanelManager / door8" })); yield break; }
            bool mock = qa.useMockResponse;
            qa.useMockResponse = false;
            var sim = QALocalVoiceInput.Simulation;
            string simText = sim.text; float simPeak = sim.peak;
            bool? simAvailable = QAVoiceAvailability.Simulated;
            bool largeText = TourSettings.LargeText;
            var server = new TourABCChecks.FakeRagflowServer();
            var voice = pr.GetComponent<DingdongVoice>();
            var said = new List<string>();
            try
            {
                WriteConfig(FakeQaConfig(server, ",\n  \"timeoutSeconds\": 10,\n  \"retryCount\": 0"));
                TourTargetSimulator.SetStatus(door, Vuforia.Status.TRACKED, 0.5f, 0.283f);
                yield return TourEditorRegression.Seconds(0.5);
                var status = GameObject.Find("Canvas").transform.Find("TopStatusBar");

                // 2. 进入
                var p = new List<string>();
                int spoken0 = voice != null ? voice.SpokenCount + voice.SilentCount : 0;
                manager.OnNavClicked(PanelManager.QaId);
                yield return TourEditorRegression.Frames(6);
                if (!chat.Active || !manager.IsOpen(PanelManager.QaId)) p.Add("没有进入对话");
                if (NavMenu.Instance != null && !NavMenu.Instance.Hidden) p.Add("菜单没有隐藏");
                var statusGroup = status != null ? status.GetComponent<CanvasGroup>() : null;
                if (statusGroup == null || statusGroup.alpha > 0.01f) p.Add("顶部状态条没有隐藏");
                if (!LandmarkTitleCard.SuppressedByChat) p.Add("标题牌没有隐藏");
                if (pr.Chat != AvatarPresenter.ChatPhase.WalkingIn) p.Add("叮东应在走过来：" + pr.Chat);
                if (chat.Ready || view.voiceButton.interactable) p.Add("叮东到位前语音按钮应不可点");
                for (var w = Stopwatch.StartNew(); Waiting(() => chat.Ready, w, 4000);) yield return TourEditorRegression.Frames(1);
                yield return TourEditorRegression.Frames(3);
                if (!chat.Ready || !view.voiceButton.interactable) p.Add("到位后语音按钮应可点");
                if (view.stateTitle == null || view.stateTitle.text != ChatModeView.GreetLine) p.Add("气泡标题：" + (view.stateTitle != null ? view.stateTitle.text : "null"));
                if (voice != null && voice.SpokenCount + voice.SilentCount <= spoken0) p.Add("叮东没有说问候");
                report.Add(Line(p.Count == 0, "对话：点「问答」后菜单、状态条、标题牌隐藏，叮东走过来，到位后能说话、问「想问我什么呀？」", p));

                // 2b. 追问卡换一个（2026-10-28，草稿 2 08A）：「结束对话」在「点我说话」右边、同一行
                p = new List<string>();
                var endRect = q.Find("QACloseButton") as RectTransform;
                var voiceRect = (RectTransform)view.voiceButton.transform;
                if (endRect == null) p.Add("没有 QACloseButton");
                else
                {
                    if (Vector2.Distance(endRect.anchoredPosition, new Vector2(290f, -640f)) > 0.5f || Vector2.Distance(endRect.rect.size, new Vector2(220f, 80f)) > 0.5f) p.Add("位置 " + endRect.anchoredPosition + " 尺寸 " + endRect.rect.size + "（应为 (290,-640) 220×80）");
                    if (Mathf.Abs(endRect.anchoredPosition.y - voiceRect.anchoredPosition.y) > 0.5f) p.Add("和「点我说话」不在同一行");
                    float gapX = (endRect.anchoredPosition.x - endRect.rect.width / 2f) - (voiceRect.anchoredPosition.x + voiceRect.rect.width / 2f);
                    if (gapX < 16f) p.Add("和「点我说话」间距 " + gapX);
                    if (ApplyChatMode.InsideBubble(endRect)) p.Add("压在回答气泡里");
                    if (chat.stand != null && ApplyChatMode.Overlaps(endRect, chat.stand)) p.Add("压到叮东");
                    if (!endRect.gameObject.activeInHierarchy) p.Add("没有显示");
                }
                report.Add(Line(p.Count == 0, "对话：「结束对话」在「点我说话」右边、同一行、间距 ≥ 16，不压叮东和气泡", p));

                // 3. 语音提问：说完自动发送
                p = new List<string>();
                const string voiceQuestion = "大礼堂最初是谁设计的，1931 年建成时的用途是什么？我还想知道铜质穹顶为什么会变成现在的颜色，以及两侧的建筑是在哪一年加建的。";
                TourSettings.LargeText = false;
                sim.text = voiceQuestion; sim.peak = 0.5f;
                int bodies0 = server.QaBodies().Count;
                view.voiceButton.onClick.Invoke();
                yield return TourEditorRegression.Seconds(0.8);
                if (view.voiceInput.State != QALocalVoiceInput.VoiceState.Listening) p.Add("没有开始听：" + view.voiceInput.State);
                var label = view.voiceButton.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault();
                if (label == null || label.text != QAPanelView.VoiceStopLabel) p.Add("按钮文字应为「说完了」：" + (label != null ? label.text : "null"));
                view.voiceButton.onClick.Invoke();
                for (var w = Stopwatch.StartNew(); Waiting(() => qa.State == QAPanelController.QaState.Answered, w, 6000);) yield return TourEditorRegression.Frames(1);
                yield return TourEditorRegression.Frames(4);
                if (server.QaBodies().Count != bodies0 + 1) p.Add("问答请求 " + (server.QaBodies().Count - bodies0) + " 个");
                CheckVisitorLayout(chat, voiceQuestion, ChatModeView.VisitorFontSize, true, p);
                TourEditorRegression.PanelShot("语音长问题");
                TourSettings.LargeText = true;
                yield return TourEditorRegression.Frames(2);
                CheckVisitorLayout(chat, voiceQuestion, ChatModeView.VisitorLargeFontSize, true, p);
                TourEditorRegression.PanelShot("语音长问题_大字");
                TourSettings.LargeText = false;
                if (view.Mode != QAPanelView.ModeAnswered) p.Add("没显示回答：" + view.Mode);
                if (view.sourceLine == null || !view.sourceLine.gameObject.activeSelf || !view.sourceLine.text.StartsWith("资料：")) p.Add("来源行：" + (view.sourceLine != null ? view.sourceLine.text : "null"));
                var speech = view.speech;
                for (var w = Stopwatch.StartNew(); Waiting(() => speech != null && speech.Speaking, w, 3000);) yield return TourEditorRegression.Frames(1);
                if (speech == null || !speech.Speaking) p.Add("没有朗读");
                report.Add(Line(p.Count == 0, "对话：点「点我说话」→「说完了」→ 识别出的话进游客气泡、自动发出，回答显示在气泡里并朗读，底部有来源行", p));

                // 4. 朗读中点语音：停止朗读、开始听
                p = new List<string>();
                int mark = ResearchLog.Mark;
                view.voiceButton.onClick.Invoke();
                yield return TourEditorRegression.Seconds(0.5);
                if (speech != null && speech.Speaking) p.Add("朗读没有停");
                if (view.voiceInput.State != QALocalVoiceInput.VoiceState.Listening) p.Add("没有开始听：" + view.voiceInput.State);
                view.voiceInput.Cancel();
                yield return TourEditorRegression.Frames(3);
                report.Add(Line(p.Count == 0, "对话：叮东朗读时点「点我说话」，朗读立刻停止并开始听", p));

                // 4b. 终审：叮东自己说话（问候、「没听清」，龙铃约 2.5 s）时点「点我说话」，叮东马上住口，麦克风不录进他的声音
                p = new List<string>();
                var testClip = AudioClip.Create("叮东测试台词", 44100 * 3, 1, 44100, false);
                if (voice == null) p.Add("没有 DingdongVoice");
                else
                {
                    voice.Source.clip = testClip;
                    voice.Source.Play();
                    yield return TourEditorRegression.Frames(2);
                    if (!voice.Speaking) p.Add("测试台词没有播放（前置条件）");
                    view.voiceButton.onClick.Invoke();
                    yield return TourEditorRegression.Frames(3);
                    if (voice.Speaking) p.Add("开始录音时叮东还在说话");
                    view.voiceInput.Cancel();
                    yield return TourEditorRegression.Frames(3);
                }
                report.Add(Line(p.Count == 0, "对话：叮东说话时点「点我说话」，叮东马上住口再开始听", p));

                // 5. 没听清
                p = new List<string>();
                sim.peak = 0f;
                int spoken1 = voice != null ? voice.SpokenCount + voice.SilentCount : 0;
                bodies0 = server.QaBodies().Count;
                view.voiceButton.onClick.Invoke();
                yield return TourEditorRegression.Seconds(0.8);
                view.voiceButton.onClick.Invoke();
                yield return TourEditorRegression.Seconds(0.5);
                if (server.QaBodies().Count != bodies0) p.Add("没听清时不该发送");
                if (view.stateTitle == null || view.stateTitle.text != "没听清") p.Add("气泡标题：" + (view.stateTitle != null ? view.stateTitle.text : "null"));
                if (voice != null && voice.SpokenCount + voice.SilentCount <= spoken1) p.Add("叮东没有说「" + ChatModeView.NoSpeechLine + "」");
                sim.peak = 0.5f;
                report.Add(Line(p.Count == 0, "对话：没说话就点「说完了」→ 不发送，气泡「没听清」，叮东说「我没听清，再说一次吧」", p));

                // 8. 大字号 + 100 字：每页都放得下
                p = new List<string>();
                TourSettings.LargeText = true;
                server.QaMode = "ok_long";
                sim.text = "说长一点";
                view.voiceButton.onClick.Invoke();
                yield return TourEditorRegression.Seconds(0.8);
                view.voiceButton.onClick.Invoke();
                for (var w = Stopwatch.StartNew(); Waiting(() => qa.State == QAPanelController.QaState.Answered && view.Mode == QAPanelView.ModeAnswered, w, 6000);) yield return TourEditorRegression.Frames(1);
                yield return TourEditorRegression.Frames(4);
                if (view.PageCount < 1) p.Add("没有分页");
                foreach (var page in view.Pages) if (!view.Fits(page)) p.Add("有一页放不下：" + page.Length + " 字");
                if (view.PageCount > 1 && (!view.nextButton.gameObject.activeSelf || !ApplyChatMode.InsideBubble((RectTransform)view.nextButton.transform))) p.Add("翻页按钮不在气泡里");
                var body = view.answerBody.rectTransform;
                var src = view.sourceLine.rectTransform;
                if (view.sourceLine.gameObject.activeSelf && ApplyChatMode.Overlaps(body, src)) p.Add("来源行压到正文");
                if (speech != null) speech.Stop("test");
                TourSettings.LargeText = largeText;
                server.QaMode = "ok";
                report.Add(Line(p.Count == 0, "对话：设置「大字号」+ 100 字回答，分 " + view.PageCount + " 页，每页放得下，翻页在气泡内，来源行不压正文", p));

                // 10. 失败
                p = new List<string>();
                server.QaMode = "http500";
                TourEditorRegression.BeginExpectedErrors("[QA]");
                sim.text = "失败测试";
                view.voiceButton.onClick.Invoke();
                yield return TourEditorRegression.Seconds(0.8);
                view.voiceButton.onClick.Invoke();
                for (var w = Stopwatch.StartNew(); Waiting(() => qa.State == QAPanelController.QaState.Failed, w, 6000);) yield return TourEditorRegression.Frames(1);
                yield return TourEditorRegression.Frames(4);
                if (view.stateTitle == null || view.stateTitle.text != "哎呀，我刚才走神了") p.Add("失败标题：" + (view.stateTitle != null ? view.stateTitle.text : "null"));
                var retryLabel = view.retryButton != null ? view.retryButton.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault() : null;
                if (view.retryButton == null || !view.retryButton.gameObject.activeSelf || retryLabel == null || retryLabel.text != "再试一次") p.Add("「再试一次」按钮");
                // 失败时（没有会话：带补充说明，最高的情形）图标、标题、说明、补充说明、「再试一次」都在气泡里、互不重叠；「再试一次」只有文字（草稿 1）
                var stack = new List<RectTransform>();
                if (view.stateIcon != null && view.stateIcon.gameObject.activeSelf) stack.Add(view.stateIcon.rectTransform);
                foreach (var t in new[] { view.stateTitle, view.stateMessage, view.stateDetail })
                    if (t != null && t.gameObject.activeSelf && !string.IsNullOrEmpty(t.text)) stack.Add(t.rectTransform);
                if (view.retryButton != null) stack.Add((RectTransform)view.retryButton.transform);
                if (view.stateDetail == null || string.IsNullOrEmpty(view.stateDetail.text)) p.Add("没有会话时失败应带补充说明（前置条件）");
                foreach (var r in stack) if (!ApplyChatMode.InsideBubble(r)) p.Add(r.name + " 超出气泡");
                for (int i = 0; i < stack.Count; i++)
                    for (int j = i + 1; j < stack.Count; j++)
                        if (ApplyChatMode.Overlaps(stack[i], stack[j])) p.Add(stack[i].name + " 与 " + stack[j].name + " 重叠");
                var retryIcon = view.retryButton != null ? view.retryButton.transform.Find("Icon") : null;
                if (retryIcon != null && retryIcon.gameObject.activeSelf) p.Add("「再试一次」不该有图标（会压到文字）");
                server.QaMode = "ok";
                int bodies1 = server.QaBodies().Count;
                view.retryButton.onClick.Invoke();
                for (var w = Stopwatch.StartNew(); Waiting(() => qa.State == QAPanelController.QaState.Answered, w, 6000);) yield return TourEditorRegression.Frames(1);
                if (server.QaBodies().Count != bodies1 + 1 || qa.State != QAPanelController.QaState.Answered) p.Add("「再试一次」没有重新发送");
                int errors = TourEditorRegression.EndExpectedErrors();
                if (errors != 1) p.Add("[QA] Error " + errors + " 条（应为 1）");
                if (speech != null) speech.Stop("test");
                report.Add(Line(p.Count == 0, "对话：失败时气泡是叮东的口吻 +「再试一次」（只有文字），带补充说明时也都在气泡里、互不重叠，点了重新发送", p));

                // 6. 识别中结束对话：结果回来也不发送；叮东正在说的话也收回（终审）
                p = new List<string>();
                bodies0 = server.QaBodies().Count;
                sim.text = "结束后才识别出来";
                view.voiceButton.onClick.Invoke();
                yield return TourEditorRegression.Seconds(0.8);
                view.voiceButton.onClick.Invoke();
                if (voice != null) { voice.Source.clip = testClip; voice.Source.Play(); }
                manager.CloseCurrent(); // 「结束对话」
                yield return TourEditorRegression.Seconds(0.6);
                if (server.QaBodies().Count != bodies0) p.Add("结束对话后还发送了");
                if (chat.VisitorQuestion.Length > 0) p.Add("游客气泡没清空");
                if (voice != null && voice.Speaking) p.Add("结束对话后叮东还在说话");
                if (voice != null) voice.Source.clip = null;
                UnityEngine.Object.Destroy(testClip);
                report.Add(Line(p.Count == 0, "对话：说完马上点「结束对话」，识别结果回来后不发送、游客气泡清空，叮东不再说话", p));

                // 9. 退出后恢复
                p = new List<string>();
                if (chat.Active) p.Add("还在对话");
                for (var w = Stopwatch.StartNew(); Waiting(() => !pr.InChat, w, 4000);) yield return TourEditorRegression.Frames(1);
                if (pr.InChat) p.Add("叮东没有走回去：" + pr.Chat);
                if (NavMenu.Instance != null && NavMenu.Instance.Hidden) p.Add("菜单没有恢复");
                if (statusGroup != null && statusGroup.alpha < 0.99f) p.Add("状态条没有恢复");
                if (LandmarkTitleCard.SuppressedByChat) p.Add("标题牌没有恢复");
                report.Add(Line(p.Count == 0, "对话：结束对话后叮东挥手走回，菜单、状态条、标题牌恢复", p));

                // 9b. 走进途中离开地点
                p = new List<string>();
                manager.OnNavClicked(PanelManager.QaId);
                yield return TourEditorRegression.Seconds(0.5);
                TourTargetSimulator.SetStatus(door, Vuforia.Status.NO_POSE, 0.5f, 0.283f);
                if (LandmarkSelector.Instance != null) LandmarkSelector.Instance.Clear();
                if (RegionController.Instance != null) RegionController.Instance.Leave("test_leave");
                manager.CloseCurrentFor("leave");
                for (var w = Stopwatch.StartNew(); Waiting(() => !pr.InChat, w, 5000);) yield return TourEditorRegression.Frames(1);
                if (chat.Active || pr.InChat) p.Add("离开后对话没结束：" + chat.Active + " " + pr.Chat);
                if (NavMenu.Instance != null && NavMenu.Instance.Hidden) p.Add("菜单没有恢复");
                report.Add(Line(p.Count == 0, "对话：叮东走过来途中离开地点，对话结束、界面恢复", p));

                // 7. 语音不可用：打字提问
                p = new List<string>();
                QAVoiceAvailability.Simulated = false;
                LandmarkSelector.Instance.Select("seu_mei_01");
                yield return TourEditorRegression.Frames(3);
                manager.OnNavClicked(PanelManager.QaId);
                for (var w = Stopwatch.StartNew(); Waiting(() => chat.Ready, w, 4000);) yield return TourEditorRegression.Frames(1);
                yield return TourEditorRegression.Frames(3);
                if (view.voiceButton.gameObject.activeSelf) p.Add("语音不可用时语音按钮应隐藏");
                if (!chat.typeButton.gameObject.activeSelf) p.Add("应显示「打字提问」");
                bodies0 = server.QaBodies().Count;
                chat.typeButton.onClick.Invoke();
                yield return TourEditorRegression.Frames(2);
                if (!view.questionInput.gameObject.activeSelf || !chat.Typing) p.Add("点「打字提问」应弹出输入框");
                view.questionInput.text = "梅庵有多大";
                view.questionInput.onSubmit.Invoke(view.questionInput.text);
                for (var w = Stopwatch.StartNew(); Waiting(() => qa.State == QAPanelController.QaState.Answered, w, 6000);) yield return TourEditorRegression.Frames(1);
                if (server.QaBodies().Count != bodies0 + 1 || chat.VisitorQuestion != "梅庵有多大") p.Add("打字的问题没有发出：" + chat.VisitorQuestion);
                if (view.questionInput.gameObject.activeSelf) p.Add("发出后输入框应收起");
                if (speech != null) speech.Stop("test");
                manager.CloseCurrent();
                QAVoiceAvailability.Simulated = simAvailable;
                QAVoiceAvailability.Refresh();
                for (var w = Stopwatch.StartNew(); Waiting(() => !pr.InChat, w, 4000);) yield return TourEditorRegression.Frames(1);
                report.Add(Line(p.Count == 0, "对话：语音不可用时只有「打字提问」，输完自动发送、输入框收起", p));

                // 11. 普通导览、没选地标：叮东也能来，能问能答
                p = new List<string>();
                LandmarkSelector.Instance.Clear();
                yield return TourEditorRegression.Frames(3);
                manager.OnNavClicked(PanelManager.QaId);
                for (var w = Stopwatch.StartNew(); Waiting(() => chat.Ready, w, 4000);) yield return TourEditorRegression.Frames(1);
                if (!chat.Ready) p.Add("没有地点时叮东没有到位：" + pr.Chat);
                sim.text = "学校有多少年历史";
                view.voiceButton.onClick.Invoke();
                yield return TourEditorRegression.Seconds(0.8);
                view.voiceButton.onClick.Invoke();
                for (var w = Stopwatch.StartNew(); Waiting(() => qa.State == QAPanelController.QaState.Answered, w, 6000);) yield return TourEditorRegression.Frames(1);
                if (qa.State != QAPanelController.QaState.Answered) p.Add("没有地点时没有回答：" + qa.State);
                if (speech != null) speech.Stop("test");
                manager.CloseCurrent();
                for (var w = Stopwatch.StartNew(); Waiting(() => !pr.InChat, w, 4000);) yield return TourEditorRegression.Frames(1);
                report.Add(Line(p.Count == 0, "对话：没有会话、没选地标时也能进入对话（叮东从旁边过来），能问能答", p));
            }
            finally
            {
                TourEditorRegression.EndExpectedErrors();
                sim.text = simText; sim.peak = simPeak;
                QAVoiceAvailability.Simulated = simAvailable;
                QAVoiceAvailability.Refresh();
                TourSettings.LargeText = largeText;
                if (manager.CurrentId.Length > 0) manager.CloseCurrent();
                server.Dispose();
                QAServerConfig.PathOverride = null;
                QAServerConfig.Apply(true);
                qa.useMockResponse = mock;
                foreach (var o in TourTargetSimulator.EnabledObservers()) TourTargetSimulator.SetStatus(o, Vuforia.Status.NO_POSE, 0.5f, 0.283f);
                if (LandmarkSelector.Instance != null) LandmarkSelector.Instance.Clear();
                ResearchTestKit.ResetAll();
            }
            for (int i = 0; i < 300 && pr.InChat; i++) yield return TourEditorRegression.Frames(1);
        }

        static IEnumerator RunChatPractice(List<string> report)
        {
            // 练习点（没有叮东站位的地点）：从左侧走进、能问能答、结束后走出
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var chat = QuestionRoot().GetComponent<ChatModeView>();
            var pr = AvatarPresenter.Instance;
            var manager = PanelManager.Instance;
            bool mock = qa.useMockResponse;
            qa.useMockResponse = false;
            var server = new TourABCChecks.FakeRagflowServer();
            var p = new List<string>();
            try
            {
                WriteConfig(FakeQaConfig(server, ",\n  \"timeoutSeconds\": 10,\n  \"retryCount\": 0"));
                ResearchTestKit.StartQaPractice("P002"); // B 组详情资料卡（2026-10-28）：B 组练习已没有问答，改用「C 组 + 不开提问支持」
                yield return TourEditorRegression.Seconds(0.6);
                if (manager.CurrentId.Length > 0) manager.CloseCurrent(); // 关掉新手引导后自动进入练习点
                yield return TourEditorRegression.Seconds(0.8);
                if (RegionController.Instance == null || RegionController.Instance.CurrentPlaceId.Length == 0) p.Add("没有进入练习点");
                bool wasShown = pr.Shown;
                manager.OnNavClicked(PanelManager.QaId);
                yield return TourEditorRegression.Frames(3);
                if (!chat.Active) p.Add("练习点没有进入对话");
                if (!wasShown && pr.LastAzimuth > -pr.maxAzimuthDegrees) p.Add("练习点叮东应从左侧画面外走进：" + pr.LastAzimuth);
                for (var w = Stopwatch.StartNew(); Waiting(() => chat.Ready, w, 4000);) yield return TourEditorRegression.Frames(1);
                if (!chat.Ready) p.Add("没有到位");
                qa.questionInput.text = "练习问题";
                qa.SendQuestion();
                for (var w = Stopwatch.StartNew(); Waiting(() => qa.State == QAPanelController.QaState.Answered, w, 6000);) yield return TourEditorRegression.Frames(1);
                if (qa.State != QAPanelController.QaState.Answered) p.Add("练习点没有回答：" + qa.State);
                manager.CloseCurrent();
                for (var w = Stopwatch.StartNew(); Waiting(() => !pr.InChat, w, 4000);) yield return TourEditorRegression.Frames(1);
                if (pr.InChat || (!wasShown && pr.Shown && !AvatarPresenter.GreetPanelShowing())) p.Add("结束后叮东应走出去：" + pr.Chat + " Shown=" + pr.Shown);
            }
            finally
            {
                if (manager.CurrentId.Length > 0) manager.CloseCurrent();
                if (ResearchSession.Current != null) ResearchFlow.Instance.EndSession("test");
                server.Dispose();
                QAServerConfig.PathOverride = null;
                QAServerConfig.Apply(true);
                qa.useMockResponse = mock;
                ResearchTestKit.ResetAll();
            }
            report.Add(Line(p.Count == 0, "对话：练习点也是对话模式（叮东原来不在画面里就从左侧走进），能问能答，结束后走出", p));
            for (int i = 0; i < 300 && pr.InChat; i++) yield return TourEditorRegression.Frames(1);
        }
    }
}
#endif
