#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SRTP.Tour.Dev;
using SRTP.Tour.UI;
using UnityEditor;
using UnityEngine;
using Vuforia;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 D1（2026-10-10）真机测试发现的问题的回归检查：
    /// - 标题牌重影：以前每个看得见的目标（TRACKED 或 EXTENDED_TRACKED）各显示一块标题牌。切换目标时旧目标还要在
    ///   EXTENDED_TRACKED 停约 3 s；同一栋楼的两张相似照片（hall11 / hall22、mei11 / mei22）会被同时识别（hall22、mei22
    ///   没写宽度时按 1 m 算，位置在约 1.8 m 外）。头显里几块标题牌叠在一起。
    ///   现在只显示数字人所在目标（AvatarPresenter.Current）的那一块，其余立即隐藏。
    /// </summary>
    static class TourD1Checks
    {
        const float Distance = 0.5f, Width = 0.283f;

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("D1 同一时间只显示一块标题牌", Run);
            TourEditorRegression.RegisterRoutine("D1 当前地点跟随看得见的目标", RunFocus);
            TourEditorRegression.RegisterRoutine("D1 字幕气泡、识别反馈与全校问答", RunExtras);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "D1 " + title, problems);
        }

        static IEnumerator Run(List<string> report)
        {
            var presenter = AvatarPresenter.Instance;
            var progress = TourProgress.Instance;
            var observers = TourTargetSimulator.EnabledObservers();
            Func<string, ObserverBehaviour> find = n => observers.FirstOrDefault(o => o.TargetName == n);
            var door = find("door8");
            var qian = find("qian2");
            var hall = find("hall11");
            var hallTwin = find("hall22");
            if (presenter == null || progress == null || door == null || qian == null || hall == null || hallTwin == null)
            {
                report.Add(Line(false, "标题牌只显示一块", new[] { "缺少 AvatarPresenter / TourProgress / door8 / qian2 / hall11 / hall22" }));
                yield break;
            }
            var used = new[] { door, qian, hall, hallTwin };

            // 识别累计 5 s 会点亮地标：先保存进度，结束时原样还原（任务 9 的做法）。
            bool suppressed = TourProgress.SuppressPopups;
            TourProgress.SuppressPopups = true;
            string snapshot = JsonUtility.ToJson(progress.Data);
            foreach (var o in used) TourTargetSimulator.SetStatus(o, Status.NO_POSE, Distance, Width);
            yield return TourEditorRegression.Frames(2);

            try
            {
                // 1. 切换目标：door8 → qian2，door8 先进 EXTENDED_TRACKED（真机上约 3 s 后才 NO_POSE）。
                var switching = new List<string>();
                TourTargetSimulator.SetStatus(door, Status.TRACKED, Distance, Width);
                yield return TourEditorRegression.Seconds(0.4);
                Expect(switching, "只识别 door8", door, presenter);
                TourTargetSimulator.SetStatus(door, Status.EXTENDED_TRACKED, Distance, Width);
                TourTargetSimulator.SetStatus(qian, Status.TRACKED, Distance, Width);
                yield return TourEditorRegression.Frames(1);
                var doorCard = Card(door);
                if (doorCard == null) switching.Add("door8 没有标题牌");
                else if (doorCard.Alpha > 0f) switching.Add("换到 qian2 的下一帧，door8（EXTENDED_TRACKED）的标题牌透明度还是 " + doorCard.Alpha.ToString("0.00"));
                yield return TourEditorRegression.Seconds(0.4);
                Expect(switching, "door8 EXTENDED_TRACKED、qian2 TRACKED", qian, presenter);
                report.Add(Line(switching.Count == 0, "切换目标：旧目标还在 EXTENDED_TRACKED 时，它的标题牌立即隐藏，只显示新目标的（数字人也在新目标）", switching));
                foreach (var o in used) TourTargetSimulator.SetStatus(o, Status.NO_POSE, Distance, Width);
                yield return TourEditorRegression.Frames(2);

                // 2. 同一地标的两张相似照片同时识别：hall22（没写宽度，按 1 m 算在约 1.8 m 外）先、hall11 后，和 10-10 的真机日志一样。
                var twins = new List<string>();
                TourTargetSimulator.SetStatus(hallTwin, Status.TRACKED, 1.8f, 1f);
                TourTargetSimulator.SetStatus(hall, Status.TRACKED, Distance, Width);
                yield return TourEditorRegression.Seconds(0.4);
                Expect(twins, "hall22、hall11 同时 TRACKED", hall, presenter);
                // 3. 数字人所在的目标丢失、另一个还看得见：数字人换过去，标题牌跟着换。
                TourTargetSimulator.SetStatus(hall, Status.NO_POSE, Distance, Width);
                yield return TourEditorRegression.Seconds(0.4);
                Expect(twins, "hall11 丢失、hall22 仍 TRACKED", hallTwin, presenter);
                // 4. 全部丢失：一块都不显示。
                TourTargetSimulator.SetStatus(hallTwin, Status.NO_POSE, 1.8f, 1f);
                yield return TourEditorRegression.Frames(2);
                var left = Shown();
                if (left.Count > 0) twins.Add("全部丢失后还显示 " + left.Count + " 块：" + string.Join("、", left.Select(Owner).ToArray()));
                report.Add(Line(twins.Count == 0, "同一地标的两个目标同时识别（hall22 + hall11）：只显示数字人所在目标的一块标题牌；该目标丢失后换到另一个；全部丢失后不显示", twins));
            }
            finally
            {
                foreach (var o in used) TourTargetSimulator.SetStatus(o, Status.NO_POSE, Distance, Width);
                File.WriteAllText(TourProgress.FilePath, snapshot);
                progress.Load();
                TourProgress.SuppressPopups = suppressed;
                TargetFoundFeedback.ResetCooldowns();
            }
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(JsonUtility.ToJson(progress.Data) == snapshot, "检查结束后还原游览进度"));
        }

        /// <summary>
        /// 当前地点（AppContext）、数字人、标题牌始终指向同一个目标（10-10 v11a 复测日志里发现）：
        /// - 原来只有"从看不见变成看得见"的目标才设置地点：还在 EXTENDED_TRACKED 的目标重新被看到（TRACKED）时不接管，
        ///   屏幕上已经是 qian2，状态条还是上一个地标；
        /// - 当前目标丢失时地点被清空，数字人和标题牌却转到另一个还看得见的目标，状态条显示「未识别」；
        ///   同一栋楼的 hall11 丢失、hall22 还在识别时也是这样（实地会遇到）。
        /// 规则：当前目标不是 TRACKED（只剩 EXTENDED_TRACKED 超过 0.3 s，或已丢失）而别的目标是 TRACKED 时，最近被看到的那个接管；
        /// 同一地标内接管只换归属，不打断讲解；只剩 EXTENDED_TRACKED 的目标不接管。
        /// </summary>
        static IEnumerator RunFocus(List<string> report)
        {
            var presenter = AvatarPresenter.Instance;
            var progress = TourProgress.Instance;
            var context = AppContext.I;
            var narration = NarrationManager.Instance;
            var observers = TourTargetSimulator.EnabledObservers();
            Func<string, ObserverBehaviour> find = n => observers.FirstOrDefault(o => o.TargetName == n);
            var door = find("door8");
            var qian = find("qian2");
            var hall = find("hall11");
            var hallTwin = find("hall22");
            if (presenter == null || progress == null || context == null || narration == null || narration.audioSource == null
                || door == null || qian == null || hall == null || hallTwin == null)
            {
                report.Add(Line(false, "当前地点跟随看得见的目标", new[] { "缺少 AvatarPresenter / TourProgress / AppContext / NarrationManager / door8 / qian2 / hall11 / hall22" }));
                yield break;
            }
            var used = new[] { door, qian, hall, hallTwin };
            bool suppressed = TourProgress.SuppressPopups;
            TourProgress.SuppressPopups = true;
            string snapshot = JsonUtility.ToJson(progress.Data);
            if (PanelManager.Instance != null) PanelManager.Instance.CloseCurrent();
            narration.Stop();
            foreach (var o in used) TourTargetSimulator.SetStatus(o, Status.NO_POSE, Distance, Width);
            yield return TourEditorRegression.Frames(2);

            try
            {
                // 1. 重新看到的目标接管：door8 → qian2（新识别），然后 qian2 只剩 EXTENDED_TRACKED、door8 EXTENDED→TRACKED。
                var reacquire = new List<string>();
                TourTargetSimulator.SetStatus(door, Status.TRACKED, Distance, Width);
                yield return TourEditorRegression.Frames(2);
                TourTargetSimulator.SetStatus(qian, Status.TRACKED, Distance, Width);
                yield return TourEditorRegression.Frames(2);
                Agree(reacquire, "door8 识别中再识别 qian2", context, presenter, qian, "seu_qian_01");
                TourTargetSimulator.SetStatus(door, Status.EXTENDED_TRACKED, Distance, Width);
                TourTargetSimulator.SetStatus(qian, Status.EXTENDED_TRACKED, Distance, Width);
                TourTargetSimulator.SetStatus(door, Status.TRACKED, Distance, Width);
                yield return TourEditorRegression.Seconds(0.7);
                Agree(reacquire, "qian2 只剩 EXTENDED_TRACKED、door8 重新 TRACKED 0.7 s 后", context, presenter, door, "seu_door_01");
                // 当前目标仍是 TRACKED 时，别的目标重新被看到不抢。
                TourTargetSimulator.SetStatus(qian, Status.TRACKED, Distance, Width);
                yield return TourEditorRegression.Seconds(0.7);
                Agree(reacquire, "door8 仍 TRACKED、qian2 也 EXTENDED→TRACKED 0.7 s 后", context, presenter, door, "seu_door_01");
                report.Add(Line(reacquire.Count == 0, "重新看到的目标接管：当前目标只剩 EXTENDED_TRACKED 时，重新 TRACKED 的目标接管地点、数字人和标题牌；当前目标仍是 TRACKED 时不抢", reacquire));

                // 2. 当前目标丢失、另一个地标的目标还在 TRACKED：地点转过去，不清空。
                var lost = new List<string>();
                TourTargetSimulator.SetStatus(door, Status.NO_POSE, Distance, Width);
                yield return TourEditorRegression.Frames(3);
                Agree(lost, "door8 丢失、qian2 仍 TRACKED", context, presenter, qian, "seu_qian_01");
                // 3. 当前目标丢失、另一个只剩 EXTENDED_TRACKED：不接管，地点清空，数字人和标题牌都不显示。
                TourTargetSimulator.SetStatus(door, Status.TRACKED, Distance, Width);
                yield return TourEditorRegression.Frames(2);
                TourTargetSimulator.SetStatus(qian, Status.EXTENDED_TRACKED, Distance, Width);
                TourTargetSimulator.SetStatus(door, Status.NO_POSE, Distance, Width);
                yield return TourEditorRegression.Frames(3);
                if (context.CurrentLocationId != "") lost.Add("door8 丢失、qian2 只剩 EXTENDED_TRACKED：地点是 " + context.CurrentLocationId + "，应清空");
                if (presenter.Shown && !presenter.GreetMode) lost.Add("door8 丢失、qian2 只剩 EXTENDED_TRACKED：数字人还在（" + (presenter.Current != null ? presenter.Current.TargetName : "") + "）");
                if (Shown().Count > 0) lost.Add("door8 丢失、qian2 只剩 EXTENDED_TRACKED：还显示 " + Shown().Count + " 块标题牌");
                report.Add(Line(lost.Count == 0, "当前目标丢失：另一个目标还在 TRACKED 时地点转给它；只剩 EXTENDED_TRACKED 时清空，数字人和标题牌也不显示", lost));
                foreach (var o in used) TourTargetSimulator.SetStatus(o, Status.NO_POSE, Distance, Width);
                yield return TourEditorRegression.Frames(2);

                // 4. 同一地标内接管：讲解播放中 hall11 丢失、hall22 还在识别，地点仍是大礼堂，讲解不中断、不从头开始。
                var twin = new List<string>();
                TourTargetSimulator.SetStatus(hallTwin, Status.TRACKED, 1.8f, 1f);
                TourTargetSimulator.SetStatus(hall, Status.TRACKED, Distance, Width);
                yield return TourEditorRegression.Frames(2);
                narration.Play();
                yield return TourEditorRegression.Seconds(0.6);
                float before = narration.audioSource.time;
                TourTargetSimulator.SetStatus(hall, Status.NO_POSE, Distance, Width);
                yield return TourEditorRegression.Frames(3);
                Agree(twin, "讲解中 hall11 丢失、hall22 仍 TRACKED", context, presenter, hallTwin, "seu_dlt_01");
                yield return TourEditorRegression.Seconds(0.3);
                float after = narration.audioSource.time;
                if (!narration.audioSource.isPlaying || after <= before)
                    twin.Add("讲解被打断：播放中=" + narration.audioSource.isPlaying + "，时间 " + before.ToString("0.00") + " s → " + after.ToString("0.00") + " s");
                narration.Stop();
                report.Add(Line(twin.Count == 0, "同一地标内接管（hall11 → hall22）：地点仍是大礼堂，数字人和标题牌转到 hall22，讲解继续播放（" + before.ToString("0.00") + " → " + after.ToString("0.00") + " s）", twin));
            }
            finally
            {
                narration.Stop();
                foreach (var o in used) TourTargetSimulator.SetStatus(o, Status.NO_POSE, Distance, Width);
                File.WriteAllText(TourProgress.FilePath, snapshot);
                progress.Load();
                TourProgress.SuppressPopups = suppressed;
                TargetFoundFeedback.ResetCooldowns();
            }
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(JsonUtility.ToJson(progress.Data) == snapshot && context.CurrentLocationId == "" && !(presenter.Shown && !presenter.GreetMode), "当前地点检查结束后：地点清空、数字人不在目标上（隐藏或在选择卡旁迎接）、游览进度还原"));
        }

        /// <summary>
        /// 10-10 用户在 v11b 上提出的另外两点和识别反馈：
        /// - 数字人头顶的字幕气泡只在讲解面板打开时显示；离开讲解面板（关闭或切到别的面板）就停止讲解（用户 10-10 晚些时候的决定）；
        /// - 识别反馈的冷却只挡"连续两次同一地标"：A → B → A 时回到 A 照常有特效和提示音；接管另一个地标时也有；
        /// - RAGFlow 接口没有识别到地标时也能提问（助手查全部知识库，含 seu_global），旧接口仍要先对准地标。
        /// </summary>
        static IEnumerator RunExtras(List<string> report)
        {
            var progress = TourProgress.Instance;
            var context = AppContext.I;
            var narration = NarrationManager.Instance;
            var manager = PanelManager.Instance;
            var presenter = AvatarPresenter.Instance;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var observers = TourTargetSimulator.EnabledObservers();
            Func<string, ObserverBehaviour> find = n => observers.FirstOrDefault(o => o.TargetName == n);
            var door = find("door8");
            var qian = find("qian2");
            var hall = find("hall11");
            if (progress == null || context == null || narration == null || manager == null || presenter == null || presenter.bubble == null || qa == null
                || door == null || qian == null || hall == null)
            {
                report.Add(Line(false, "字幕气泡、识别反馈与全校问答", new[] { "缺少 TourProgress / AppContext / NarrationManager / PanelManager / AvatarPresenter（气泡）/ QAPanelController / door8 / qian2 / hall11" }));
                yield break;
            }
            var used = new[] { door, qian, hall };
            var bubble = presenter.bubble;
            bool suppressed = TourProgress.SuppressPopups;
            TourProgress.SuppressPopups = true;
            string snapshot = JsonUtility.ToJson(progress.Data);
            bool savedMock = qa.useMockResponse;
            var savedProtocol = qa.protocol;
            var savedOutcome = qa.mockOutcome;
            bool subtitles = TourSettings.SubtitlesOn;
            TourSettings.SubtitlesOn = true;
            var played = new List<string>();
            Action<TargetFoundFeedback> onPlayed = f => played.Add(f.TargetName);
            manager.CloseCurrent();
            narration.Stop();
            foreach (var o in used) TourTargetSimulator.SetStatus(o, Status.NO_POSE, Distance, Width);
            TargetFoundFeedback.ResetCooldowns();
            TargetFoundFeedback.Played += onPlayed;
            yield return TourEditorRegression.Frames(2);

            try
            {
                // 1. 字幕气泡只在讲解面板打开时显示
                var bubbleProblems = new List<string>();
                TourTargetSimulator.SetStatus(door, Status.TRACKED, Distance, Width);
                yield return TourEditorRegression.Seconds(0.3);
                if (bubble.Visible) bubbleProblems.Add("刚识别、没开讲解时就有气泡");
                manager.OnNavClicked(PanelManager.NarrationId); // 与用户操作相同：打开讲解面板并播放
                yield return TourEditorRegression.Seconds(1.0);
                if (!narration.audioSource.isPlaying) bubbleProblems.Add("讲解没有播放");
                if (!bubble.Visible) bubbleProblems.Add("讲解面板打开、讲解播放中没有气泡");
                manager.CloseCurrent();
                yield return TourEditorRegression.Frames(3);
                if (narration.audioSource.isPlaying || NarrationPlayback.State != NarrationState.Ready) bubbleProblems.Add("关掉讲解面板后讲解没有停止：" + NarrationPlayback.State);
                if (bubble.Visible) bubbleProblems.Add("关掉讲解面板后气泡还在");
                manager.OnNavClicked(PanelManager.QaId);
                yield return TourEditorRegression.Frames(3);
                if (bubble.Visible) bubbleProblems.Add("打开问答面板时气泡出现了");
                manager.CloseCurrent();
                // 叮东对话问答（2026-10-25）：结束对话后叮东先挥手走回原位，回位后才跟着讲解显示气泡
                double back = EditorApplication.timeSinceStartup + 8;
                while (presenter.InChat && EditorApplication.timeSinceStartup < back) yield return TourEditorRegression.Frames(1);
                if (presenter.InChat) bubbleProblems.Add("结束对话 8 s 后叮东还没走回：" + presenter.Chat);
                manager.OnNavClicked(PanelManager.NarrationId);
                yield return TourEditorRegression.Seconds(0.4);
                if (!bubble.Visible) bubbleProblems.Add("重新打开讲解面板后没有气泡");
                manager.CloseCurrent();
                narration.Stop();
                // 「识别后自动讲解」不打开讲解面板：这时开关别的面板不影响讲解
                yield return TourEditorRegression.Frames(2);
                NarrationPlayback.PlayOrResume();
                yield return TourEditorRegression.Seconds(0.6); // 让讲解真正播一会儿：位置还是 0 时暂停，NarrationPlayback 会当作没开始
                // 叮东对话问答（2026-10-25，设计 §5 第 2 条）：和叮东对话时讲解暂停（不清回开头），结束对话后仍是暂停，由「继续讲解」提示条询问
                manager.OnNavClicked(PanelManager.QaId);
                yield return TourEditorRegression.Frames(3);
                if (NarrationPlayback.State != NarrationState.Paused) bubbleProblems.Add("自动讲解时打开问答（对话）讲解应暂停，实际 " + NarrationPlayback.State);
                // 终审：对话里提问也只是暂停（不清回开头），结束对话后出「继续讲解」提示条（没有会话时也一样）
                qa.useMockResponse = true;
                qa.mockOutcome = QAPanelController.MockOutcome.Success;
                qa.questionInput.text = "大礼堂是什么时候建的";
                qa.SendQuestion();
                double sent = EditorApplication.timeSinceStartup + 4;
                while (qa.State == QAPanelController.QaState.Sending && EditorApplication.timeSinceStartup < sent) yield return TourEditorRegression.Frames(1);
                if (NarrationPlayback.State != NarrationState.Paused) bubbleProblems.Add("对话里提问后讲解应仍是暂停（不清回开头），实际 " + NarrationPlayback.State);
                var resumePrompt = UnityEngine.Object.FindObjectOfType<NarrationResumePrompt>(true);
                manager.CloseCurrent();
                yield return TourEditorRegression.Seconds(0.5);
                if (NarrationPlayback.State != NarrationState.Paused) bubbleProblems.Add("结束对话后讲解应仍是暂停，实际 " + NarrationPlayback.State);
                if (resumePrompt == null || !resumePrompt.IsShowing) bubbleProblems.Add("结束对话后没有出「继续讲解」提示条");
                if (resumePrompt != null) resumePrompt.Cancel();
                qa.useMockResponse = savedMock;
                qa.mockOutcome = savedOutcome;
                if (presenter.InChat) presenter.FinishChatNow();
                narration.Stop();
                report.Add(Line(bubbleProblems.Count == 0, "字幕气泡只在讲解面板打开时显示：关掉讲解面板后讲解停止、气泡隐藏，重新打开从头播、叮东回位后气泡出现；自动讲解时和叮东对话讲解暂停、对话里提问也不清回开头，结束对话后出「继续讲解」提示条（叮东对话问答起）", bubbleProblems));
                TourTargetSimulator.SetStatus(door, Status.NO_POSE, Distance, Width);
                yield return TourEditorRegression.Frames(2);

                // 2. 识别反馈：A → B → A 时回到 A 照常播放；同一地标连续两次仍挡住；接管另一个地标时也播放
                var feedback = new List<string>();
                TargetFoundFeedback.ResetCooldowns();
                played.Clear();
                foreach (var o in new[] { door, hall, door, door })
                {
                    TourTargetSimulator.SetStatus(o, Status.TRACKED, Distance, Width);
                    yield return TourEditorRegression.Frames(2);
                    TourTargetSimulator.SetStatus(o, Status.NO_POSE, Distance, Width);
                    yield return TourEditorRegression.Frames(2);
                }
                if (string.Join("、", played.ToArray()) != "door8、hall11、door8") feedback.Add("door8 → hall11 → door8 → door8 的触发记录：" + string.Join("、", played.ToArray()) + "（应为 door8、hall11、door8）");
                played.Clear();
                TourTargetSimulator.SetStatus(qian, Status.TRACKED, Distance, Width);
                yield return TourEditorRegression.Frames(2);
                TourTargetSimulator.SetStatus(door, Status.TRACKED, Distance, Width); // door8 新识别：当前地点换到大门
                yield return TourEditorRegression.Frames(2);
                TourTargetSimulator.SetStatus(door, Status.EXTENDED_TRACKED, Distance, Width);
                TourTargetSimulator.SetStatus(qian, Status.EXTENDED_TRACKED, Distance, Width);
                TourTargetSimulator.SetStatus(qian, Status.TRACKED, Distance, Width); // qian2 重新被看到，0.3 s 后接管
                yield return TourEditorRegression.Seconds(0.7);
                if (context.CurrentLocationId != "seu_qian_01") feedback.Add("qian2 重新被看到后地点是「" + context.CurrentLocationId + "」");
                if (string.Join("、", played.ToArray()) != "qian2、door8、qian2") feedback.Add("接管时的触发记录：" + string.Join("、", played.ToArray()) + "（应为 qian2、door8、qian2）");
                report.Add(Line(feedback.Count == 0, "识别反馈：10 s 内 A → B → A 回到 A 照常播放，同一地标连续两次不重复；仍在识别的目标接管另一个地标时也播放", feedback));
                foreach (var o in used) TourTargetSimulator.SetStatus(o, Status.NO_POSE, Distance, Width);
                yield return TourEditorRegression.Frames(3);

                // 3. 全校问答：RAGFlow 接口没有识别到地标也能提问；旧接口仍拒绝
                var qaProblems = new List<string>();
                qa.useMockResponse = true;
                qa.mockOutcome = QAPanelController.MockOutcome.Success;
                qa.protocol = QAPanelController.QaProtocol.Ragflow;
                manager.OnNavClicked(PanelManager.QaId);
                yield return TourEditorRegression.Frames(3);
                if (context.CurrentLocationId != "") qaProblems.Add("准备时地点没有清空：" + context.CurrentLocationId);
                qa.questionInput.text = "四牌楼校区有哪些历史建筑？";
                qa.SendQuestion();
                yield return TourEditorRegression.Seconds(0.8);
                if (qa.State != QAPanelController.QaState.Answered) qaProblems.Add("RAGFlow 接口、未识别地标：状态 " + qa.State + "（" + qa.RejectReason + "），应能提问");
                qa.protocol = QAPanelController.QaProtocol.Legacy;
                qa.questionInput.text = "四牌楼校区有哪些历史建筑？";
                qa.SendQuestion();
                yield return TourEditorRegression.Frames(3);
                if (qa.State != QAPanelController.QaState.Rejected || (qa.RejectReason ?? "").IndexOf("请先识别", StringComparison.Ordinal) != 0)
                    qaProblems.Add("旧接口、未识别地标：状态 " + qa.State + "（" + qa.RejectReason + "），应拒绝并提示先对准地标");
                report.Add(Line(qaProblems.Count == 0, "全校问答：RAGFlow 接口没有识别到地标也能提问（问题不带地标名，助手查全部知识库，含 seu_global）；旧接口仍要先对准地标", qaProblems));
            }
            finally
            {
                TargetFoundFeedback.Played -= onPlayed;
                qa.useMockResponse = savedMock;
                qa.protocol = savedProtocol;
                qa.mockOutcome = savedOutcome;
                if (qa.questionInput != null) qa.questionInput.text = "";
                TourSettings.SubtitlesOn = subtitles;
                manager.CloseCurrent();
                narration.Stop();
                foreach (var o in used) TourTargetSimulator.SetStatus(o, Status.NO_POSE, Distance, Width);
                File.WriteAllText(TourProgress.FilePath, snapshot);
                progress.Load();
                TourProgress.SuppressPopups = suppressed;
                TargetFoundFeedback.ResetCooldowns();
            }
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(JsonUtility.ToJson(progress.Data) == snapshot && qa.protocol == savedProtocol && qa.useMockResponse == savedMock && TourSettings.SubtitlesOn == subtitles,
                "字幕气泡、识别反馈与全校问答检查结束后还原游览进度、问答接口和字幕设置"));
        }

        /// <summary>地点、数字人、标题牌都应指向 expected。</summary>
        static void Agree(List<string> problems, string when, AppContext context, AvatarPresenter presenter, ObserverBehaviour expected, string locationId)
        {
            var shown = Shown();
            if (context.CurrentLocationId != locationId) problems.Add(when + "：地点是「" + context.CurrentLocationId + "」，应为 " + locationId);
            if (!presenter.Shown || presenter.Current != expected)
                problems.Add(when + "：数字人在 " + (presenter.Shown && presenter.Current != null ? presenter.Current.TargetName : "（隐藏）") + "，应在 " + expected.TargetName);
            if (shown.Any(c => Owner(c) != expected.TargetName))
                problems.Add(when + "：显示中的标题牌 " + string.Join("、", shown.Select(Owner).ToArray()) + "，应只有 " + expected.TargetName);
        }

        /// <summary>只应显示 expected 的标题牌（0.4 s 后已淡入完），数字人也在 expected。</summary>
        static void Expect(List<string> problems, string when, ObserverBehaviour expected, AvatarPresenter presenter)
        {
            var shown = Shown();
            if (shown.Count != 1 || Owner(shown[0]) != expected.TargetName)
                problems.Add(when + "：显示中的标题牌 " + shown.Count + " 块（" + string.Join("、", shown.Select(Owner).ToArray()) + "），应只有 " + expected.TargetName);
            else if (shown[0].Alpha < 1f)
                problems.Add(when + "：" + expected.TargetName + " 的标题牌透明度 " + shown[0].Alpha.ToString("0.00") + "（0.4 s 后应已淡入完）");
            if (presenter.Current != expected)
                problems.Add(when + "：数字人在 " + (presenter.Current != null ? presenter.Current.TargetName : "（隐藏）") + "，应在 " + expected.TargetName);
        }

        /// <summary>头显里看得见的标题牌：渲染器开着且不完全透明。</summary>
        static List<LandmarkTitleCard> Shown()
        {
            return UnityEngine.Object.FindObjectsOfType<LandmarkTitleCard>().Where(c => c.Visible && c.Alpha > 0f).ToList();
        }

        static LandmarkTitleCard Card(ObserverBehaviour observer)
        {
            return observer.GetComponentInChildren<LandmarkTitleCard>(true);
        }

        static string Owner(LandmarkTitleCard card)
        {
            var observer = card.GetComponentInParent<ObserverBehaviour>();
            return observer != null ? observer.TargetName : card.name;
        }
    }
}
#endif
