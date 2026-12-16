#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// D2 追加（2026-10-10，用户确认）：问答面板「语音输入」（QALocalVoiceInput，头显本地离线识别）的回归检查。
    /// 编辑器里没有识别库，用 QALocalVoiceInput.Simulation 模拟麦克风（正弦波）和识别结果；
    /// 按钮都通过 onClick.Invoke() 点（走场景里的持久化监听，和用户点击相同）。
    /// 覆盖：接线；语音输入 → 正在听（按钮变「结束说话」金色、发送 / 输入框不可点、秒数和音量）→ 结束说话 → 文字填进输入框 →
    /// 点「发送」后问题原样传到问答后端（mock 回答里带着问题）；没听清（太小声、太短、没识别出字）不动输入框；
    /// 没有麦克风权限；识别出错；关闭面板 / 打开服务器信息时取消；录满自动结束；识别结果整理。
    /// </summary>
    static class TourVoiceInputChecks
    {
        const string Spoken = "大礼堂是什么时候建的";

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("D2 问答语音输入（头显本地识别）", Run);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "D2 语音输入 " + title, problems);
        }

        static IEnumerator Run(List<string> report)
        {
            var manager = PanelManager.Instance;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            var voice = view != null ? view.voiceInput : null;
            if (manager == null || qa == null || view == null || voice == null || QALocalVoiceInput.Simulation == null)
            {
                report.Add(Line(false, "准备", new[] { "缺少 PanelManager / QAPanelController / QAPanelView / QALocalVoiceInput，或不是编辑器模拟" }));
                yield break;
            }

            var sim = QALocalVoiceInput.Simulation;
            bool savedMock = qa.useMockResponse;
            var savedProtocol = qa.protocol;
            var savedOutcome = qa.mockOutcome;
            bool? savedAvailable = QAVoiceAvailability.Simulated;
            float savedMax = voice.maxSeconds;
            try
            {
                qa.useMockResponse = true;
                qa.mockOutcome = QAPanelController.MockOutcome.Success;
                qa.protocol = QAPanelController.QaProtocol.Ragflow; // 没识别地标也能提问
                QAVoiceAvailability.Simulated = true;
                Reset(sim);
                // 回答朗读（2026-10-12）：各检查的执行顺序取决于注册顺序，加了新的检查类后会变（同任务 11 里任务 13 的说明）。排在前面的检查提过问时
                // QAPanelController 会停在回答 / 失败状态（它没有回到 Idle 的公开方法），下面要求打开面板时是空闲页：用反射复位为 Idle（只在回归里用）。
                if (qa.State != QAPanelController.QaState.Idle)
                    typeof(QAPanelController).GetMethod("SetState", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(qa, new object[] { QAPanelController.QaState.Idle });

                // ---- 接线
                var problems = new List<string>();
                var click = view.voiceButton.onClick;
                if (click.GetPersistentEventCount() != 1 || click.GetPersistentTarget(0) != voice || click.GetPersistentMethodName(0) != "OnVoiceButtonClicked")
                    problems.Add("「语音输入」按钮应只调用 QALocalVoiceInput.OnVoiceButtonClicked，实际 " + click.GetPersistentEventCount() + " 个："
                        + (click.GetPersistentEventCount() > 0 ? click.GetPersistentTarget(0) + "." + click.GetPersistentMethodName(0) : ""));
                if (voice.questionInput != view.questionInput) problems.Add("QALocalVoiceInput.questionInput 没有指向问答输入框");
                if (voice.gameObject != view.gameObject) problems.Add("QALocalVoiceInput 应挂在问答面板上（面板关闭时自动取消录音）");
                if (qa.questionInput != view.questionInput) problems.Add("QAPanelController 读的输入框和语音填的不是同一个");
                report.Add(Line(problems.Count == 0, "接线：按钮 → QALocalVoiceInput（不再调用 VoiceInputToQA），识别结果填进 QAPanelController 读的输入框", problems));

                // ---- 打开面板：空闲
                manager.OnNavClicked(PanelManager.QaId);
                yield return TourEditorRegression.Seconds(0.4);
                foreach (var step in WaitFor(() => ChatModeView.Instance == null || ChatModeView.Instance.Ready, 4)) yield return step; // 叮东对话问答：叮东走到位前语音按钮不可点
                qa.questionInput.text = "";
                yield return TourEditorRegression.Frames(2);
                problems = new List<string>();
                if (!manager.IsOpen(PanelManager.QaId)) problems.Add("问答面板没有打开");
                if (!view.voiceButton.gameObject.activeInHierarchy || !view.voiceButton.interactable) problems.Add("「语音输入」没有显示或不可点");
                if (Label(view) != QAPanelView.VoiceLabel) problems.Add("按钮文字 " + Label(view));
                if (voice.State != QALocalVoiceInput.VoiceState.Idle || view.Mode != QAPanelView.ModeIdle) problems.Add("打开后应空闲：" + voice.State + " / " + view.Mode);
                report.Add(Line(problems.Count == 0, "打开问答面板：显示「语音输入」，卡片是空闲页", problems));

                // ---- 正在听
                problems = new List<string>();
                int starts = voice.StartCount;
                view.voiceButton.onClick.Invoke();
                if (voice.State != QALocalVoiceInput.VoiceState.Starting) problems.Add("点了没有进入「正在打开麦克风」，实际 " + voice.State);
                foreach (var step in WaitFor(() => voice.State == QALocalVoiceInput.VoiceState.Listening, 2)) yield return step;
                if (voice.State != QALocalVoiceInput.VoiceState.Listening) problems.Add("没有进入正在听，实际 " + voice.State);
                if (voice.StartCount != starts + 1) problems.Add("开始次数 " + (voice.StartCount - starts));
                if (Label(view) != QAPanelView.VoiceStopLabel) problems.Add("按钮文字 " + Label(view) + "，应为「结束说话」");
                if (!view.VoiceButtonHighlighted) problems.Add("录音时按钮没有变金色");
                if (!view.voiceButton.interactable) problems.Add("录音时「结束说话」不可点");
                if (view.questionInput.interactable) problems.Add("录音时输入框应不可点（不弹键盘）");
                if (view.Mode != QAPanelView.ModeVoice || !view.stateTitle.text.StartsWith("正在听")) problems.Add("卡片 " + view.Mode + "「" + view.stateTitle.text + "」");
                if (!view.thinkingDots.gameObject.activeInHierarchy) problems.Add("没有显示随音量起伏的圆点");
                yield return TourEditorRegression.Seconds(1.3);
                if (!view.stateDetail.text.Contains("已录 1 秒")) problems.Add("已录秒数没有更新：" + view.stateDetail.text);
                if (voice.Level <= 0.05f) problems.Add("音量没有变化：" + voice.Level);
                report.Add(Line(problems.Count == 0, "点「点我说话」：正在听，按钮变金色「说完了」，输入框暂停，显示已录秒数，圆点随音量起伏", problems));
                foreach (var step in Shot("D2_语音输入_正在听")) yield return step;

                // ---- 说完了 → 识别后自动发送（叮东对话问答 2026-10-25：不再停在「已识别」等「发送」）
                problems = new List<string>();
                view.voiceButton.onClick.Invoke();
                if (voice.State != QALocalVoiceInput.VoiceState.Recognizing) problems.Add("点「说完了」后没有进入识别中，实际 " + voice.State);
                foreach (var step in WaitFor(() => qa.State == QAPanelController.QaState.Answered, 4)) yield return step;
                if (qa.questionInput.text != Spoken) problems.Add("输入框「" + qa.questionInput.text + "」，应为「" + Spoken + "」");
                if (qa.LastQuestion != Spoken) problems.Add("后端收到的问题「" + qa.LastQuestion + "」");
                if (voice.State != QALocalVoiceInput.VoiceState.Idle) problems.Add("发送后语音卡片没有让位，" + voice.State);
                if (Label(view) != QAPanelView.VoiceLabel || view.VoiceButtonHighlighted) problems.Add("按钮没有恢复「点我说话」：" + Label(view) + " 金色=" + view.VoiceButtonHighlighted);
                if (qa.State != QAPanelController.QaState.Answered || view.Mode != QAPanelView.ModeAnswered) problems.Add("没有显示回答：" + qa.State + " / " + view.Mode);
                else if (!string.Join("", view.Pages).Contains(Spoken)) problems.Add("mock 回答里没有带回问题：" + view.answerBody.text);
                if (ChatModeView.Instance != null && ChatModeView.Instance.VisitorQuestion != Spoken) problems.Add("游客气泡「" + ChatModeView.Instance.VisitorQuestion + "」");
                if (voice.LastSeconds < 1f) problems.Add("录音时长 " + voice.LastSeconds);
                report.Add(Line(problems.Count == 0, "点「说完了」：识别出的文字直接发给问答后端（游客气泡显示这句，mock 回答里带回「" + Spoken + "」）", problems));
                foreach (var step in Shot("D2_语音输入_已发送")) yield return step;

                // ---- 没听清：太小声 / 太短 / 没识别出字，输入框不动
                problems = new List<string>();
                qa.questionInput.text = "原来的问题";
                sim.peak = 0.005f;
                foreach (var step in Speak(view, voice, 0.8)) yield return step;
                if (voice.State != QALocalVoiceInput.VoiceState.NoSpeech) problems.Add("太小声：" + voice.State);
                sim.peak = 0.5f;
                foreach (var step in Speak(view, voice, 0.1)) yield return step;
                if (voice.State != QALocalVoiceInput.VoiceState.NoSpeech) problems.Add("太短：" + voice.State);
                sim.text = "";
                foreach (var step in Speak(view, voice, 0.8)) yield return step;
                if (voice.State != QALocalVoiceInput.VoiceState.NoSpeech) problems.Add("没识别出字：" + voice.State);
                if (qa.questionInput.text != "原来的问题") problems.Add("没听清时输入框被改成「" + qa.questionInput.text + "」");
                if (view.stateTitle.text != "没听清" || !view.voiceButton.interactable || Label(view) != QAPanelView.VoiceLabel) problems.Add("卡片「" + view.stateTitle.text + "」按钮「" + Label(view) + "」");
                report.Add(Line(problems.Count == 0, "没听清（太小声、短于 0.5 秒、没识别出字）：提示「没听清」，输入框原有文字不动，可以重说", problems));
                foreach (var step in Shot("D2_语音输入_没听清")) yield return step;
                sim.text = Spoken;

                // ---- 没有麦克风权限 / 识别出错
                problems = new List<string>();
                sim.permissionDenied = true;
                view.voiceButton.onClick.Invoke();
                foreach (var step in WaitFor(() => !voice.Busy, 2)) yield return step;
                if (voice.State != QALocalVoiceInput.VoiceState.PermissionDenied || view.stateTitle.text != "需要麦克风权限") problems.Add("拒绝权限：" + voice.State + "「" + view.stateTitle.text + "」");
                sim.permissionDenied = false;
                sim.engineFails = true;
                foreach (var step in Speak(view, voice, 0.8)) yield return step;
                if (voice.State != QALocalVoiceInput.VoiceState.Failed || view.stateTitle.text != "语音输入出错了") problems.Add("识别出错：" + voice.State + "「" + view.stateTitle.text + "」");
                sim.engineFails = false;
                if (!view.voiceButton.interactable) problems.Add("出错后按钮没有恢复");
                report.Add(Line(problems.Count == 0, "没有麦克风权限时说明去哪里打开；识别出错时提示再点一次；按钮恢复可点", problems));

                // ---- 取消：关闭面板、打开服务器信息
                problems = new List<string>();
                view.voiceButton.onClick.Invoke();
                foreach (var step in WaitFor(() => voice.State == QALocalVoiceInput.VoiceState.Listening, 2)) yield return step;
                manager.CloseCurrent();
                yield return TourEditorRegression.Seconds(0.4);
                if (voice.State != QALocalVoiceInput.VoiceState.Idle) problems.Add("关闭面板后仍在 " + voice.State);
                manager.OnNavClicked(PanelManager.QaId);
                yield return TourEditorRegression.Seconds(0.4);
                foreach (var step in WaitFor(() => ChatModeView.Instance == null || ChatModeView.Instance.Ready, 4)) yield return step;
                if (view.Mode == QAPanelView.ModeVoice || Label(view) != QAPanelView.VoiceLabel || view.VoiceButtonHighlighted) problems.Add("重新打开后 " + view.Mode + " 按钮「" + Label(view) + "」");
                report.Add(Line(problems.Count == 0, "录音中结束对话：录音停止并丢弃，重新打开是正常的空闲页（叮东对话问答起对话里没有「服务器」）", problems));

                // ---- 录满自动结束
                problems = new List<string>();
                qa.questionInput.text = "";
                voice.maxSeconds = 1.2f;
                view.voiceButton.onClick.Invoke();
                foreach (var step in WaitFor(() => qa.State == QAPanelController.QaState.Answered && qa.questionInput.text == Spoken && voice.State == QALocalVoiceInput.VoiceState.Idle, 5)) yield return step; // 上一轮的 LastQuestion 也是这句：等输入框重新填上、录音结束
                if (qa.LastQuestion != Spoken || qa.questionInput.text != Spoken) problems.Add("录满没有自动结束、识别并发送：" + voice.State + "「" + qa.questionInput.text + "」后端「" + qa.LastQuestion + "」");
                if (voice.LastSeconds > 1.6f) problems.Add("录了 " + voice.LastSeconds + " 秒");
                voice.maxSeconds = savedMax;
                report.Add(Line(problems.Count == 0, "录满最长时间自动结束、识别并发送（检查时临时设为 1.2 秒，场景里是 " + savedMax + " 秒）", problems));

                // ---- 识别结果整理
                problems = new List<string>();
                var font = view.questionInput.textComponent.font;
                string cleaned = QALocalVoiceInput.Clean("  yesterday   was 星期一\t明天 ", font);
                if (cleaned != "yesterday was 星期一 明天") problems.Add("空白：「" + cleaned + "」");
                cleaned = QALocalVoiceInput.Clean("大礼堂\U0001F600在哪", font);
                if (cleaned != "大礼堂在哪") problems.Add("emoji：「" + cleaned + "」");
                if (QALocalVoiceInput.Clean(null, font) != "" || QALocalVoiceInput.Clean("   ", font) != "") problems.Add("空串");
                report.Add(Line(problems.Count == 0, "识别结果整理：去掉首尾空白、合并空白、去掉字体里没有的字", problems));
            }
            finally
            {
                Reset(sim);
                voice.maxSeconds = savedMax;
                voice.Cancel();
                qa.useMockResponse = savedMock;
                qa.protocol = savedProtocol;
                qa.mockOutcome = savedOutcome;
                if (qa.questionInput != null) qa.questionInput.text = "";
                QAVoiceAvailability.Simulated = savedAvailable;
                QAVoiceAvailability.Refresh();
                if (manager.IsOpen(PanelManager.QaId)) manager.CloseCurrent();
            }
            yield return TourEditorRegression.Seconds(0.4);
        }

        static void Reset(QALocalVoiceInput.SimulatedInput sim)
        {
            sim.text = Spoken;
            sim.peak = 0.5f;
            sim.permissionDenied = false;
            sim.engineFails = false;
        }

        /// <summary>点「语音输入」，说 seconds 秒，点「结束说话」，等结果。</summary>
        static IEnumerable<object> Speak(QAPanelView view, QALocalVoiceInput voice, double seconds)
        {
            view.voiceButton.onClick.Invoke();
            foreach (var step in WaitFor(() => voice.State == QALocalVoiceInput.VoiceState.Listening, 2)) yield return step;
            yield return TourEditorRegression.Seconds(seconds);
            view.voiceButton.onClick.Invoke();
            foreach (var step in WaitFor(() => !voice.Busy, 2)) yield return step;
        }

        static string Label(QAPanelView view)
        {
            var label = view.voiceButton.GetComponentInChildren<TMP_Text>(true);
            return label != null ? label.text : "";
        }

        static IEnumerable<object> WaitFor(Func<bool> condition, double timeout)
        {
            double until = EditorApplication.timeSinceStartup + timeout;
            while (!condition() && EditorApplication.timeSinceStartup < until) yield return TourEditorRegression.Frames(1);
            yield return TourEditorRegression.Frames(2); // 让 QAPanelView 在 LateUpdate 里画好
        }

        static IEnumerable<object> Shot(string name)
        {
            if (TourEditorRegression.CurrentShotDir == null) yield break;
            yield return TourEditorRegression.Seconds(0.25);
            TourEditorRegression.PanelShot(name);
        }
    }
}
#endif
