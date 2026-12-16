#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using SRTP.Tour.Research;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// A/C 实验系统（2026-10-16 起，计划 docs/superpowers/plans/2026-10-16-AC实验系统.md）的回归检查。
    /// 静态检查（run.py --static）不进 Play Mode；例程在导览会话里跑，开头都用 ResearchTestKit.ResetAll() 复位，结尾回到没有会话的状态。
    /// </summary>
    static class TourResearchChecks
    {
        public static readonly string[] PlaceIds = { "seu_door_01", "seu_qian_01", "seu_dlt_01", "seu_mei_01" };
        const string FullFontPath = "Assets/TextMesh Pro/Fonts/Full.asset";

        [InitializeOnLoadMethod]
        static void Register()
        {
            // A/B/C（2026-10-17）：旧的话题目录（任务 5 删除）和邀请例程（任务 10 由 TourABCChecks 接替）已从这里拿掉。
            TourEditorRegression.RegisterRoutine("A/C 静态规则", RunStatic);
            TourEditorRegression.RegisterRoutine("A/C 开始页与结束参观", RunStartPage);
            TourEditorRegression.RegisterRoutine("A/C 普通导览", RunDemo);
            TourEditorRegression.RegisterRoutine("A/C 参与者之间不串状态", RunIsolation);
            TourEditorRegression.RegisterRoutine("A/C 区域控制（选中即播、幂等、离开、重访）", RunRegion);
            TourEditorRegression.RegisterRoutine("A/C 讲解跟踪（自然结束、失败、暂停继续）", RunNarrationTracker);
            TourEditorRegression.RegisterRoutine("A/C 共享问答（可取消、过期丢弃、主题）", RunQaCancel);
            TourEditorRegression.RegisterRoutine("A/C 没有会话时发问（旧行为）", RunQaLegacy);
            TourEditorRegression.RegisterRoutine("A/C 来源显示与已展开", RunSources);
            TourEditorRegression.RegisterRoutine("A/C 没有会话时的回答页（旧行为）", RunSourcesLegacy);
            TourEditorRegression.RegisterRoutine("A/C 统一停止", RunStop);
            TourEditorRegression.RegisterRoutine("A/C 讲解暂停与续播（D01、O1、O2、O4、Q1）", RunPauseResume);
            TourEditorRegression.RegisterRoutine("A/C 日志落盘", RunLogFile);
            TourEditorRegression.RegisterRoutine("A/C 中断标记", RunInterrupted);
            TourEditorRegression.RegisterRoutine("A/C 异常 进后台", RunAbnormalBackground);
            TourEditorRegression.RegisterRoutine("A/C 异常 迟到丢弃", RunAbnormalLate);
            TourEditorRegression.RegisterRoutine("A/C 异常 旧会话结果", RunAbnormalOldSession);
            TourEditorRegression.RegisterRoutine("A/C 开始页防错（分组表、重复编号、问答服务器）", RunStartGuard);
            TourEditorRegression.RegisterRoutine("A/C 参观时长（总时长、每个地标停留、扣除进后台）", RunDurations);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "A/C " + title, problems);
        }

        /// <summary>按 HandRay 的右手 pointerId 发点击（Button 不可交互或未启用时不会触发 onClick，与真机相同）。</summary>
        static void Click(Button button)
        {
            if (button == null) return;
            ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current) { pointerId = UIFeedback.RightPointerId }, ExecuteEvents.pointerClickHandler);
        }

        /// <summary>Canvas 下某个直接子物体是否在显示。</summary>
        static bool Active(string canvasChild)
        {
            var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
            var t = canvas != null ? canvas.transform.Find(canvasChild) : null;
            return t != null && t.gameObject.activeInHierarchy;
        }

        // 研究配置（任务 1）和评分门控（任务 11）的静态检查已删除：A/B/C 研究配置 0.2 的检查在 TourABCChecks（2026-10-17）。
        static List<string> StaticChecks()
        {
            var lines = new List<string>();
            lines.AddRange(SessionRules());
            lines.AddRange(SourceRules());
            lines.AddRange(LogRules());
            lines.AddRange(AssistantRules());
            lines.AddRange(AllocationRules());
            lines.AddRange(StartGuardRules());
            lines.AddRange(DurationRules());
            return lines;
        }

        static IEnumerator RunStatic(List<string> report)
        {
            report.AddRange(StaticChecks());
            yield break;
        }

        // ---------------------------------------------------------------- 任务 2：会话（静态）

        static List<string> SessionRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var savedClock = ResearchClock.Current;
            var savedRoot = ResearchLog.RootOverride;
            ResearchLog.RootOverride = ResearchTestKit.TestLogRoot;
            var fake = new FakeClock { Now = 100 };
            ResearchClock.Current = fake;
            try
            {
                if (ResearchSession.Current != null) ResearchSession.Current.End("test_reset");
                if (ResearchSession.Mode != TourMode.None || ResearchSession.TourRulesActive) problems.Add("没有会话时 Mode 应为 None");

                var a = ResearchSession.Start(TourMode.A, "P007");
                if (a.Condition != TourMode.A || ResearchSession.Mode != TourMode.A) problems.Add("A 组会话的条件不是 A");
                if (!ResearchSession.TourRulesActive || !ResearchSession.Logging || ResearchSession.InvitationsEnabled) problems.Add("A 组：导览规则开、记日志、不邀请");
                if (a.ParticipantCode != "P007") problems.Add("编号 " + a.ParticipantCode);
                if (string.IsNullOrEmpty(a.SessionId) || !System.Text.RegularExpressions.Regex.IsMatch(a.SessionId, @"^\d{8}-\d{6}-[0-9a-f]{4}$")) problems.Add("sessionId 格式：" + a.SessionId);
                bool threw = false;
                try { ResearchSession.Start(TourMode.C, "P008"); }
                catch (InvalidOperationException) { threw = true; }
                if (!threw) problems.Add("会话进行中又开了一个（T02：条件应锁定）");
                if (ResearchSession.Current != a || ResearchSession.Mode != TourMode.A) problems.Add("被拒绝的开始改变了当前会话");

                a.Places.Get("seu_dlt_01").SitePaused = true;
                a.SetGlobalQuiet(true, "test");
                fake.Advance(5);
                if (Math.Abs(ResearchClock.Now - 105) > 1e-9) problems.Add("假时钟前进 5 s 后 Now = " + ResearchClock.Now);
                a.End("test");
                if (ResearchSession.Mode != TourMode.None || ResearchSession.Current != null) problems.Add("End 后 Mode 应为 None");

                var c = ResearchSession.Start(TourMode.C, "P008");
                if (!ResearchSession.InvitationsEnabled) problems.Add("C 组应启用邀请");
                if (c.Places.Get("seu_dlt_01").SitePaused || c.GlobalQuiet) problems.Add("新会话继承了旧会话的本站暂停或全局安静（T38）");
                if (c.SessionId == a.SessionId) problems.Add("两个会话的 sessionId 相同");
                c.End("test");

                var demo = ResearchSession.Start(TourMode.Demo, "");
                if (!ResearchSession.TourRulesActive || ResearchSession.Logging || ResearchSession.InvitationsEnabled) problems.Add("普通导览：导览规则开、不记日志、不邀请");
                demo.End("test");

                var state = new PlaceState("seu_mei_01");
                bool first = state.Add(state.StarterAsked, "mei_qin");
                bool again = state.Add(state.StarterAsked, "mei_qin");
                state.Add(state.StarterAsked, "mei_today");
                if (!first || again || state.StarterAsked.Count != 2 || state.StarterAsked[0] != "mei_qin" || state.StarterAsked[1] != "mei_today") problems.Add("PlaceState.Add 应去重并保持插入顺序");
                if (state.Turns.Count != 0 || state.SitePaused || state.StarterSkipped.Count != 0 || state.SkippedQuestions.Count != 0 || state.ShownNotAccepted.Count != 0) problems.Add("PlaceState 初值不对");
            }
            catch (Exception e)
            {
                problems.Add("异常：" + e.GetType().Name + " " + e.Message);
            }
            finally
            {
                if (ResearchSession.Current != null) ResearchSession.Current.End("test_reset");
                ResearchClock.Current = savedClock;
                ResearchLog.RootOverride = savedRoot;
            }
            lines.Add(Line(problems.Count == 0, "会话：条件开始后锁定、结束后才能开新会话；新会话不继承旧状态；普通导览不记日志；假时钟；PlaceState 有序去重", problems));
            return lines;
        }

        // ---------------------------------------------------------------- 任务 2：开始页、结束参观、普通导览、隔离（Play Mode）

        /// <summary>选择卡没出现时列出 SearchHint 的显示条件，哪一条挡住了一眼可见。</summary>
        static List<string> PickerBlockers()
        {
            var list = new List<string>();
            var context = AppContext.I;
            if (context != null && !string.IsNullOrEmpty(context.CurrentLocationId)) list.Add("当前地标=" + context.CurrentLocationId);
            if (PanelManager.Instance != null && PanelManager.Instance.CurrentId != "") list.Add("面板=" + PanelManager.Instance.CurrentId);
            if (NarrationResumePrompt.Showing) list.Add("续播提示条在显示");
            if (TourProgress.SuppressPopups) list.Add("SuppressPopups");
            if (NarrationPlayback.State == NarrationState.Playing) list.Add("讲解在播");
            if (!ResearchFlow.PickerAllowed) list.Add("开始页在显示");
            if (list.Count == 0) list.Add("条件都满足，但卡片没显示");
            return list;
        }

        static IEnumerator RunStartPage(List<string> report)
        {
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
            var flow = ResearchFlow.Instance;
            var manager = PanelManager.Instance;
            var progress = TourProgress.Instance;
            var hint = UnityEngine.Object.FindObjectOfType<SearchHint>();
            var settings = UnityEngine.Object.FindObjectOfType<SettingsPanel>(true);
            var onboarding = UnityEngine.Object.FindObjectOfType<OnboardingPanel>(true);
            if (flow == null || flow.startPanel == null || manager == null || progress == null || hint == null || settings == null || onboarding == null)
            {
                report.Add(Line(false, "开始页", new[] { "缺少 ResearchFlow / 开始页 / PanelManager / TourProgress / SearchHint / SettingsPanel / OnboardingPanel" }));
                yield break;
            }
            var panel = flow.startPanel;
            ResearchTestKit.AllowPopups();
            // 阶段 7：条件按回归用分组表带出（P007 = C）；日志写到新的空目录，免得以前留下的 P007 会话变成「重复编号」。
            ResearchAllocation.TestOverride = TestAllocation();
            ResearchLog.RootOverride = FreshStartRoot();

            // 1. 开始页：状态条、导航栏、提示栏隐藏，选择卡不出现，没填编号时不能开始。
            flow.ShowStartPage();
            yield return TourEditorRegression.Seconds(0.4); // 等前面例程留下的面板淡出结束
            var problems = new List<string>();
            if (!flow.StartPageShowing) problems.Add("开始页没有显示");
            foreach (string name in new[] { "TopStatusBar", "BottomNav", "HintText" })
                if (Active(name)) problems.Add(name + " 还显示着");
            if (hint.IsShowing) problems.Add("地点选择卡出现了");
            if (panel.startButton == null || panel.startButton.interactable) problems.Add("没填编号、没选条件时「开始参观」可以点");
            if (panel.demoButton == null || !panel.demoButton.interactable) problems.Add("「普通导览」不能点");
            if (panel.statusText == null || panel.statusText.text.Contains("草稿") || !panel.statusText.text.Contains("追问助手")) problems.Add("状态条应只有追问助手等提醒、不再提示草稿（上线前清理 2026-10-19）：" + (panel.statusText != null ? panel.statusText.text : "null"));
            report.Add(Line(problems.Count == 0, "开始页：隐藏状态条、导航栏、提示栏和选择卡；没填编号不能开始；状态条不再提示草稿", problems));
            report.AddRange(TourEditorRegression.CheckButtons("A/C 开始页", panel.transform));
            TourEditorRegression.PanelShot("300_AC_开始页");

            // 2. 数字键盘：最多 6 位、退格、清空；选 C 后才能开始。
            problems = new List<string>();
            Func<string, Button> key = label => panel.keyButtons.FirstOrDefault(b => b != null && b.GetComponentInChildren<TMP_Text>(true) != null && b.GetComponentInChildren<TMP_Text>(true).text == label);
            foreach (string d in new[] { "1", "2", "3", "4", "5", "6", "7" }) Click(key(d));
            if (panel.Code != "123456") problems.Add("按了 7 位，编号是「" + panel.Code + "」（最多 6 位）");
            Click(panel.backspaceButton);
            if (panel.Code != "12345") problems.Add("退格后是「" + panel.Code + "」");
            Click(panel.clearButton);
            if (panel.Code != "") problems.Add("清空后是「" + panel.Code + "」");
            foreach (string d in new[] { "0", "0", "7" }) Click(key(d));
            if (panel.Code != "007" || panel.codeText == null || !panel.codeText.text.Contains("007")) problems.Add("编号显示「" + (panel.codeText != null ? panel.codeText.text : "null") + "」");
            // 阶段 7（有意改动）：原来要手动点「条件 C」，现在按分组表自动带出，不用（也不能）点条件按钮。
            if (panel.Selected != TourMode.C || !panel.startButton.interactable) problems.Add("P007 应按分组表自动选 C 并可以开始：条件 " + panel.Selected + "，开始可点 " + panel.startButton.interactable);
            report.Add(Line(problems.Count == 0, "开始页：数字键盘（最多 6 位、退格、清空）；输入编号后按分组表自动选条件", problems));

            // 3. 开始：会话 C / P007，开始页隐藏，新手引导（C 组 5 页，A/B/C 任务 14）打开，集章换成本会话的空进度。
            Click(panel.startButton);
            yield return TourEditorRegression.Frames(3);
            problems = new List<string>();
            var session = ResearchSession.Current;
            if (session == null || ResearchSession.Mode != TourMode.C || session.ParticipantCode != "P007") problems.Add("会话 " + (session == null ? "null" : session.Condition + " / " + session.ParticipantCode));
            if (flow.StartPageShowing) problems.Add("开始页没隐藏");
            foreach (string name in new[] { "TopStatusBar", "BottomNav", "HintText" })
                if (!Active(name)) problems.Add(name + " 没恢复");
            if (manager.CurrentId != PanelManager.HelpId) problems.Add("新手引导没打开（当前面板「" + manager.CurrentId + "」）");
            if (onboarding.PageCount != 6) problems.Add("新手引导 " + onboarding.PageCount + " 页（C 组应为 6）"); // B 组详情资料卡（2026-10-28）：C 组末尾加「看详情资料」，5 → 6
            string progressPath = TourProgress.FilePath.Replace('\\', '/');
            if (session != null && !progressPath.Contains(session.SessionId + "/" + TourProgress.FileName)) problems.Add("集章文件 " + progressPath);
            if (progress.VisitedCount != 0) problems.Add("新会话已到访 " + progress.VisitedCount);
            if (ResearchLog.Last("session_start") == null) problems.Add("没有 session_start");
            report.Add(Line(problems.Count == 0, "开始参观：会话 C / P007、开始页隐藏、新手引导 6 页（C 组）、集章从 0 开始（本会话目录）", problems));

            // 4. 新手引导「提问和停止」（A/B/C 任务 14：C 组在第 4 页，后面还有「推荐问题卡」；第 2 行改为「停下讲解和回答」）。
            problems = new List<string>();
            onboarding.OnNextClicked();
            onboarding.OnNextClicked();
            onboarding.OnNextClicked();
            if (onboarding.titleText == null || onboarding.titleText.text != "提问和停止") problems.Add("第 4 页标题「" + (onboarding.titleText != null ? onboarding.titleText.text : "null") + "」");
            if (onboarding.line1Text == null || onboarding.line1Text.text != "在「问答」里可以直接提问，也可以用语音输入") problems.Add("第 4 页第 1 行「" + (onboarding.line1Text != null ? onboarding.line1Text.text : "null") + "」");
            if (onboarding.line2Text == null || onboarding.line2Text.text != "到站可选「停止讲解」，「不用了」会继续播放") problems.Add("第 4 页第 2 行「" + (onboarding.line2Text != null ? onboarding.line2Text.text : "null") + "」");
            if (onboarding.pageText == null || onboarding.pageText.text != "4 / 6") problems.Add("页码「" + (onboarding.pageText != null ? onboarding.pageText.text : "null") + "」");
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(problems.Count == 0, "新手引导（C 组）第 4 页：提问和停止", problems));
            report.AddRange(TourEditorRegression.CheckButtons("C 组新手引导第 4 页", onboarding.transform));
            TourEditorRegression.PanelShot("301_AC_新手引导第3页");
            manager.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            report.Add(Line(hint.IsShowing, "关掉新手引导后出现地点选择卡", hint.IsShowing ? null : PickerBlockers()));

            // 5. 设置面板：「识别后自动讲解」换成「结束参观」；二次确认、取消、确认。
            manager.Open(PanelManager.SettingsId);
            yield return TourEditorRegression.Seconds(0.4);
            problems = new List<string>();
            if (settings.autoNarrateRow == null || settings.autoNarrateRow.activeSelf) problems.Add("「识别后自动讲解」一行还在");
            var row = settings.endTourRow != null ? settings.endTourRow.GetComponent<EndTourRow>() : null;
            if (row == null || !settings.endTourRow.activeSelf) problems.Add("没有「结束参观」一行");
            report.Add(Line(problems.Count == 0, "研究会话的设置面板：「识别后自动讲解」换成「结束参观」", problems));
            report.AddRange(TourEditorRegression.CheckButtons("A/C 设置面板（研究会话）", settings.transform));
            TourEditorRegression.PanelShot("302_AC_设置面板_结束参观");
            if (row != null)
            {
                problems = new List<string>();
                Click(row.endButton);
                if (!row.Confirming || row.confirmGroup == null || !row.confirmGroup.activeSelf) problems.Add("点「结束参观」没有出现确认");
                yield return TourEditorRegression.Frames(1);
                report.AddRange(TourEditorRegression.CheckButtons("A/C 结束参观确认", settings.transform));
                TourEditorRegression.PanelShot("303_AC_结束参观确认");
                Click(row.cancelButton);
                if (row.Confirming || ResearchSession.Current == null) problems.Add("点「取消」后没恢复，或者会话结束了");
                Click(row.endButton);
                Click(row.confirmButton);
                yield return TourEditorRegression.Frames(3);
                if (ResearchSession.Current != null || ResearchSession.Mode != TourMode.None) problems.Add("确认后会话还在");
                if (!flow.StartPageShowing) problems.Add("确认后没回到开始页");
                string end = ResearchLog.Last("session_end");
                if (end == null || !end.Contains("\"reason\":\"user_end\"")) problems.Add("session_end：" + end);
                if (manager.CurrentId != "") problems.Add("结束后面板「" + manager.CurrentId + "」还开着");
                report.Add(Line(problems.Count == 0, "结束参观：二次确认、取消可以恢复、确认后回到开始页并记 session_end", problems));
            }
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunDemo(List<string> report)
        {
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
            var flow = ResearchFlow.Instance;
            var progress = TourProgress.Instance;
            if (flow == null || flow.startPanel == null || progress == null)
            {
                report.Add(Line(false, "普通导览", new[] { "缺少 ResearchFlow / 开始页 / TourProgress" }));
                yield break;
            }
            flow.ShowStartPage();
            yield return TourEditorRegression.Frames(2);
            int logged = ResearchLog.Mark;
            Click(flow.startPanel.demoButton);
            yield return TourEditorRegression.Frames(3);
            var problems = new List<string>();
            if (ResearchSession.Mode != TourMode.Demo) problems.Add("Mode = " + ResearchSession.Mode);
            if (flow.StartPageShowing) problems.Add("开始页没隐藏");
            if (ResearchLog.Mark != logged) problems.Add("普通导览写了 " + (ResearchLog.Mark - logged) + " 条研究日志");
            string path = TourProgress.FilePath.Replace('\\', '/');
            if (!path.EndsWith("demo/" + TourProgress.FileName)) problems.Add("集章文件 " + path);
            if (progress.VisitedCount != 0) problems.Add("普通导览开始时已到访 " + progress.VisitedCount);
            flow.EndSession("test");
            yield return TourEditorRegression.Frames(2);
            if (!flow.StartPageShowing || ResearchSession.Mode != TourMode.None) problems.Add("结束后没回到开始页");
            report.Add(Line(problems.Count == 0, "普通导览：不建研究日志，集章从 0 开始（demo 目录），结束后回开始页", problems));
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunIsolation(List<string> report)
        {
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
            var flow = ResearchFlow.Instance;
            var progress = TourProgress.Instance;
            if (flow == null || progress == null)
            {
                report.Add(Line(false, "参与者之间不串状态", new[] { "缺少 ResearchFlow / TourProgress" }));
                yield break;
            }
            var problems = new List<string>();
            flow.StartSession(TourMode.A, "P101");
            yield return TourEditorRegression.Frames(2);
            var first = ResearchSession.Current;
            var mei = progress.Get("seu_mei_01");
            if (mei == null) problems.Add("进度里没有梅庵");
            else { mei.visited = true; progress.Save(); }
            first.SetGlobalQuiet(true, "test");
            first.Places.Get("seu_mei_01").SitePaused = true;
            string firstFile = TourProgress.FilePath;
            flow.EndSession("test");
            yield return TourEditorRegression.Frames(2);

            flow.StartSession(TourMode.C, "P102");
            yield return TourEditorRegression.Frames(2);
            var second = ResearchSession.Current;
            if (second == null || second == first) problems.Add("第二个会话没开起来");
            else
            {
                if (second.GlobalQuiet) problems.Add("全局安静带到了下一位参与者");
                if (second.Places.Get("seu_mei_01").SitePaused) problems.Add("梅庵的本站暂停带到了下一位参与者");
                var mei2 = progress.Get("seu_mei_01");
                if (mei2 == null || mei2.visited) problems.Add("梅庵的集章带到了下一位参与者");
            }
            string saved = System.IO.File.Exists(firstFile) ? System.IO.File.ReadAllText(firstFile) : "";
            if (!saved.Contains("\"visited\": true")) problems.Add("第一位参与者的集章没有留在自己的会话目录里");
            report.Add(Line(problems.Count == 0, "参与者之间不串状态：集章、全局安静、本站暂停都不带到下一个会话（Review Focus 4）", problems));
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 3：区域控制与讲解跟踪（Play Mode）

        /// <summary>
        /// 开一个导览会话、关掉新手引导（研究例程的公共开头，调用后 yield 几帧）。
        /// 注意：回归的例程执行器不跑嵌套的协程（yield return 另一个 IEnumerator 会被当成「什么都不等」直接跳过），所以这里不能写成协程。
        /// </summary>
        static void StartTourSession(TourMode mode, string code)
        {
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            if (ResearchFlow.Instance != null) ResearchFlow.Instance.StartSession(mode, code);
            if (PanelManager.Instance != null) PanelManager.Instance.CloseCurrent();
        }

        /// <summary>
        /// B 组详情资料卡（2026-10-28）：这些检查原来用 B 组（有问答、没有提问支持）测地点规则和问答；B 组已没有问答，
        /// 改用「C 组 + 不开提问支持」（ResearchTestKit.StartQaSession），行为与原来的 B 组相同。
        /// </summary>
        static void StartQaTourSession(string code)
        {
            ResearchTestKit.ResetAll();
            ResearchTestKit.AllowPopups();
            if (ResearchFlow.Instance != null) ResearchTestKit.StartQaSession(code);
            if (PanelManager.Instance != null) PanelManager.Instance.CloseCurrent();
        }

        static Button PickButton(string placeId)
        {
            var hint = UnityEngine.Object.FindObjectOfType<SearchHint>();
            if (hint == null || hint.route == null) return null;
            int index = hint.route.IndexOf(placeId);
            return index >= 0 && index < hint.pickButtons.Length ? hint.pickButtons[index] : null;
        }

        static int CountSince(int start, string type)
        {
            int n = 0;
            string key = "\"type\":\"" + type + "\"";
            foreach (string line in ResearchLog.Since(start))
                if (line.Contains(key)) n++;
            return n;
        }

        static List<string> TypesSince(int start)
        {
            var list = new List<string>();
            foreach (string line in ResearchLog.Since(start))
            {
                var m = System.Text.RegularExpressions.Regex.Match(line, "\"type\":\"([^\"]+)\"");
                if (m.Success) list.Add(m.Groups[1].Value);
            }
            return list;
        }

        static IEnumerator RunRegion(List<string> report)
        {
            StartQaTourSession("P201");
            yield return TourEditorRegression.Frames(3);
            var region = RegionController.Instance;
            var tracker = NarrationTracker.Instance;
            var manager = PanelManager.Instance;
            var bar = UnityEngine.Object.FindObjectOfType<TourStatusBar>();
            var hall = PickButton("seu_dlt_01");
            var narration = NarrationManager.Instance;
            if (ResearchSession.Mode != TourMode.C || region == null || tracker == null || manager == null || bar == null || bar.stopButton == null || bar.leaveButton == null || hall == null || narration == null)
            {
                report.Add(Line(false, "区域控制", new[] { "缺少会话 / RegionController / NarrationTracker / PanelManager / 状态条的停止和离开 / 大礼堂照片 / NarrationManager" }));
                ResearchTestKit.ResetAll();
                yield break;
            }

            // T04 + T05：点大礼堂照片，同一帧连点两次。
            int start = ResearchLog.Mark;
            Click(hall);
            Click(hall);
            yield return TourEditorRegression.Frames(2);
            var problems = new List<string>();
            if (region.CurrentPlaceId != "seu_dlt_01" || region.VisitId != 1) problems.Add("地点 " + region.CurrentPlaceId + "，visitId " + region.VisitId);
            if (tracker.State != "playing") problems.Add("讲解没有立即播放（" + tracker.State + "）");
            int firstPlayback = tracker.PlaybackId;
            var types = TypesSince(start);
            var expected = new[] { "region_activate_request", "region_enter", "material_presented", "narration_start" };
            int pos = 0;
            foreach (string t in types) if (pos < expected.Length && t == expected[pos]) pos++;
            if (pos < expected.Length) problems.Add("日志顺序：" + string.Join(",", types.ToArray()));
            string enter = ResearchLog.Last("region_enter");
            if (enter == null || !enter.Contains("\"entry\":\"first\"") || !enter.Contains("\"placeId\":\"seu_dlt_01\"")) problems.Add("region_enter：" + enter);
            if (CountSince(start, "narration_start") != 1) problems.Add("narration_start " + CountSince(start, "narration_start") + " 条");
            if (CountSince(start, "region_repeat_click") != 1) problems.Add("同一帧第二次点击没有记成 region_repeat_click");
            report.Add(Line(problems.Count == 0, "T04/T05 点地点照片：建立访问 1、讲解立即播放；同一帧连点第二次是幂等的重复点击", problems));

            // 隔 1 s 再选一次同一地点：只记重复点击。
            yield return TourEditorRegression.Seconds(1.0);
            problems = new List<string>();
            LandmarkSelector.Instance.SelectById("seu_dlt_01");
            yield return TourEditorRegression.Frames(2);
            if (region.VisitId != 1 || tracker.PlaybackId != firstPlayback) problems.Add("重复选择改变了访问或重播（visit " + region.VisitId + "，playback " + tracker.PlaybackId + "）");
            if (CountSince(start, "region_repeat_click") != 2 || CountSince(start, "narration_start") != 1) problems.Add("重复点击 " + CountSince(start, "region_repeat_click") + " 次、讲解开始 " + CountSince(start, "narration_start") + " 次");
            report.Add(Line(problems.Count == 0, "T05 隔 1 s 再选同一地点：不重播、不新建访问", problems));
            report.Add(Line(manager.IsAvailable(PanelManager.QaId), "有地点时问答可用"));
            report.AddRange(TourEditorRegression.CheckButtons("A/C 有地点（状态条：停止、离开当前地点）"));
            TourEditorRegression.PanelShot("304_AC_有地点_状态条");

            // T41：播放中点「停止」→ 讲解停、地点还在；再点地点只是重复点击。
            problems = new List<string>();
            int stops = 0;
            string stopReason = "";
            Action<int, string> onStop = (id, reason) => { stops++; stopReason = reason; };
            tracker.Stopped += onStop;
            Click(ResearchFlow.Instance.resumePrompt.resumeButton);
            yield return TourEditorRegression.Frames(2);
            if (tracker.State != "idle" || stops != 1 || stopReason != "user_stop") problems.Add("停止后讲解 " + tracker.State + "，Stopped " + stops + " 次（" + stopReason + "）");
            if (region.CurrentPlaceId != "seu_dlt_01") problems.Add("「停止」清掉了地点");
            LandmarkSelector.Instance.SelectById("seu_dlt_01");
            yield return TourEditorRegression.Frames(2);
            if (tracker.State != "idle" || region.VisitId != 1) problems.Add("停止后再选同一地点：讲解 " + tracker.State + "，visit " + region.VisitId);
            report.Add(Line(problems.Count == 0, "T41「停止」只停讲解、不清地点；之后再选同一地点仍是幂等的", problems));

            // T08：问答面板开着时点「离开当前地点」。
            NarrationPlayback.PlayOrResume();
            manager.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            problems = new List<string>();
            string closeReason = null;
            Action<string, string> onClose = (id, reason) => { if (id == PanelManager.QaId) closeReason = reason; };
            PanelManager.PanelClosed += onClose;
            stops = 0;
            int before = ResearchLog.Mark;
            ResearchFlow.Instance.OnLeaveClicked(); // 叮东对话问答（2026-10-25）：对话时状态条隐藏，直接调「离开当前地点」按钮的方法（离开时对话照样结束）
            yield return TourEditorRegression.Frames(3);
            PanelManager.PanelClosed -= onClose;
            if (region.CurrentPlaceId != "" || (AppContext.I != null && AppContext.I.CurrentLocationId != "")) problems.Add("离开后地点还在");
            if (stops != 1 || stopReason != "user_leave") problems.Add("讲解停止 " + stops + " 次（" + stopReason + "）");
            if (manager.CurrentId != "" || closeReason != "leave") problems.Add("问答面板：当前 「" + manager.CurrentId + "」，关闭原因 " + closeReason);
            string exit = ResearchLog.Last("region_exit");
            if (exit == null || !exit.Contains("\"reason\":\"user_leave\"") || !exit.Contains("\"durationMs\"")) problems.Add("region_exit：" + exit);
            report.Add(Line(problems.Count == 0, "T08「离开当前地点」：清地点、停讲解、关面板（原因 leave）、记访问退出", problems));

            // T09：再点一次「离开」没有副作用。
            int afterLeave = ResearchLog.Mark;
            ResearchFlow.Instance.OnLeaveClicked();
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(ResearchLog.Mark == afterLeave, "T09 没有地点时再点「离开」：没有新日志、没有副作用"));
            problems = new List<string>();
            if (manager.IsAvailable(PanelManager.QaId)) problems.Add("没有地点时问答仍可用");
            manager.OnNavClicked(PanelManager.QaId);
            yield return TourEditorRegression.Frames(1);
            if (manager.CurrentId != "" || manager.CurrentHint != "请先选择地点") problems.Add("点问答：面板「" + manager.CurrentId + "」，提示「" + manager.CurrentHint + "」");
            report.Add(Line(problems.Count == 0, "研究会话里没有地点时问答不可用，提示「请先选择地点」", problems));
            yield return TourEditorRegression.Seconds(0.4); // 等问答面板的淡出动画结束（缩放中的按钮间距会偏小）
            report.AddRange(TourEditorRegression.CheckButtons("A/C 没有地点"));
            TourEditorRegression.PanelShot("305_AC_没有地点");

            // T07：再选大礼堂 → 新访问、重访、讲解从头自动播放。
            problems = new List<string>();
            yield return TourEditorRegression.Seconds(0.2);
            Click(PickButton("seu_dlt_01"));
            yield return TourEditorRegression.Frames(2);
            if (region.VisitId != 2 || region.CurrentPlaceId != "seu_dlt_01") problems.Add("重选后 visit " + region.VisitId + "，地点 " + region.CurrentPlaceId);
            enter = ResearchLog.Last("region_enter");
            if (enter == null || !enter.Contains("\"entry\":\"revisit\"")) problems.Add("region_enter：" + enter);
            if (tracker.State != "playing" || tracker.PlaybackId == firstPlayback || narration.audioSource.time > 1f) problems.Add("讲解没有从头自动播放（" + tracker.State + "，time " + narration.audioSource.time + "）");
            report.Add(Line(problems.Count == 0, "T07 离开后再选同一地点：新访问（重访）、讲解从头自动播放", problems));
            tracker.Stopped -= onStop;
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunNarrationTracker(List<string> report)
        {
            StartQaTourSession("P202");
            yield return TourEditorRegression.Frames(3);
            var tracker = NarrationTracker.Instance;
            var narration = NarrationManager.Instance;
            var region = RegionController.Instance;
            if (tracker == null || narration == null || region == null)
            {
                report.Add(Line(false, "讲解跟踪", new[] { "缺少 NarrationTracker / NarrationManager / RegionController" }));
                ResearchTestKit.ResetAll();
                yield break;
            }
            int natural = 0, failed = 0;
            string failReason = "";
            Action<int> onNatural = id => natural++;
            Action<int, string> onFail = (id, reason) => { failed++; failReason = reason; };
            tracker.NaturalEnd += onNatural;
            tracker.Failed += onFail;

            // 自然结束：从片尾前 0.3 s 播完。
            region.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            var source = narration.audioSource;
            var problems = new List<string>();
            if (tracker.State != "playing" || source == null || source.clip == null) problems.Add("选地点后讲解没在播");
            else
            {
                source.time = source.clip.length - 0.3f;
                yield return TourEditorRegression.Seconds(0.8);
                if (natural != 1 || failed != 0 || tracker.State != "idle") problems.Add("播完：自然结束 " + natural + " 次、失败 " + failed + " 次、状态 " + tracker.State);
                string end = ResearchLog.Last("narration_natural_end");
                if (end == null || !end.Contains("\"playbackId\":\"" + tracker.PlaybackId + "\"")) problems.Add("narration_natural_end：" + end);
                narration.Stop();
                source.time = 0f;
            }
            report.Add(Line(problems.Count == 0, "讲解真实播完：触发 1 次自然结束并记日志", problems));

            // Review Focus 3：不经 NarrationManager 直接停掉声源（中段）→ 失败，不是自然结束。
            problems = new List<string>();
            natural = 0; failed = 0;
            region.Leave("test");
            yield return TourEditorRegression.Frames(1);
            region.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Seconds(1.0);
            if (tracker.State != "playing") problems.Add("没在播");
            source.Stop();
            yield return TourEditorRegression.Frames(3);
            if (natural != 0 || failed != 1 || failReason != "stopped_without_event") problems.Add("直接停掉声源：自然结束 " + natural + "、失败 " + failed + "（" + failReason + "）");
            report.Add(Line(problems.Count == 0, "声源被直接停掉（没有经过 NarrationManager）：记失败，不算自然结束（Review Focus 3）", problems));

            // 暂停 → 继续 → 播完：同一个 playbackId，暂停期间不触发自然结束。
            problems = new List<string>();
            natural = 0; failed = 0;
            region.Leave("test");
            yield return TourEditorRegression.Frames(1);
            region.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            int id = tracker.PlaybackId;
            if (!tracker.PauseFor("test")) problems.Add("PauseFor 返回 false");
            yield return TourEditorRegression.Seconds(0.5);
            if (tracker.State != "paused" || tracker.PausedBy != "test" || natural != 0 || failed != 0) problems.Add("暂停：状态 " + tracker.State + "（" + tracker.PausedBy + "），自然结束 " + natural + "，失败 " + failed);
            if (!tracker.ResumeFrom("test")) problems.Add("ResumeFrom 返回 false");
            source.time = source.clip.length - 0.3f;
            yield return TourEditorRegression.Seconds(0.8);
            if (natural != 1 || tracker.PlaybackId != id) problems.Add("继续后播完：自然结束 " + natural + "，playback " + tracker.PlaybackId + "（应为 " + id + "）");
            narration.Stop();
            source.time = 0f;
            report.Add(Line(problems.Count == 0, "暂停 → 继续 → 播完：同一个 playbackId，只在真正播完时自然结束一次", problems));

            // 带原因的停止。
            problems = new List<string>();
            int stops = 0;
            string reason0 = "";
            Action<int, string> onStop = (i, r) => { stops++; reason0 = r; };
            tracker.Stopped += onStop;
            tracker.PlayFromStart("test");
            yield return TourEditorRegression.Frames(2);
            narration.Stop("user_stop");
            yield return TourEditorRegression.Frames(2);
            tracker.Stopped -= onStop;
            if (stops != 1 || reason0 != "user_stop") problems.Add("Stopped " + stops + " 次（" + reason0 + "）");
            report.Add(Line(problems.Count == 0, "NarrationManager.Stop(原因) 把原因带给跟踪器", problems));
            tracker.NaturalEnd -= onNatural;
            tracker.Failed -= onFail;

            // 没有会话时：选地点不自动播（v22b 的行为不变）。
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
            LandmarkSelector.Instance.Select("seu_dlt_01");
            yield return TourEditorRegression.Frames(3);
            report.Add(Line(NarrationPlayback.State != NarrationState.Playing, "没有会话时选地点不自动讲解（旧行为不变）"));
            LandmarkSelector.Instance.Clear();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 4：问答可取消、过期丢弃、共享入口（Play Mode）

        /// <summary>保存并在结束时还原问答控制器的测试开关（本地测试模式、模拟结果、超时）。</summary>
        sealed class QaSettings
        {
            readonly QAPanelController qa;
            readonly bool mock;
            readonly QAPanelController.MockOutcome outcome;
            readonly int timeout;

            public QaSettings(QAPanelController qa)
            {
                this.qa = qa;
                mock = qa.useMockResponse;
                outcome = qa.mockOutcome;
                timeout = qa.timeoutSeconds;
            }

            public void Restore()
            {
                qa.Cancel("test_restore");
                qa.useMockResponse = mock;
                qa.mockOutcome = outcome;
                qa.timeoutSeconds = timeout;
                if (qa.questionInput != null) qa.questionInput.text = "";
            }
        }

        static IEnumerator RunQaCancel(List<string> report)
        {
            StartQaTourSession("P301");
            yield return TourEditorRegression.Frames(3);
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            var shared = SharedQaService.Instance;
            var region = RegionController.Instance;
            var tracker = NarrationTracker.Instance;
            var config = ResearchConfig.Load();
            if (qa == null || view == null || shared == null || region == null || tracker == null || config == null)
            {
                report.Add(Line(false, "共享问答", new[] { "缺少 QAPanelController / QAPanelView / SharedQaService / RegionController / NarrationTracker / 研究配置" }));
                ResearchTestKit.ResetAll();
                yield break;
            }
            var saved = new QaSettings(qa);
            qa.useMockResponse = true;
            qa.mockOutcome = QAPanelController.MockOutcome.Success;
            region.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            var place = ResearchSession.Current.Places.Get("seu_dlt_01");

            // D01 的一半：讲解播放中发问 → StopCurrentMedia 暂停讲解（不是清回开头）。
            var problems = new List<string>();
            if (tracker.State != NarrationTracker.StatePlaying) problems.Add("进入地点后讲解没在播");
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.3);
            const string question = "大礼堂什么时候建的";
            qa.questionInput.text = question;
            int start = ResearchLog.Mark;
            int serial0 = qa.RequestSerial;
            view.controller.SendQuestion(); // 叮东对话问答（2026-10-25）：没有「发送」了（说完 / 输完自动发送），直接发
            yield return TourEditorRegression.Frames(1);
            if (tracker.State != NarrationTracker.StatePaused) problems.Add("发问后讲解是 " + tracker.State + "（应为暂停）");
            if (qa.RequestSerial != serial0 + 1) problems.Add("RequestSerial 从 " + serial0 + " 变成 " + qa.RequestSerial);
            report.Add(Line(problems.Count == 0, "D01：讲解播放中发问时暂停讲解（不清回开头）；每次提问 RequestSerial 加一", problems));

            // 自由提问：日志只有长度，没有原文；本站对话记一轮（A/B/C：主题 / 入口展开的 D05 规则已不用）。
            problems = new List<string>();
            string req = ResearchLog.Last("qa_request");
            if (req == null || !req.Contains("\"origin\":\"free\"") || !req.Contains("\"qLen\":\"" + question.Length + "\"") || !req.Contains("\"requestId\":\"" + qa.RequestSerial + "\""))
                problems.Add("qa_request：" + req);
            foreach (string line in ResearchLog.Since(start))
                if (line.Contains(question)) problems.Add("日志里出现了问题原文");
            var freeTurn = place.TurnOfRequest(qa.RequestSerial);
            if (freeTurn == null || freeTurn.Origin != "free" || freeTurn.Question != question) problems.Add("本站对话没记这一轮自由提问");
            yield return TourEditorRegression.Seconds(0.6);
            if (qa.State != QAPanelController.QaState.Answered) problems.Add("本地测试回答没有到达（" + qa.State + "）");
            if (ResearchLog.Last("qa_answer_returned") == null) problems.Add("没有 qa_answer_returned");
            if (place.StarterExpanded.Count != 0 || place.StarterAsked.Count != 0) problems.Add("自由提问让起始问题变成了已问 / 已展开");
            report.Add(Line(problems.Count == 0, "自由提问：记长度、不记原文（没有同意）；本站对话记一轮；回答到达；不碰起始问题", problems));

            // 共享入口：起始问题来源的请求记 origin=starter、entryId，并把这条起始问题记为已问。
            problems = new List<string>();
            var dome = config.Starter("dlt_dome");
            int id = shared.Ask(dome.question, QaOrigin.Starter, dome.entryId);
            yield return TourEditorRegression.Frames(1);
            if (id != qa.RequestSerial || id <= serial0 + 1) problems.Add("Ask 返回 " + id + "，RequestSerial " + qa.RequestSerial);
            if (!place.StarterAsked.Contains("dlt_dome")) problems.Add("起始问题 dlt_dome 没记为已问");
            req = ResearchLog.Last("qa_request");
            if (req == null || !req.Contains("\"origin\":\"starter\"") || !req.Contains("\"entryId\":\"dlt_dome\"")) problems.Add("qa_request：" + req);
            if (qa.questionInput.text != dome.question) problems.Add("输入框里不是入口的问题");
            report.Add(Line(problems.Count == 0, "共享入口 Ask：同一个问答控制器、请求编号递增、起始问题请求记 origin=starter 和 entryId、记为已问", problems));
            yield return TourEditorRegression.Seconds(0.6);

            // 发送中点「停止」：取消请求，地点还在。
            // 「在途」用 30 s 的模拟超时保持住：编辑器不在前台时，例程里的 0.1 s 实际可能隔好几秒（编辑器靠外部调用才刷新），0.3 s 的模拟回答早到了。
            qa.mockOutcome = QAPanelController.MockOutcome.Timeout;
            qa.timeoutSeconds = 30;
            problems = new List<string>();
            shared.Ask(dome.question, QaOrigin.Starter, dome.entryId);
            yield return TourEditorRegression.Seconds(0.1);
            ResearchFlow.Instance.OnStopClicked();
            yield return TourEditorRegression.Seconds(0.5);
            string cancel = ResearchLog.Last("qa_cancelled");
            if (cancel == null || !cancel.Contains("\"reason\":\"user_stop\"")) problems.Add("qa_cancelled：" + cancel);
            if (qa.State != QAPanelController.QaState.Idle) problems.Add("停止后问答是 " + qa.State);
            if (region.CurrentPlaceId != "seu_dlt_01") problems.Add("「停止」清掉了地点");
            report.Add(Line(problems.Count == 0, "发送中点「停止」：取消请求、问答回到空闲、地点还在", problems));

            // 发送中离开：取消请求、清输入框、问答复位，之后不再有回答写回（D04）。
            problems = new List<string>();
            var stateBeforeAsk = qa.State;
            int leaveAsk = shared.Ask(dome.question, QaOrigin.Starter, dome.entryId);
            yield return TourEditorRegression.Seconds(0.1);
            if (leaveAsk == 0 || qa.State != QAPanelController.QaState.Sending) problems.Add("离开前：Ask 返回 " + leaveAsk + "，提问前 " + stateBeforeAsk + "，现在 " + qa.State + "，地点 " + region.CurrentPlaceId);
            int beforeLeave = ResearchLog.Mark;
            ResearchFlow.Instance.OnLeaveClicked();
            yield return TourEditorRegression.Seconds(0.6);
            cancel = ResearchLog.Last("qa_cancelled");
            if (cancel == null || !cancel.Contains("\"reason\":\"user_leave\"")) problems.Add("qa_cancelled：" + cancel);
            if (qa.State != QAPanelController.QaState.Idle || !string.IsNullOrEmpty(qa.LastAnswer)) problems.Add("离开后问答 " + qa.State + "，LastAnswer「" + qa.LastAnswer + "」");
            if (qa.questionInput.text != "") problems.Add("离开后输入框没清空");
            if (CountSince(beforeLeave, "qa_answer_returned") != 0) problems.Add("离开后还写回了回答");
            report.Add(Line(problems.Count == 0, "发送中离开：取消请求、清输入框、问答复位为空闲，旧回答不写回（D04）", problems));

            // T44 / Review Focus 2：甲地发问 → 离开 → 马上回甲地，旧请求（超时 2 s）不能出现在新访问里。
            problems = new List<string>();
            qa.mockOutcome = QAPanelController.MockOutcome.Timeout;
            qa.timeoutSeconds = 2;
            region.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            int oldId = shared.Ask(dome.question, QaOrigin.Starter, dome.entryId);
            yield return TourEditorRegression.Seconds(0.2);
            region.Leave("user_leave");
            yield return TourEditorRegression.Frames(1);
            region.Activate("seu_dlt_01", "test");
            int beforeWait = ResearchLog.Mark;
            yield return TourEditorRegression.Seconds(3.0);
            if (qa.State != QAPanelController.QaState.Idle) problems.Add("回到同一地点后问答是 " + qa.State + "（旧请求的结果出现了）");
            foreach (string line in ResearchLog.Since(beforeWait))
                if ((line.Contains("\"type\":\"qa_failed\"") || line.Contains("\"type\":\"qa_answer_returned\"")) && line.Contains("\"requestId\":\"" + oldId + "\""))
                    problems.Add("旧请求 " + oldId + " 在新访问里有结果：" + line);
            report.Add(Line(problems.Count == 0, "T44 甲地发问后离开又回甲地：上一访问的请求不会在新访问里出现（Review Focus 2）", problems));

            saved.Restore();
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunQaLegacy(List<string> report)
        {
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var narration = NarrationManager.Instance;
            if (qa == null || narration == null || LandmarkSelector.Instance == null)
            {
                report.Add(Line(false, "没有会话时发问", new[] { "缺少 QAPanelController / NarrationManager / LandmarkSelector" }));
                yield break;
            }
            var saved = new QaSettings(qa);
            qa.useMockResponse = true;
            qa.mockOutcome = QAPanelController.MockOutcome.Success;
            LandmarkSelector.Instance.Select("seu_dlt_01");
            yield return TourEditorRegression.Frames(2);
            NarrationPlayback.PlayOrResume();
            yield return TourEditorRegression.Seconds(0.5);
            qa.questionInput.text = "测试";
            qa.SendQuestion();
            yield return TourEditorRegression.Frames(2);
            var state = NarrationPlayback.State;
            report.Add(Line(state == NarrationState.Ready && narration.audioSource.time == 0f, "没有会话时发问：StopCurrentMedia 仍然停止讲解（回到开头，旧行为不变）",
                state == NarrationState.Ready ? null : new[] { "讲解是 " + state }));
            yield return TourEditorRegression.Seconds(0.5);
            saved.Restore();
            LandmarkSelector.Instance.Clear();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 5：来源解析与显示；回答实际呈现；已展开

        const string FixturePath = "Assets/Editor/Tour/Fixtures/ragflow_mei_answer.json";
        const string SourcesHeading = "【资料来源】";
        const string NoSources = "【本回答没有引用资料】";

        static List<string> SourceRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            string body = System.IO.File.Exists(FixturePath) ? System.IO.File.ReadAllText(FixturePath) : "";
            if (body.Length == 0)
            {
                lines.Add(Line(false, "来源解析", new[] { "读不到夹具 " + FixturePath }));
                return lines;
            }
            var parsed = RagflowProtocol.Parse(body, 200);
            if (parsed.outcome != RagflowProtocol.Outcome.Answer || parsed.sources.Length != 8) problems.Add("解析：" + parsed.outcome + "，引用 " + parsed.sources.Length + " 条（应为 8）");
            else
            {
                var first = parsed.sources[0];
                if (first.positionsText != "[[2,1,1,1,1]]") problems.Add("positions「" + first.positionsText + "」");
                if (Math.Abs(first.similarity - 0.33202f) > 0.001f) problems.Add("similarity " + first.similarity);
                if (string.IsNullOrEmpty(first.content) || !first.content.Contains("梅庵目前主要作为红色教育基地")) problems.Add("content 没解析出来");
                var distinct = RagflowProtocol.Distinct(parsed.sources);
                if (distinct.Length != 2 || distinct[0].id != "095729773d4bf907" || distinct[1].id != "739c901a5aebfdb3") problems.Add("按片段 id 去重后：" + string.Join(",", distinct.Select(s => s.id).ToArray()));
                var rows = RagflowProtocol.SourceLines(parsed.sources);
                if (rows.Count != 1) problems.Add("合并后 " + rows.Count + " 行（同一文档、同样正文的两个片段应合成一行）");
                else
                {
                    var row = rows[0];
                    if (row.documentName != "mei_10_function.md") problems.Add("文档名 " + row.documentName);
                    if (row.chunkIds != "095729、739c90") problems.Add("片段编号「" + row.chunkIds + "」");
                    int chars = new StringInfo(row.excerpt).LengthInTextElements;
                    if (!row.excerpt.StartsWith("梅庵目前主要作为红色教育基地") || chars > 40) problems.Add("摘录「" + row.excerpt + "」（" + chars + " 字）");
                }
            }
            string block = RagflowProtocol.SourceBlock(parsed.sources);
            if (!block.StartsWith(SourcesHeading + "\n1. mei_10_function.md（片段 095729、739c90）\n「梅庵目前主要作为红色教育基地")) problems.Add("来源文字：" + block);
            if (RagflowProtocol.SourceBlock(new RagflowProtocol.Source[0]) != NoSources || RagflowProtocol.SourceBlock(null) != NoSources) problems.Add("没有引用时不是「" + NoSources + "」");
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FullFontPath);
            if (font != null)
                foreach (char c in block + NoSources)
                    if (!char.IsWhiteSpace(c) && !font.HasCharacter(c, true)) problems.Add("Full 缺字「" + c + "」");
            lines.Add(Line(problems.Count == 0, "来源：解析 content / positions / similarity，按片段 id 去重，同文档同正文合并，摘录 ≤ 40 字，没有引用时如实说明", problems));
            return lines;
        }

        static void SetSources(QAPanelController qa, RagflowProtocol.Source[] sources)
        {
            // 锁定脚本不为测试加接口：用反射调用 LastSources 的私有 setter。
            typeof(QAPanelController).GetProperty("LastSources").GetSetMethod(true).Invoke(qa, new object[] { sources });
        }

        static IEnumerator RunSources(List<string> report)
        {
            StartQaTourSession("P401");
            yield return TourEditorRegression.Frames(3);
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            var shared = SharedQaService.Instance;
            var region = RegionController.Instance;
            var config = ResearchConfig.Load();
            var manager = PanelManager.Instance;
            if (qa == null || view == null || shared == null || region == null || config == null || manager == null || view.speech == null)
            {
                report.Add(Line(false, "来源显示", new[] { "缺少 QAPanelController / QAPanelView / SharedQaService / RegionController / 研究配置 / PanelManager / 朗读组件" }));
                ResearchTestKit.ResetAll();
                yield break;
            }
            var saved = new QaSettings(qa);
            qa.useMockResponse = true;
            qa.mockOutcome = QAPanelController.MockOutcome.Success;
            var fixture = RagflowProtocol.Parse(System.IO.File.ReadAllText(FixturePath), 200).sources;
            region.Activate("seu_mei_01", "test");
            yield return TourEditorRegression.Frames(2);
            var place = ResearchSession.Current.Places.Get("seu_mei_01");

            // 面板关着时回答到达：不算呈现、不算已展开；打开面板显示后才算。
            var problems = new List<string>();
            var qin = config.Starter("mei_qin");
            int qinId = shared.Ask(qin.question, QaOrigin.Starter, qin.entryId);
            yield return TourEditorRegression.Seconds(1.0);
            var qinRecord = shared.Find(qinId);
            if (qa.State != QAPanelController.QaState.Answered || qinRecord == null) problems.Add("回答没到（" + qa.State + "）");
            else
            {
                if (qinRecord.Rendered || place.StarterExpanded.Contains("mei_qin")) problems.Add("面板关着时就算呈现 / 已展开了");
                manager.Open(PanelManager.QaId);
                yield return TourEditorRegression.Seconds(0.4);
                if (!qinRecord.Rendered || !place.StarterExpanded.Contains("mei_qin")) problems.Add("打开面板后：呈现 " + qinRecord.Rendered + "，已展开 " + string.Join(",", place.StarterExpanded.ToArray()));
                if (ResearchLog.Last("qa_answer_rendered") == null || ResearchLog.Last("qa_expanded") == null) problems.Add("没有 qa_answer_rendered / qa_expanded");
            }
            report.Add(Line(problems.Count == 0, "回答实际呈现才记已展开（面板关着时到达的回答，打开面板后才算）", problems));

            // 来源接在回答后面一起分页；朗读不读来源。
            problems = new List<string>();
            var today = config.Starter("mei_today");
            shared.Ask(today.question, QaOrigin.Starter, today.entryId);
            yield return TourEditorRegression.Seconds(1.0);
            SetSources(qa, fixture);
            view.Render();
            yield return TourEditorRegression.Frames(2);
            string all = string.Join("\n", view.Pages.ToArray());
            // 叮东对话问答（2026-10-25）：来源不再接在正文后，改成气泡底部一行「资料：…」
            if (all.Contains(SourcesHeading)) problems.Add("分页里不该再有来源块：" + all);
            if (view.sourceLine == null || !view.sourceLine.gameObject.activeSelf || view.sourceLine.text != QAPanelView.SourceLine(fixture)) problems.Add("来源行：" + (view.sourceLine != null ? view.sourceLine.text : "null") + "（应为 " + QAPanelView.SourceLine(fixture) + "）");
            if (view.speech.Text.Contains("资料来源")) problems.Add("朗读的文字里有来源");
            if (!place.StarterExpanded.Contains("mei_today")) problems.Add("mei_today 没记已展开");
            yield return TourEditorRegression.Frames(1);
            report.Add(Line(problems.Count == 0, "来源显示在气泡底部一行「资料：…」（叮东对话问答起不再接在正文后）；朗读只读回答正文", problems));
            report.AddRange(TourEditorRegression.CheckButtons("A/C 回答与来源", view.transform));
            TourEditorRegression.PanelShot("308_AC_回答与来源_第1页");

            // 没有引用时如实说明。
            SetSources(qa, new RagflowProtocol.Source[0]);
            view.Render();
            yield return TourEditorRegression.Frames(1);
            report.Add(Line(!string.Join("\n", view.Pages.ToArray()).Contains(NoSources) && (view.sourceLine == null || !view.sourceLine.gameObject.activeSelf), "没有引用时不显示来源行，也不写「" + NoSources + "」（叮东对话问答起）"));

            // 自由提问呈现后不记已展开。
            problems = new List<string>();
            int expandedBefore = place.StarterExpanded.Count;
            qa.questionInput.text = "梅庵有多大";
            view.controller.SendQuestion(); // 叮东对话问答（2026-10-25）：没有「发送」了（说完 / 输完自动发送），直接发
            yield return TourEditorRegression.Seconds(1.0);
            if (qa.State != QAPanelController.QaState.Answered) problems.Add("自由提问没回答");
            if (place.StarterExpanded.Count != expandedBefore) problems.Add("自由提问让起始问题已展开变成 " + string.Join(",", place.StarterExpanded.ToArray()));
            report.Add(Line(problems.Count == 0, "自由提问的回答呈现后不记已展开（D05）", problems));

            saved.Restore();
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunSourcesLegacy(List<string> report)
        {
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            if (qa == null || view == null || PanelManager.Instance == null)
            {
                report.Add(Line(false, "没有会话时的回答页", new[] { "缺少 QAPanelController / QAPanelView / PanelManager" }));
                yield break;
            }
            var saved = new QaSettings(qa);
            qa.useMockResponse = true;
            qa.mockOutcome = QAPanelController.MockOutcome.Success;
            LandmarkSelector.Instance.Select("seu_mei_01");
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.3);
            qa.questionInput.text = "测试";
            qa.SendQuestion();
            yield return TourEditorRegression.Seconds(1.0);
            SetSources(qa, RagflowProtocol.Parse(System.IO.File.ReadAllText(FixturePath), 200).sources);
            view.Render();
            yield return TourEditorRegression.Frames(1);
            string all = string.Join("\n", view.Pages.ToArray());
            bool ok = qa.State == QAPanelController.QaState.Answered && !all.Contains(SourcesHeading);
            report.Add(Line(ok, "没有会话时回答页不显示来源（旧行为不变）", ok ? null : new[] { qa.State + "：" + all }));
            SetSources(qa, new RagflowProtocol.Source[0]); // 模拟回答不会清来源：不留给后面的例程
            saved.Restore();
            PanelManager.Instance.CloseCurrent();
            LandmarkSelector.Instance.Clear();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 6：话题按钮、目录视图、D03 合法事件（Play Mode）

        static IEnumerator RunStop(List<string> report)
        {
            StartQaTourSession("P601");
            yield return TourEditorRegression.Frames(3);
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            var prompt = UnityEngine.Object.FindObjectOfType<NarrationResumePrompt>();
            var region = RegionController.Instance;
            var tracker = NarrationTracker.Instance;
            var bar = UnityEngine.Object.FindObjectOfType<TourStatusBar>();
            if (qa == null || view == null || view.speech == null || prompt == null || region == null || tracker == null || bar == null)
            {
                report.Add(Line(false, "统一停止", new[] { "缺少 QAPanelController / QAPanelView / 朗读 / 续播提示条 / RegionController / NarrationTracker / 状态条" }));
                ResearchTestKit.ResetAll();
                yield break;
            }
            var saved = new QaSettings(qa);
            qa.useMockResponse = true;
            region.Activate("seu_qian_01", "test");
            yield return TourEditorRegression.Seconds(0.6); // 让讲解真正播一会儿：位置还是 0 时暂停，NarrationPlayback 会当作没开始
            var place = ResearchSession.Current.Places.Get("seu_qian_01");
            int natural = 0;
            Action<int> onNatural = id => natural++;
            tracker.NaturalEnd += onNatural;

            // 续播提示条显示中点「停止」：提示条收起，讲解停（不是暂停），地点和本站状态都在。
            var problems = new List<string>();
            tracker.PauseFor("test");
            prompt.Offer();
            for (int f = 0; f < 120 && !prompt.IsShowing; f++) yield return TourEditorRegression.Frames(1);
            if (!prompt.IsShowing) problems.Add("续播提示条没出现（前置条件；讲解 " + tracker.State + "，NarrationPlayback " + NarrationPlayback.State + "）");
            place.Add(place.SkippedQuestions, "测试：停止不清本站状态");
            Click(bar.stopButton);
            yield return TourEditorRegression.Frames(3);
            if (prompt.IsShowing) problems.Add("「停止」后续播提示条还在");
            if (tracker.State != NarrationTracker.StateIdle) problems.Add("讲解是 " + tracker.State);
            if (region.CurrentPlaceId != "seu_qian_01" || place.SkippedQuestions.Count != 1) problems.Add("「停止」改了地点或本站状态");
            report.Add(Line(problems.Count == 0, "续播提示条显示中点「停止」：提示条收起、讲解停止，地点和本站状态不变", problems));

            // 朗读中点「停止」：朗读停，回答还在（只取消在途的请求）。
            problems = new List<string>();
            float rate = QAAnswerSpeech.Simulation != null ? QAAnswerSpeech.Simulation.secondsPerChar : 0f;
            if (QAAnswerSpeech.Simulation != null) QAAnswerSpeech.Simulation.secondsPerChar = 0.5f;
            qa.mockOutcome = QAPanelController.MockOutcome.Success;
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.3);
            qa.questionInput.text = "前工院有几层";
            view.controller.SendQuestion(); // 叮东对话问答（2026-10-25）：没有「发送」了（说完 / 输完自动发送），直接发
            yield return TourEditorRegression.Seconds(1.0);
            if (!view.speech.Speaking) problems.Add("朗读没开始（前置条件）");
            ResearchFlow.Instance.OnStopClicked(); // 叮东对话问答（2026-10-25）：对话时状态条隐藏，直接调「停止」按钮的方法
            yield return TourEditorRegression.Frames(3);
            if (QAAnswerSpeech.Simulation != null) QAAnswerSpeech.Simulation.secondsPerChar = rate;
            if (view.speech.Speaking || view.speech.LastStopReason != "停止") problems.Add("朗读：" + view.speech.Speaking + "，停止原因「" + view.speech.LastStopReason + "」");
            if (qa.State != QAPanelController.QaState.Answered) problems.Add("「停止」把已经显示的回答也清掉了（" + qa.State + "）");
            report.Add(Line(problems.Count == 0, "朗读中点「停止」：停朗读，已经显示的回答保留", problems));

            // 讲解播放中点「停止」：讲解停、不触发自然结束（T11）。
            problems = new List<string>();
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            tracker.PlayFromStart("test");
            yield return TourEditorRegression.Frames(2);
            Click(bar.stopButton);
            yield return TourEditorRegression.Seconds(0.5);
            if (tracker.State != NarrationTracker.StateIdle || natural != 0) problems.Add("讲解 " + tracker.State + "，自然结束 " + natural + " 次");
            if (ResearchLog.Count("user_stop") < 3) problems.Add("user_stop 只记了 " + ResearchLog.Count("user_stop") + " 次");
            report.Add(Line(problems.Count == 0, "T11 讲解播放中点「停止」：讲解停止，不算自然结束", problems));

            tracker.NaturalEnd -= onNatural;
            saved.Restore();
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 8：D01 暂停与续播、O1、O2、讲解面板（Q1）、O4（Play Mode）

        static IEnumerator RunPauseResume(List<string> report)
        {
            StartQaTourSession("P701");
            yield return TourEditorRegression.Frames(3);
            var manager = PanelManager.Instance;
            var tracker = NarrationTracker.Instance;
            var region = RegionController.Instance;
            var narration = NarrationManager.Instance;
            var prompt = UnityEngine.Object.FindObjectOfType<NarrationResumePrompt>();
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            var bubble = UnityEngine.Object.FindObjectOfType<AvatarSpeechBubble>(true);
            var progress = TourProgress.Instance;
            if (manager == null || tracker == null || region == null || narration == null || prompt == null || view == null || view.voiceInput == null || bubble == null || progress == null)
            {
                report.Add(Line(false, "讲解暂停与续播", new[] { "缺少 PanelManager / NarrationTracker / RegionController / NarrationManager / 续播提示条 / 问答面板或语音输入 / 字幕气泡 / TourProgress" }));
                ResearchTestKit.ResetAll();
                yield break;
            }
            var qaClose = view.transform.Find("QACloseButton").GetComponent<Button>();
            int natural = 0;
            Action<int> onNatural = id => natural++;
            tracker.NaturalEnd += onNatural;
            string promptOutcome = "";
            Action<string> onOutcome = o => promptOutcome = o;
            NarrationResumePrompt.Outcome += onOutcome;

            // T35：讲解播放中打开问答 → 暂停；关掉 → 续播提示条；点「继续讲解」→ 接着播，播完算自然结束（同一个 playbackId）。
            region.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Seconds(0.5);
            var problems = new List<string>();
            int id = tracker.PlaybackId;
            manager.Open(PanelManager.QaId);
            yield return TourEditorRegression.Frames(3);
            if (tracker.State != NarrationTracker.StatePaused || tracker.PausedBy != "qa_panel" || narration.audioSource.isPlaying) problems.Add("打开问答后讲解是 " + tracker.State + "（" + tracker.PausedBy + "），声源在播 " + narration.audioSource.isPlaying);
            Click(qaClose);
            yield return TourEditorRegression.Seconds(0.5);
            if (!prompt.IsShowing) problems.Add("关掉问答后没出现续播提示条");
            Click(prompt.resumeButton);
            yield return TourEditorRegression.Frames(3);
            if (tracker.State != NarrationTracker.StatePlaying || tracker.PlaybackId != id) problems.Add("继续后讲解是 " + tracker.State + "，playback " + tracker.PlaybackId + "（应为 " + id + "）");
            narration.audioSource.time = narration.audioSource.clip.length - 0.3f;
            yield return TourEditorRegression.Seconds(0.8);
            if (natural != 1) problems.Add("续播后播完：自然结束 " + natural + " 次");
            narration.Stop();
            narration.audioSource.time = 0f;
            report.Add(Line(problems.Count == 0, "T35/D01 讲解中打开问答：暂停（只有一路声音）；关掉后出续播提示条；继续后真实播完仍算自然结束", problems));

            // 不点续播：8 s 后提示条消失，讲解保持暂停（不自动续播）。
            problems = new List<string>();
            tracker.PlayFromStart("test");
            yield return TourEditorRegression.Seconds(0.6); // 让讲解真正播一会儿（位置还是 0 时暂停，NarrationPlayback 当作没开始）
            manager.Open(PanelManager.QaId);
            yield return TourEditorRegression.Frames(3);
            Click(qaClose);
            // 按帧等提示条出现（编辑器不在前台时，帧比挂钟慢，固定秒数靠不住），再从出现那一刻起等 9 s。
            for (int f = 0; f < 120 && !prompt.IsShowing; f++) yield return TourEditorRegression.Frames(1);
            if (!prompt.IsShowing) problems.Add("续播提示条没出现");
            yield return TourEditorRegression.Seconds(9.0);
            if (prompt.IsShowing || promptOutcome != "timeout") problems.Add("8 s 后：提示条 " + prompt.IsShowing + "，结果 " + promptOutcome);
            if (tracker.State != NarrationTracker.StatePaused) problems.Add("提示条消失后讲解是 " + tracker.State + "（不应自动续播）");
            if (ResearchLog.Last("resume_prompt_timeout") == null) problems.Add("没有记 resume_prompt_timeout");
            report.Add(Line(problems.Count == 0, "续播提示条 8 s 不点自动消失，讲解保持暂停、不自动续播", problems));

            // 语音输入开始时讲解在播 → 暂停（原因 voice_input）。
            problems = new List<string>();
            manager.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.3);
            tracker.ResumeFrom("test"); // 人为让讲解在问答面板开着时播放，测语音输入这条路径
            yield return TourEditorRegression.Frames(2);
            view.voiceInput.OnVoiceButtonClicked();
            yield return TourEditorRegression.Frames(3);
            if (tracker.State != NarrationTracker.StatePaused || tracker.PausedBy != "voice_input") problems.Add("语音输入开始后讲解是 " + tracker.State + "（" + tracker.PausedBy + "）");
            view.voiceInput.Cancel();
            report.Add(Line(problems.Count == 0, "D01 语音输入开始时暂停讲解", problems));

            // 离开当前地点时不出续播提示条。
            problems = new List<string>();
            region.Leave("user_leave");
            yield return TourEditorRegression.Seconds(0.6);
            if (prompt.IsShowing) problems.Add("离开后出现了续播提示条");
            report.Add(Line(problems.Count == 0, "离开当前地点时不出续播提示条", problems));

            // O1：讲解面板开着时播完 → 系统收起面板（原因 auto_narration_end，不算主动关闭）。
            problems = new List<string>();
            region.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            string closeReason = null;
            Action<string, string> onClose = (pid, reason) => { if (pid == PanelManager.NarrationId) closeReason = reason; };
            PanelManager.PanelClosed += onClose;
            manager.Open(PanelManager.NarrationId);
            yield return TourEditorRegression.Seconds(0.3);
            if (tracker.State != NarrationTracker.StatePlaying) problems.Add("打开讲解面板后讲解是 " + tracker.State);
            narration.audioSource.time = narration.audioSource.clip.length - 0.3f;
            yield return TourEditorRegression.Seconds(1.0);
            PanelManager.PanelClosed -= onClose;
            if (manager.CurrentId != "" || closeReason != "auto_narration_end") problems.Add("播完后面板「" + manager.CurrentId + "」，关闭原因 " + closeReason);
            if (ResearchLog.Last("narration_panel_auto_closed") == null) problems.Add("没有记 narration_panel_auto_closed");
            narration.audioSource.time = 0f;
            report.Add(Line(problems.Count == 0, "O1 讲解面板开着时播完：系统收起面板（auto_narration_end，不是游客主动关闭）", problems));

            // Q1（用户 2026-10-16 确认）：导览会话里关掉讲解面板不停讲解。
            problems = new List<string>();
            tracker.PlayFromStart("test");
            yield return TourEditorRegression.Frames(2);
            manager.Open(PanelManager.NarrationId);
            yield return TourEditorRegression.Seconds(0.3);
            var narrationClose = UnityEngine.Object.FindObjectOfType<NarrationPlayerUI>(true).GetComponentsInChildren<Button>(true).First(b => b.name == "NarrationCloseButton");
            Click(narrationClose);
            yield return TourEditorRegression.Seconds(0.5);
            if (tracker.State != NarrationTracker.StatePlaying) problems.Add("关掉讲解面板后讲解是 " + tracker.State + "（导览会话里应继续播）");
            report.Add(Line(problems.Count == 0, "Q1 导览会话里关掉讲解面板：讲解继续在后台播放（停讲解用状态条「停止」）", problems));

            // O2：讲解在后台播放（没有面板）时数字人气泡显示字幕；字幕关掉时不显示。
            problems = new List<string>();
            yield return TourEditorRegression.Seconds(1.0);
            if (!bubble.Visible || string.IsNullOrEmpty(bubble.ShownText)) problems.Add("后台播放时气泡没有字幕");
            TourSettings.SubtitlesOn = false;
            yield return TourEditorRegression.Frames(3);
            if (bubble.Visible) problems.Add("字幕关掉后气泡还在");
            TourSettings.SubtitlesOn = true;
            report.Add(Line(problems.Count == 0, "O2 讲解在后台播放时数字人气泡显示字幕；设置里关掉字幕就不显示", problems));

            // O4：导览会话里集齐 4 站不自动弹完成总结；进度页仍能打开总结。
            problems = new List<string>();
            narration.Stop();
            var mark = typeof(TourProgress).GetMethod("MarkVisited", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            foreach (string pid in PlaceIds)
            {
                var landmark = progress.Get(pid);
                if (landmark != null && !landmark.visited) mark.Invoke(progress, new object[] { landmark, "tracked" });
            }
            yield return TourEditorRegression.Seconds(4.0);
            if (!progress.AllVisited) problems.Add("没集齐（前置条件）");
            if (manager.CurrentId == PanelManager.SummaryId) problems.Add("自动弹出了完成总结");
            manager.Open(PanelManager.SummaryId);
            yield return TourEditorRegression.Frames(2);
            if (manager.CurrentId != PanelManager.SummaryId) problems.Add("手动打不开总结");
            manager.CloseCurrent();
            report.Add(Line(problems.Count == 0, "O4 导览会话里集齐 4 站不自动弹完成总结，仍可手动打开", problems));

            tracker.NaturalEnd -= onNatural;
            NarrationResumePrompt.Outcome -= onOutcome;
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);

            // 没有会话时：关掉讲解面板仍然停讲解（v13b 的行为不变）。
            problems = new List<string>();
            LandmarkSelector.Instance.Select("seu_dlt_01");
            yield return TourEditorRegression.Frames(2);
            int stops = NarrationPlayerUI.StopOnLeaveCount;
            manager.Open(PanelManager.NarrationId);
            yield return TourEditorRegression.Seconds(0.5);
            manager.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.5);
            if (NarrationPlayback.State == NarrationState.Playing || NarrationPlayerUI.StopOnLeaveCount != stops + 1) problems.Add("讲解 " + NarrationPlayback.State + "，StopOnLeaveCount 从 " + stops + " 到 " + NarrationPlayerUI.StopOnLeaveCount);
            report.Add(Line(problems.Count == 0, "没有会话时关掉讲解面板仍停讲解（旧行为不变）", problems));
            LandmarkSelector.Instance.Clear();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 任务 9：事件日志落盘、快照、中断标记

        static List<string> LogRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            if (ResearchLog.Escape("a\"b\\c\n中\t") != "a\\\"b\\\\c\\n中\\t") problems.Add("转义：" + ResearchLog.Escape("a\"b\\c\n中\t"));

            var savedClock = ResearchClock.Current;
            var savedRoot = ResearchLog.RootOverride;
            ResearchLog.RootOverride = ResearchTestKit.TestLogRoot;
            var fake = new FakeClock { Now = 100 };
            ResearchClock.Current = fake;
            var go = EditorUtility.CreateGameObjectWithHideFlags("TestQa", HideFlags.HideAndDontSave); // 不进场景、不弄脏场景
            try
            {
                if (ResearchSession.Current != null) ResearchSession.Current.End("test_reset");
                var session = ResearchSession.Start(TourMode.C, "P900");
                fake.Advance(2.5);
                ResearchLog.Write("test_event", "k", "v");
                string line = ResearchLog.Last("test_event");
                if (line == null || !line.Contains("\"elapsedMs\":2500") || !line.Contains("\"k\":\"v\"")) problems.Add("elapsedMs / 字段：" + line);

                // 快照不含 Key：用一个临时的问答控制器（Key 只在内存里）。
                var qa = go.AddComponent<QAPanelController>();
                qa.ApiKey = "sk-TESTKEY-0123456789";
                qa.qaApiUrl = "http://10.0.0.8:9380";
                qa.ragflowChatId = "chat-test";
                qa.protocol = QAPanelController.QaProtocol.Ragflow;
                string snapshot = ResearchLog.SnapshotJson(session, qa, null);
                if (snapshot.Contains("sk-TESTKEY")) problems.Add("快照里出现了 API Key");
                var config = ResearchConfig.Load();
                if (config == null || !snapshot.Contains(config.Sha256)) problems.Add("快照里没有配置的 SHA-256");
                foreach (string key in new[] { "\"sessionId\"", "\"condition\":\"C\"", "\"contentStatus\"", "\"starterDelaySeconds\":5", "\"chatId\":\"chat-test\"", "\"host\":\"10.0.0.8:9380\"", "\"assistant\":{\"status\":\"pending\"" })
                    if (!snapshot.Contains(key)) problems.Add("快照缺 " + key);
                string withAssistant = ResearchLog.SnapshotJson(session, qa, "{\"status\":\"ok\",\"llm_id\":\"x\"}");
                if (!withAssistant.Contains("\"assistant\":{\"status\":\"ok\",\"llm_id\":\"x\"}")) problems.Add("助手配置没写进快照");
                session.End("test");
            }
            catch (Exception e)
            {
                problems.Add("异常：" + e.GetType().Name + " " + e.Message);
            }
            finally
            {
                if (ResearchSession.Current != null) ResearchSession.Current.End("test_reset");
                UnityEngine.Object.DestroyImmediate(go);
                ResearchClock.Current = savedClock;
                ResearchLog.RootOverride = savedRoot;
            }
            lines.Add(Line(problems.Count == 0, "日志：JSON 转义、单调时间 elapsedMs、快照有配置 SHA-256 和问答设置但不含 API Key、助手配置写进快照", problems));
            return lines;
        }

        [Serializable]
        sealed class LogProbe
        {
            public int seq = -1;
            public string type;
            public string sessionId;
            public string reason;
        }

        static List<LogProbe> ReadEvents(string sessionId, List<string> problems)
        {
            var list = new List<LogProbe>();
            string path = System.IO.Path.Combine(ResearchTestKit.TestLogRoot, sessionId, "events.jsonl");
            if (!System.IO.File.Exists(path)) { problems.Add("没有 " + path); return list; }
            var bytes = System.IO.File.ReadAllBytes(path);
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) problems.Add("events.jsonl 带 BOM");
            foreach (string raw in System.Text.Encoding.UTF8.GetString(bytes).Split('\n'))
            {
                if (raw.Length == 0) continue;
                if (raw.Contains("\r")) problems.Add("events.jsonl 有 CR");
                try { list.Add(JsonUtility.FromJson<LogProbe>(raw)); }
                catch (Exception e) { problems.Add("不是合法 JSON：" + raw + "（" + e.Message + "）"); }
            }
            return list;
        }

        static IEnumerator RunLogFile(List<string> report)
        {
            StartTourSession(TourMode.C, "P801");
            // A/B/C：问句原文只在「额外内容保存」同意时记——这里换成同意的会话（logQuestionText 全局开关已删除）。
            ResearchFlow.Instance.EndSession("test_reset");
            ResearchFlow.Instance.StartSession(TourMode.C, "P801", new SessionOptions { ExtraConsent = true });
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Frames(3);
            var session = ResearchSession.Current;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            var region = RegionController.Instance;
            var manager = PanelManager.Instance;
            var narration = NarrationManager.Instance;
            var config = ResearchConfig.Load();
            if (session == null || qa == null || view == null || region == null || manager == null || narration == null || config == null)
            {
                report.Add(Line(false, "日志落盘", new[] { "缺少会话 / 问答 / 区域 / 面板 / 讲解 / 配置" }));
                ResearchTestKit.ResetAll();
                yield break;
            }
            var saved = new QaSettings(qa);
            qa.useMockResponse = true;
            qa.mockOutcome = QAPanelController.MockOutcome.Success;
            string id = session.SessionId;

            // 一次完整参观：选大礼堂 → 播完 → 提问 → 关闭 → 离开 → 选梅庵 → 停止 → 自由提问（同意记原文）→ 结束。（A/B/C：话题目录已删除，改为自由提问）
            region.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            narration.audioSource.time = narration.audioSource.clip.length - 0.3f;
            yield return TourEditorRegression.Seconds(0.8);
            narration.audioSource.time = 0f;
            manager.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            qa.questionInput.text = "大礼堂的穹顶有什么特点";
            view.controller.SendQuestion(); // 叮东对话问答（2026-10-25）：没有「发送」了（说完 / 输完自动发送），直接发
            yield return TourEditorRegression.Seconds(1.0);
            manager.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.5);
            region.Leave("user_leave");
            yield return TourEditorRegression.Frames(2);
            region.Activate("seu_mei_01", "test");
            yield return TourEditorRegression.Seconds(0.5);
            ResearchFlow.Instance.OnStopClicked();
            manager.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            qa.questionInput.text = "梅庵现在开放吗";
            view.controller.SendQuestion(); // 叮东对话问答（2026-10-25）：没有「发送」了（说完 / 输完自动发送），直接发
            yield return TourEditorRegression.Seconds(1.0);
            manager.CloseCurrent();
            ResearchFlow.Instance.EndSession("user_end");
            yield return TourEditorRegression.Frames(2);

            var problems = new List<string>();
            var events = ReadEvents(id, problems);
            for (int i = 0; i < events.Count; i++)
            {
                if (events[i].seq != i + 1) { problems.Add("seq 不连续：第 " + (i + 1) + " 行是 " + events[i].seq); break; }
                if (events[i].sessionId != id) { problems.Add("第 " + (i + 1) + " 行 sessionId " + events[i].sessionId); break; }
            }
            var order = new[] { "session_start", "region_enter", "narration_start", "narration_natural_end", "qa_request", "qa_answer_rendered",
                "round_end", "region_exit", "region_enter", "user_stop", "qa_request", "session_end" };
            int pos = 0;
            foreach (var e in events) if (pos < order.Length && e.type == order[pos]) pos++;
            if (pos < order.Length) problems.Add("事件顺序在「" + order[pos] + "」处对不上：" + string.Join(",", events.Select(e => e.type).ToArray()));
            string dir = System.IO.Path.Combine(ResearchTestKit.TestLogRoot, id);
            string snapshot = System.IO.File.Exists(System.IO.Path.Combine(dir, "snapshot.json")) ? System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "snapshot.json")) : "";
            if (!snapshot.Contains(config.Sha256)) problems.Add("snapshot.json 没有配置 SHA-256");
            int assistantLines = events.Count(e => e.type == "assistant_config");
            if (assistantLines != 1) problems.Add("assistant_config 记了 " + assistantLines + " 次（离线测试只应开始时 1 次，不重试）");
            if (!System.IO.File.Exists(System.IO.Path.Combine(dir, "ended.flag"))) problems.Add("没有 ended.flag");
            string eventsPath = System.IO.Path.Combine(dir, "events.jsonl");
            string text = System.IO.File.Exists(eventsPath) ? System.IO.File.ReadAllText(eventsPath) : "";
            if (!text.Contains("\"text\":\"梅庵现在开放吗\"")) problems.Add("同意时自由提问没记原文");
            report.Add(Line(problems.Count == 0, "日志落盘：一次完整参观写进 events.jsonl（UTF-8 无 BOM、LF、每行合法 JSON、seq 连续、同一 sessionId、顺序与操作一致）；snapshot.json、ended.flag", problems));
            saved.Restore();
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunInterrupted(List<string> report)
        {
            StartTourSession(TourMode.A, "P802");
            yield return TourEditorRegression.Frames(3);
            var session = ResearchSession.Current;
            var flow = ResearchFlow.Instance;
            if (session == null || flow == null || RegionController.Instance == null)
            {
                report.Add(Line(false, "中断标记", new[] { "缺少会话 / ResearchFlow / RegionController" }));
                ResearchTestKit.ResetAll();
                yield break;
            }
            string id = session.SessionId;
            RegionController.Instance.Activate("seu_door_01", "test");
            yield return TourEditorRegression.Frames(2);
            // 模拟杀进程：不调用 End，直接丢掉会话（已写的记录留在磁盘上）。
            ResearchSession.AbandonForTests();
            var problems = new List<string>();
            var before = ReadEvents(id, problems);
            var marked = flow.MarkInterruptedSessions();
            var after = ReadEvents(id, problems);
            if (!marked.Contains(id)) problems.Add("没有把 " + id + " 记为中断（" + string.Join(",", marked.ToArray()) + "）");
            if (after.Count != before.Count + 1 || after.Count == 0 || after[after.Count - 1].type != "session_interrupted") problems.Add("中断后的最后一行不是 session_interrupted（" + before.Count + " → " + after.Count + "）");
            for (int i = 0; i < before.Count && i < after.Count; i++)
                if (before[i].type != after[i].type) { problems.Add("中断标记改动了已有的记录"); break; }
            if (!System.IO.File.Exists(System.IO.Path.Combine(ResearchTestKit.TestLogRoot, id, "ended.flag"))) problems.Add("没有写 ended.flag");
            if (flow.MarkInterruptedSessions().Contains(id)) problems.Add("第二次又标了一次");
            flow.ShowStartPage();
            yield return TourEditorRegression.Frames(2);
            if (flow.startPanel.statusText == null || !flow.startPanel.statusText.text.Contains("P802")) problems.Add("开始页没有提示中断：" + (flow.startPanel.statusText != null ? flow.startPanel.statusText.text : "null"));
            var footer = flow.startPanel.transform.Find("StartFooter");
            var footerText = footer != null ? footer.GetComponent<TMPro.TextMeshProUGUI>() : null;
            if (footerText == null || footerText.text.Contains("adb")) problems.Add("开始页底部不应再有导出命令（上线前清理 2026-10-19）");
            report.Add(Line(problems.Count == 0, "上次没正常结束的会话在下次启动时补一行 session_interrupted，已写的记录都在，开始页提示中断（导出命令已按上线前清理去掉）（Review Focus 5）", problems));
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        const string ChatFixturePath = "Assets/Editor/Tour/Fixtures/ragflow_chat_ar.json";

        static List<string> AssistantRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            string body = System.IO.File.Exists(ChatFixturePath) ? System.IO.File.ReadAllText(ChatFixturePath) : "";
            if (body.Length == 0) problems.Add("读不到夹具 " + ChatFixturePath);
            else
            {
                string json = AssistantSnapshot.Describe(body);
                foreach (string key in new[] { "\"status\":\"ok\"", "\"llm_id\":\"00000000000000000000000000000001\"", "\"similarity_threshold\":0.2", "\"vector_similarity_weight\":0.3",
                    "\"top_n\":8", "\"top_k\":1024", "\"update_date\":\"2026-10-08T20:42:57+08:00\"", "\"kb_names\":[\"seu_qian_01\",\"seu_mei_01\",\"seu_dlt_01\",\"seu_gate_01\",\"seu_global\"]", "知识库中未找到您要的答案" })
                    if (!json.Contains(key)) problems.Add("助手配置缺 " + key + "：" + json);
                if (json.Contains("tenant_id") || json.Contains("Bearer")) problems.Add("助手配置里有不该存的字段");
            }
            if (!AssistantSnapshot.Describe("{\"code\":401,\"message\":\"Invalid access token\"}").StartsWith("{\"status\":\"unavailable\"")) problems.Add("错误返回没有记成 unavailable");
            lines.Add(Line(problems.Count == 0, "助手配置快照：从 chats 接口取 llm_id、系统提示词、阈值、权重、top_n / top_k、知识库名、更新时间（10-08 真实返回）；出错记 unavailable", problems));
            return lines;
        }

        // ---------------------------------------------------------------- 任务 12：C 组调度器、邀请卡、控制、限制提示条

        /// <summary>换成假时钟（从当前时刻接着走），返回它。</summary>
        static FakeClock UseFakeClock()
        {
            var fake = new FakeClock { Now = ResearchClock.Now };
            ResearchClock.Current = fake;
            return fake;
        }

        static string LastLine(string type)
        {
            return ResearchLog.Last(type) ?? "";
        }

        static InvitationControls LimitBar()
        {
            return UnityEngine.Object.FindObjectOfType<InvitationControls>(true);
        }

        /// <summary>在当前地点做一次自由提问（模拟回答）并主动关闭面板：产生 qa_closed 合法事件。调用前后各等 0.4 / 1.0 s。</summary>
        static void SendFreeQuestion(QAPanelController qa, QAPanelView view, string text)
        {
            qa.questionInput.text = text;
            view.controller.SendQuestion(); // 叮东对话问答（2026-10-25）：没有「发送」了（说完 / 输完自动发送），直接发
        }

        static List<string> LinesOfSession(string sessionId)
        {
            string key = "\"sessionId\":\"" + sessionId + "\"";
            return ResearchLog.Recent.Where(l => l.Contains(key)).ToList();
        }

        static IEnumerator RunAbnormalBackground(List<string> report)
        {
            StartTourSession(TourMode.C, "P951");
            var fake = UseFakeClock();
            yield return TourEditorRegression.Frames(3);
            var flow = ResearchFlow.Instance;
            var support = SupportController.Instance;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            var narration = NarrationManager.Instance;
            var tracker = NarrationTracker.Instance;
            var session = ResearchSession.Current;
            if (flow == null || support == null || support.card == null || qa == null || view == null || narration == null || tracker == null || session == null)
            {
                report.Add(Line(false, "进后台", new[] { "缺少流程 / 提问支持 / 卡片 / 问答 / 讲解 / 会话" }));
                ResearchTestKit.ResetAll();
                yield break;
            }
            var card = support.card;
            var saved = new QaSettings(qa);
            qa.useMockResponse = true;
            qa.mockOutcome = QAPanelController.MockOutcome.Success;
            int start = ResearchLog.Mark;

            // T36（A/B/C）：卡片显示中进后台 → 收起（not_interactive）；回前台不产生机会、不出卡
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            narration.audioSource.time = narration.audioSource.clip.length - 0.3f;
            yield return TourEditorRegression.Seconds(0.8);
            fake.Now = support.PendingStarterDue;
            yield return TourEditorRegression.Frames(2);
            var problems = new List<string>();
            if (!card.Showing) problems.Add("没有出卡：" + LastLine("support_display_check"));
            flow.SimulatePause(true);
            if (card.Showing || card.LastReason != SupportRules.NotInteractive) problems.Add("进后台应收起卡片（not_interactive）：" + card.LastReason);
            if (LastLine("app_background").Length == 0) problems.Add("没记 app_background");
            int opportunities = CountSince(start, "support_opportunity");
            fake.Advance(40.0);
            flow.SimulatePause(false);
            yield return TourEditorRegression.Frames(3);
            if (LastLine("app_foreground").Length == 0) problems.Add("没记 app_foreground");
            if (card.Showing || CountSince(start, "support_opportunity") != opportunities || support.HasPendingStarter) problems.Add("回前台不应产生机会、不应出卡");
            report.Add(Line(problems.Count == 0, "进后台（T36、D09）：卡片显示中进后台 → 收起（not_interactive）；回前台不产生机会、不出卡", problems));

            // D09：回答呈现后进后台再回来、用户关闭 → 不算合法事件
            problems = new List<string>();
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            SendFreeQuestion(qa, view, "大礼堂能坐多少人");
            yield return TourEditorRegression.Seconds(1.0);
            int roundsBefore = CountSince(start, "round_end");
            flow.SimulatePause(true);
            flow.SimulatePause(false);
            PanelManager.Instance.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.5);
            if (CountSince(start, "round_end") != roundsBefore) problems.Add("进过后台的回答关闭不应算本轮结束：" + LastLine("round_end"));

            report.Add(Line(problems.Count == 0, "进后台（D09）：回答呈现后进后台再回来、用户关闭 → 不算本轮结束", problems));

            // T36：讲解在播时进后台 → 暂停；回前台 → 续播提示条出现、讲解保持暂停
            problems = new List<string>();
            tracker.PlayFromStart("test");
            yield return TourEditorRegression.Frames(3);
            flow.SimulatePause(true);
            if (tracker.State != NarrationTracker.StatePaused || tracker.PausedBy != NarrationPauseCoordinator.PausedByApp) problems.Add("进后台应暂停讲解：" + tracker.State + " / " + tracker.PausedBy);
            flow.SimulatePause(false);
            yield return TourEditorRegression.Frames(3);
            if (!NarrationResumePrompt.Showing) problems.Add("回前台应出续播提示条");
            if (tracker.State != NarrationTracker.StatePaused) problems.Add("回前台不应自动续播：" + tracker.State);
            report.Add(Line(problems.Count == 0, "进后台（T36）：讲解在播时进后台 → 暂停；回前台 → 续播提示条出现，讲解保持暂停（不自动续播、不伪造自然结束）", problems));
            saved.Restore();
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunAbnormalLate(List<string> report)
        {
            StartTourSession(TourMode.C, "P952");
            var fake = UseFakeClock();
            yield return TourEditorRegression.Frames(3);
            var flow = ResearchFlow.Instance;
            var scheduler = SupportController.Instance;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            var region = RegionController.Instance;
            if (flow == null || scheduler == null || qa == null || view == null || region == null)
            {
                report.Add(Line(false, "迟到丢弃", new[] { "缺少流程 / 提问支持 / 问答 / 区域" }));
                ResearchTestKit.ResetAll();
                yield break;
            }
            var saved = new QaSettings(qa);
            qa.useMockResponse = true;
            qa.mockOutcome = QAPanelController.MockOutcome.Timeout;
            qa.timeoutSeconds = 30;
            int start = ResearchLog.Mark;

            // T37：后台期间离开 → 回前台后旧请求不呈现
            region.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            SendFreeQuestion(qa, view, "大礼堂能坐多少人");
            yield return TourEditorRegression.Frames(2);
            var problems = new List<string>();
            string r1 = qa.RequestSerial.ToString();
            if (qa.State != QAPanelController.QaState.Sending) problems.Add("请求没在发送中：" + qa.State);
            flow.SimulatePause(true);
            region.Leave("user_leave");
            flow.SimulatePause(false);
            yield return TourEditorRegression.Seconds(0.5);
            if (qa.State != QAPanelController.QaState.Idle) problems.Add("离开后问答应回到空闲：" + qa.State);
            bool dropped = ResearchLog.Since(start).Any(l => l.Contains("\"requestId\":\"" + r1 + "\"") && (l.Contains("\"type\":\"qa_cancelled\"") || l.Contains("\"type\":\"qa_late_drop\"")));
            bool rendered = ResearchLog.Since(start).Any(l => l.Contains("\"requestId\":\"" + r1 + "\"") && l.Contains("\"type\":\"qa_answer_rendered\""));
            if (!dropped || rendered) problems.Add("旧请求应被取消或丢弃、不呈现：dropped=" + dropped + " rendered=" + rendered);
            report.Add(Line(problems.Count == 0, "迟到丢弃（T37）：后台期间离开，回前台后旧请求不呈现（qa_cancelled / qa_late_drop）", problems));

            // T06 / T44：甲地请求在切到乙地后不呈现；乙地没有卡；回甲地也没有
            problems = new List<string>();
            region.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            SendFreeQuestion(qa, view, "大礼堂什么时候建的");
            yield return TourEditorRegression.Frames(2);
            string r2 = qa.RequestSerial.ToString();
            region.Leave("user_leave");
            yield return TourEditorRegression.Frames(2);
            region.Activate("seu_mei_01", "test");
            yield return TourEditorRegression.Frames(2);
            fake.Advance(6.0);
            yield return TourEditorRegression.Seconds(0.5);
            if (scheduler.card != null && scheduler.card.Showing) problems.Add("乙地不应出卡");
            if (qa.State != QAPanelController.QaState.Idle) problems.Add("乙地问答应空闲：" + qa.State);
            region.Leave("user_leave");
            yield return TourEditorRegression.Frames(2);
            region.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Seconds(0.5);
            if (qa.State != QAPanelController.QaState.Idle) problems.Add("回甲地问答应空闲：" + qa.State);
            if (ResearchLog.Since(start).Any(l => l.Contains("\"requestId\":\"" + r2 + "\"") && l.Contains("\"type\":\"qa_answer_rendered\""))) problems.Add("甲地旧请求的回答呈现了");
            report.Add(Line(problems.Count == 0, "迟到丢弃（T06、T44）：甲地请求在切到乙地后不呈现，乙地没有卡；回到甲地也不复活旧访问的结果", problems));
            saved.Restore();
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        static IEnumerator RunAbnormalOldSession(List<string> report)
        {
            StartTourSession(TourMode.C, "P953");
            yield return TourEditorRegression.Frames(3);
            var flow = ResearchFlow.Instance;
            var qa = UnityEngine.Object.FindObjectOfType<QAPanelController>(true);
            var view = UnityEngine.Object.FindObjectOfType<QAPanelView>(true);
            var session1 = ResearchSession.Current;
            if (flow == null || qa == null || view == null || session1 == null || RegionController.Instance == null)
            {
                report.Add(Line(false, "旧会话结果", new[] { "缺少流程 / 问答 / 会话 / 区域" }));
                ResearchTestKit.ResetAll();
                yield break;
            }
            var saved = new QaSettings(qa);
            qa.useMockResponse = true;
            qa.mockOutcome = QAPanelController.MockOutcome.Timeout;
            qa.timeoutSeconds = 2;
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Frames(2);
            PanelManager.Instance.Open(PanelManager.QaId);
            yield return TourEditorRegression.Seconds(0.4);
            SendFreeQuestion(qa, view, "大礼堂能坐多少人");
            yield return TourEditorRegression.Frames(2);
            string r1 = qa.RequestSerial.ToString();
            string s1 = session1.SessionId;
            flow.EndSession("user_end");
            flow.StartSession(TourMode.C, "P954");
            if (PanelManager.Instance != null) PanelManager.Instance.CloseCurrent();
            var session2 = ResearchSession.Current;
            RegionController.Instance.Activate("seu_dlt_01", "test");
            yield return TourEditorRegression.Seconds(3.0);
            var problems = new List<string>();
            if (session2 == null || session2.SessionId == s1) problems.Add("没有开出会话 2");
            if (qa.State != QAPanelController.QaState.Idle) problems.Add("会话 2 的问答应空闲：" + qa.State);
            if (session2 != null && LinesOfSession(session2.SessionId).Any(l => l.Contains("\"requestId\":\"" + r1 + "\""))) problems.Add("会话 2 的日志里出现了会话 1 的请求 " + r1);
            if (!LinesOfSession(s1).Any(l => l.Contains("\"type\":\"qa_cancelled\"") && l.Contains("\"requestId\":\"" + r1 + "\"") && l.Contains("\"reason\":\"end_session\""))) problems.Add("会话 1 的日志里应有 qa_cancelled(end_session)");
            report.Add(Line(problems.Count == 0, "旧会话结果（T38、Review Focus 4）：会话 1 发出请求后立即结束、开会话 2 选同一地点 → 会话 2 问答空闲、日志里没有会话 1 的请求；会话 1 记 qa_cancelled(end_session)", problems));
            saved.Restore();
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 阶段 7：开始页防错（分组表、重复编号、问答服务器状态）

        /// <summary>回归用的分组表（A/B/C 三组格式，2026-10-17：两个 6 人正式区组 + 一个 8 人预试区组；资源里的正式表不动）。P007 是 C（第 2 区组）、P001 是 A、P902 是 C。</summary>
        const string TestAllocationJson = "{\"version\":2,\"seed\":\"test\",\"groups\":\"ABC\",\"blockSizes\":[3,6],\"pilotMix\":\"A2B2C4\",\"codeWidth\":3,\"generated\":\"2026-10-17\",\"generator\":\"test\",\"entries\":[{\"code\":\"P001\",\"condition\":\"A\",\"block\":1,\"order\":1,\"pilot\":false},{\"code\":\"P002\",\"condition\":\"C\",\"block\":1,\"order\":2,\"pilot\":false},{\"code\":\"P003\",\"condition\":\"C\",\"block\":1,\"order\":3,\"pilot\":false},{\"code\":\"P004\",\"condition\":\"A\",\"block\":1,\"order\":4,\"pilot\":false},{\"code\":\"P005\",\"condition\":\"B\",\"block\":1,\"order\":5,\"pilot\":false},{\"code\":\"P006\",\"condition\":\"B\",\"block\":1,\"order\":6,\"pilot\":false},{\"code\":\"P007\",\"condition\":\"C\",\"block\":2,\"order\":1,\"pilot\":false},{\"code\":\"P008\",\"condition\":\"C\",\"block\":2,\"order\":2,\"pilot\":false},{\"code\":\"P009\",\"condition\":\"A\",\"block\":2,\"order\":3,\"pilot\":false},{\"code\":\"P010\",\"condition\":\"A\",\"block\":2,\"order\":4,\"pilot\":false},{\"code\":\"P011\",\"condition\":\"B\",\"block\":2,\"order\":5,\"pilot\":false},{\"code\":\"P012\",\"condition\":\"B\",\"block\":2,\"order\":6,\"pilot\":false},{\"code\":\"P901\",\"condition\":\"C\",\"block\":3,\"order\":1,\"pilot\":true},{\"code\":\"P902\",\"condition\":\"C\",\"block\":3,\"order\":2,\"pilot\":true},{\"code\":\"P903\",\"condition\":\"A\",\"block\":3,\"order\":3,\"pilot\":true},{\"code\":\"P904\",\"condition\":\"A\",\"block\":3,\"order\":4,\"pilot\":true},{\"code\":\"P905\",\"condition\":\"B\",\"block\":3,\"order\":5,\"pilot\":true},{\"code\":\"P906\",\"condition\":\"B\",\"block\":3,\"order\":6,\"pilot\":true},{\"code\":\"P907\",\"condition\":\"C\",\"block\":3,\"order\":7,\"pilot\":true},{\"code\":\"P908\",\"condition\":\"C\",\"block\":3,\"order\":8,\"pilot\":true}]}";
        const string TestAllocationSha = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        const string TestRangesText = "P001～P012、P901～P908";
        const string TestApiKey = "test-key-not-real-7f3a";

        static ResearchAllocation TestAllocation()
        {
            return ResearchAllocation.FromJson(TestAllocationJson, TestAllocationSha);
        }

        /// <summary>开始页例程用的空日志目录（每次新建，免得以前的回归留下的同编号会话变成「重复编号」）。</summary>
        static string FreshStartRoot()
        {
            return "Library/TourResearchTestStart/" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
        }

        /// <summary>在日志目录里放一个假的已有会话（snapshot.json；endedFlag 为 null 时不写 ended.flag）。</summary>
        static void FakeSession(string root, string sessionId, string participant, string condition, string endedFlag)
        {
            string dir = System.IO.Path.Combine(root, sessionId);
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, ResearchLog.SnapshotFile),
                "{\"sessionId\":\"" + sessionId + "\",\"participant\":\"" + participant + "\",\"condition\":\"" + condition + "\",\"app\":{}}\n");
            if (endedFlag != null) System.IO.File.WriteAllText(System.IO.Path.Combine(dir, ResearchLog.EndedFlag), endedFlag);
        }

        /// <summary>Full 字体里缺的字（先去掉 TMP 富文本标签）。</summary>
        static List<string> MissingGlyphs(IEnumerable<string> texts)
        {
            var missing = new List<string>();
            var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FullFontPath);
            if (font == null) { missing.Add("找不到 " + FullFontPath); return missing; }
            foreach (string raw in texts)
                foreach (char c in System.Text.RegularExpressions.Regex.Replace(raw ?? "", "<[^>]+>", ""))
                    if (!char.IsWhiteSpace(c) && !font.HasCharacter(c, true) && !missing.Contains("「" + c + "」")) missing.Add("「" + c + "」");
            return missing;
        }

        static List<string> AllocationRules()
        {
            var lines = new List<string>();
            var asset = Resources.Load<TextAsset>(ResearchAllocation.ResourcePath);
            if (asset == null)
            {
                lines.Add(Line(false, "分组表存在（Resources/Research/allocation.json）", new[] { "找不到" }));
                return lines;
            }
            var saved = ResearchAllocation.TestOverride;
            ResearchAllocation.TestOverride = null;
            var problems = new List<string>();
            try
            {
                var table = ResearchAllocation.Load();
                if (table == null || table.Data == null)
                {
                    lines.Add(Line(false, "分组表能读出来", new[] { "Load() 返回空" }));
                    return lines;
                }
                problems.AddRange(table.Validate());
                var entries = table.Data.entries ?? new AllocationEntry[0];
                // A/B/C（2026-10-17）：正式表改为三组；2026-10-31 改为固定分段 P001～P048（P049 起手动选组），组别的期望在 TourABCChecks.AllocationRules；这里只核对与组数无关的部分。
                if (table.RangesText != "P001～P048") problems.Add("范围写成「" + table.RangesText + "」");
                if (table.Count != 48 || table.Data.codeWidth != 3) problems.Add("表头：" + table.Count + " 个编号、位数 " + table.Data.codeWidth);
                string sha;
                using (var hasher = System.Security.Cryptography.SHA256.Create())
                    sha = string.Concat(hasher.ComputeHash(asset.bytes).Select(b => b.ToString("x2")));
                if (table.Sha256 != sha) problems.Add("Sha256 = " + table.Sha256 + "，应为 " + sha);
                var first = entries.Length > 0 ? entries[0] : null;
                if (first == null || table.Lookup("P001").ToString() != first.condition) problems.Add("Lookup(P001) = " + table.Lookup("P001"));
                foreach (string code in new[] { "P1", "P01", "P0001", "P10086", "P049", "P900", "", "001" })
                    if (table.Lookup(code) != TourMode.None) problems.Add("Lookup(" + code + ") 应找不到，实际 " + table.Lookup(code));
                if (table.Entry("P005") == null || table.Entry("P005").code != "P005") problems.Add("Entry(P005) 找不到");
            }
            finally
            {
                ResearchAllocation.TestOverride = saved;
            }
            lines.Add(Line(problems.Count == 0, "分组表：P001～P048 共 48 个、SHA-256、编号一字不差才算（组别在 ABC 检查里）", problems));

            // 坏表：每种错误都报出来
            problems = new List<string>();
            Func<string, string> one = entriesJson => "{\"version\":1,\"seed\":\"x\",\"blockSize\":4,\"codeWidth\":3,\"entries\":[" + entriesJson + "]}";
            Func<string, string, int, int, string> row = (code, cond, block, order) => "{\"code\":\"" + code + "\",\"condition\":\"" + cond + "\",\"block\":" + block + ",\"order\":" + order + "}";
            var good = new[] { row("P001", "A", 1, 1), row("P002", "C", 1, 2), row("P003", "C", 1, 3), row("P004", "A", 1, 4) };
            if (ResearchAllocation.FromJson(one(string.Join(",", good)), "").Validate().Count != 0) problems.Add("好表报了问题：" + string.Join("；", ResearchAllocation.FromJson(one(string.Join(",", good)), "").Validate()));
            var cases = new Dictionary<string, string[]>
            {
                { "编号重复", new[] { row("P001", "A", 1, 1), row("P001", "C", 1, 2), row("P003", "C", 1, 3), row("P004", "A", 1, 4) } },
                { "条件不是 A / C", new[] { row("P001", "A", 1, 1), row("P002", "B", 1, 2), row("P003", "C", 1, 3), row("P004", "A", 1, 4) } },
                { "区组不平衡", new[] { row("P001", "A", 1, 1), row("P002", "A", 1, 2), row("P003", "C", 1, 3), row("P004", "A", 1, 4) } },
                { "编号格式", new[] { row("P01", "A", 1, 1), row("P002", "C", 1, 2), row("X003", "C", 1, 3), row("P004", "A", 1, 4) } },
                { "区组人数", new[] { row("P001", "A", 1, 1), row("P002", "C", 1, 2), row("P003", "C", 2, 1), row("P004", "A", 2, 2) } },
            };
            foreach (var kv in cases)
                if (ResearchAllocation.FromJson(one(string.Join(",", kv.Value)), "").Validate().Count == 0) problems.Add("坏表「" + kv.Key + "」没报出来");
            if (ResearchAllocation.FromJson("不是 JSON", "").Validate().Count == 0) problems.Add("不是 JSON 的表没报出来");
            if (ResearchAllocation.FromJson(one(""), "").Validate().Count == 0) problems.Add("空表没报出来");
            var test = TestAllocation();
            if (test.Validate().Count != 0) problems.Add("回归用分组表有问题：" + string.Join("；", test.Validate()));
            if (test.RangesText != TestRangesText) problems.Add("回归用分组表范围「" + test.RangesText + "」");
            if (test.Lookup("P007") != TourMode.C || test.Lookup("P001") != TourMode.A) problems.Add("回归用分组表 P007 / P001 = " + test.Lookup("P007") + " / " + test.Lookup("P001"));
            lines.Add(Line(problems.Count == 0, "分组表校验：重复编号、条件不是 A / C、区组不平衡、编号格式、区组人数、不是 JSON、空表都报出来", problems));
            return lines;
        }

        static List<string> StartGuardRules()
        {
            var lines = new List<string>();

            // 1. 问答服务器：什么时候不联网（未设置），请求结果怎么判
            var problems = new List<string>();
            var ragflow = QAPanelController.QaProtocol.Ragflow;
            string reason = StartGuard.UnsetReason(QAPanelController.QaProtocol.Legacy, "http://10.0.0.8:9380", "k");
            if (reason == null || !reason.Contains("不是 RAGFlow")) problems.Add("旧接口：" + reason);
            reason = StartGuard.UnsetReason(ragflow, "", "k");
            if (reason == null || !reason.Contains("地址")) problems.Add("地址为空：" + reason);
            reason = StartGuard.UnsetReason(ragflow, "http://10.0.0.8:9380", " ");
            if (reason == null || !reason.Contains("API Key")) problems.Add("没有 Key：" + reason);
            if (StartGuard.UnsetReason(ragflow, "http://10.0.0.8:9380", "k") != null) problems.Add("设置齐全时应去检查");
            var s = StartGuard.Classify(UnityEngine.Networking.UnityWebRequest.Result.Success, 200, "", "{\"db\":\"ok\",\"status\":\"ok\"}", "10.0.0.8:9380");
            if (s.State != QaServerState.Online || s.Host != "10.0.0.8:9380" || s.LogValue != "online") problems.Add("healthz 正常：" + s.State + " / " + s.Host + " / " + s.LogValue);
            s = StartGuard.Classify(UnityEngine.Networking.UnityWebRequest.Result.Success, 200, "", "{\"hello\":1}", "h");
            if (s.State != QaServerState.Offline || !s.Detail.Contains("不是 RAGFlow")) problems.Add("不是 RAGFlow：" + s.State + " " + s.Detail);
            s = StartGuard.Classify(UnityEngine.Networking.UnityWebRequest.Result.ConnectionError, 0, "Cannot connect to destination host", "", "h");
            if (s.State != QaServerState.Offline || !s.Detail.Contains("连不上") || s.LogValue != "offline") problems.Add("连不上：" + s.State + " " + s.Detail + " " + s.LogValue);
            s = StartGuard.Classify(UnityEngine.Networking.UnityWebRequest.Result.ConnectionError, 0, "Request timeout", "", "h");
            if (s.State != QaServerState.Offline || !s.Detail.Contains("超时")) problems.Add("超时：" + s.State + " " + s.Detail);
            s = StartGuard.Classify(UnityEngine.Networking.UnityWebRequest.Result.ProtocolError, 502, "HTTP/1.1 502 Bad Gateway", "", "h");
            if (s.State != QaServerState.Offline || !s.Detail.Contains("502")) problems.Add("HTTP 502：" + s.State + " " + s.Detail);
            if (new QaServerStatus { State = QaServerState.Unset }.LogValue != "unset" || new QaServerStatus { State = QaServerState.Checking }.LogValue != "checking") problems.Add("LogValue：unset / checking");
            lines.Add(Line(problems.Count == 0, "问答服务器状态：旧接口 / 没地址 / 没 Key 记未设置（不联网）；healthz 正常记在线；连不上、超时、HTTP 错误、不是 RAGFlow 记离线", problems));

            // 2. 本机已有的会话：按 snapshot.json 里的编号分组，没有快照的目录（demo）不算
            problems = new List<string>();
            string root = "Library/TourResearchTestStart/scan_" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            var savedRoot = ResearchLog.RootOverride;
            try
            {
                ResearchLog.RootOverride = root + "_missing";
                if (ResearchLog.SessionsByParticipant().Count != 0) problems.Add("目录不存在时应为空");
                ResearchLog.RootOverride = root;
                FakeSession(root, "20261016-175118-aaaa", "P902", "C", "ended user_end\n");
                FakeSession(root, "20261016-175227-bbbb", "P902", "C", "interrupted\n");
                FakeSession(root, "20261016-180000-cccc", "P001", "A", null);
                System.IO.Directory.CreateDirectory(System.IO.Path.Combine(root, "demo"));
                var map = ResearchLog.SessionsByParticipant();
                List<ResearchLog.PriorSession> p902, p001;
                if (!map.TryGetValue("P902", out p902) || p902.Count != 2) problems.Add("P902 应有 2 个会话：" + (p902 == null ? "没有" : p902.Count.ToString()));
                else
                {
                    if (p902[0].SessionId != "20261016-175118-aaaa" || p902[1].SessionId != "20261016-175227-bbbb") problems.Add("P902 的会话没按时间排");
                    if (p902[0].Status != "ended" || p902[1].Status != "interrupted") problems.Add("P902 的状态：" + p902[0].Status + " / " + p902[1].Status);
                    if (p902[0].Condition != "C") problems.Add("P902 的条件：" + p902[0].Condition);
                }
                if (!map.TryGetValue("P001", out p001) || p001.Count != 1 || p001[0].Status != "open") problems.Add("P001 应有 1 个未结束的会话");
                if (map.Count != 2) problems.Add("编号数 " + map.Count + "（demo 目录不该算）");
            }
            catch (Exception e)
            {
                problems.Add("异常：" + e.GetType().Name + " " + e.Message);
            }
            finally
            {
                ResearchLog.RootOverride = savedRoot;
            }
            lines.Add(Line(problems.Count == 0, "本机已有会话：按 snapshot.json 的编号分组、按时间排、区分已结束 / 中断 / 未结束，demo 目录不算", problems));

            // 3. 开始页的判定和提示
            problems = new List<string>();
            var table = TestAllocation();
            var online = new QaServerStatus { State = QaServerState.Online, Host = "h" };
            var none = new List<ResearchLog.PriorSession>();
            var prior = new List<ResearchLog.PriorSession>
            {
                new ResearchLog.PriorSession { SessionId = "20261016-175118-aaaa", Participant = "P902", Condition = "C", Status = "ended" },
                new ResearchLog.PriorSession { SessionId = "20261016-175227-bbbb", Participant = "P902", Condition = "C", Status = "interrupted" },
            };
            var texts = new List<string>();
            Action<string, StartGuard.Verdict> keep = (label, v) => { texts.Add(v.Message); if (v.Message.Split('\n').Length > 3) problems.Add(label + "：提示超过 3 行"); };

            var v0 = StartGuard.Evaluate("007", null, none, online);
            keep("没有分组表", v0);
            if (v0.CanStart || !v0.Message.Contains("找不到分组表")) problems.Add("没有分组表时：可以开始 " + v0.CanStart + "，提示「" + v0.Message + "」");
            var v1 = StartGuard.Evaluate("", table, none, online);
            keep("空编号", v1);
            if (v1.CanStart || v1.Condition != TourMode.None || !v1.Message.Contains(TestRangesText)) problems.Add("空编号：可以开始 " + v1.CanStart + "，提示「" + v1.Message + "」");
            var v2 = StartGuard.Evaluate("10086", table, none, online);
            keep("表外", v2);
            if (v2.CanStart || v2.Condition != TourMode.None || !v2.Message.Contains("P10086 不在分组表里") || !v2.Message.Contains(TestRangesText) || v2.Tone != StartGuard.Tone.Error) problems.Add("表外编号：可以开始 " + v2.CanStart + "，提示「" + v2.Message + "」");
            var v3 = StartGuard.Evaluate("007", table, none, online);
            keep("表内", v3);
            if (!v3.CanStart || v3.NeedsConfirm || v3.Condition != TourMode.C || v3.Block != 2 || !v3.Message.Contains("条件 C") || v3.Tone != StartGuard.Tone.Ok || v3.Warnings.Count != 0) problems.Add("表内编号：可以开始 " + v3.CanStart + "，要确认 " + v3.NeedsConfirm + "，条件 " + v3.Condition + "，提示「" + v3.Message + "」");
            if (StartGuard.Evaluate("7", table, none, online).CanStart) problems.Add("「7」不等于 P007，应不能开始");
            var v4 = StartGuard.Evaluate("902", table, prior, online);
            keep("重复编号", v4);
            if (!v4.CanStart || !v4.NeedsConfirm || v4.PriorSessions != 2 || !v4.Message.Contains("本机已有 2 个会话") || !v4.Message.Contains("10-16 17:52") || !v4.Message.Contains("中断") || !v4.Warnings.Contains("prior_sessions") || v4.Tone != StartGuard.Tone.Warn) problems.Add("重复编号：可以开始 " + v4.CanStart + "，要确认 " + v4.NeedsConfirm + "，提示「" + v4.Message + "」");
            foreach (var state in new[] { QaServerState.Offline, QaServerState.Checking, QaServerState.Unset })
            {
                var v = StartGuard.Evaluate("007", table, none, new QaServerStatus { State = state, Host = "h", Detail = "连不上" });
                keep("服务器 " + state, v);
                string word = state == QaServerState.Offline ? "离线" : state == QaServerState.Checking ? "还在检查" : "未设置";
                if (!v.CanStart || !v.NeedsConfirm || !v.Message.Contains("问答服务器" + word) || !v.Message.Contains("条件 C") || !v.Warnings.Contains("qa_" + state.ToString().ToLowerInvariant())) problems.Add("服务器" + state + "：要确认 " + v.NeedsConfirm + "，提示「" + v.Message + "」");
            }
            var v5 = StartGuard.Evaluate("902", table, prior, new QaServerStatus { State = QaServerState.Offline, Host = "h" });
            keep("重复编号 + 离线", v5);
            if (!v5.NeedsConfirm || !v5.Message.Contains("本机已有 2 个会话") || !v5.Message.Contains("离线")) problems.Add("重复编号 + 离线：提示「" + v5.Message + "」");
            var fields = StartGuard.StartFields(v5, table, new QaServerStatus { State = QaServerState.Offline, Host = "h" });
            string joined = string.Join("|", fields);
            foreach (string expect in new[] { "allocation|table", "allocationSha|" + TestAllocationSha.Substring(0, 12), "allocationBlock|3", "priorSessions|2", "qaServer|offline", "warnings|prior_sessions+qa_offline" })
                if (!joined.Contains(expect)) problems.Add("session_start 字段缺 " + expect + "：" + joined);
            lines.Add(Line(problems.Count == 0, "开始页判定：没分组表 / 空编号 / 表外编号不能开始；表内自动带出条件；重复编号或服务器不在线要再点一次；提示不超过 3 行", problems));

            // 4. 显示的文字都在 Full 字体里（含服务器一行和按钮文字）
            foreach (var state in new[] { QaServerState.Checking, QaServerState.Online, QaServerState.Offline, QaServerState.Unset })
                texts.Add(StartGuard.ServerLine(new QaServerStatus { State = state, Host = "192.0.2.12:9380", Detail = state == QaServerState.Unset ? "没有 API Key" : "超时（5 s）", CheckedAt = new DateTime(2026, 10, 16, 17, 32, 0) }, "#4CAF7A", "#E0605A", "#D9A441"));
            texts.Add(StartGuard.ConfirmLabel);
            texts.Add(StartGuard.StartLabel);
            texts.Add(StartGuard.Classify(UnityEngine.Networking.UnityWebRequest.Result.Success, 200, "", "{}", "h").Detail);
            texts.Add(StartGuard.Classify(UnityEngine.Networking.UnityWebRequest.Result.ConnectionError, 0, "Cannot resolve destination host", "", "h").Detail);
            texts.Add(StartGuard.Classify(UnityEngine.Networking.UnityWebRequest.Result.DataProcessingError, 200, "x", "", "h").Detail);
            texts.Add(StartGuard.UnsetReason(QAPanelController.QaProtocol.Legacy, "", ""));
            texts.Add(StartGuard.UnsetReason(ragflow, "", "k"));
            texts.Add("记录：本机已有 3 个会话；上次 P006 未正常结束，已记中断");
            problems = MissingGlyphs(texts);
            var online2 = StartGuard.ServerLine(new QaServerStatus { State = QaServerState.Online, Host = "192.0.2.12:9380", CheckedAt = new DateTime(2026, 10, 16, 17, 32, 0) }, "#4CAF7A", "#E0605A", "#D9A441");
            if (!online2.Contains("在线") || !online2.Contains("192.0.2.12:9380") || !online2.Contains("17:32") || !online2.Contains("#4CAF7A")) problems.Add("在线一行：「" + online2 + "」");
            lines.Add(Line(problems.Count == 0, "开始页的提示、服务器状态、按钮文字都在 Full 字体里", problems));

            // 5. session_start 带上分组和服务器字段；快照里有分组表的 SHA-256
            problems = new List<string>();
            var savedClock = ResearchClock.Current;
            savedRoot = ResearchLog.RootOverride;
            ResearchLog.RootOverride = ResearchTestKit.TestLogRoot;
            ResearchClock.Current = new FakeClock { Now = 100 };
            try
            {
                if (ResearchSession.Current != null) ResearchSession.Current.End("test_reset");
                var session = ResearchSession.Start(TourMode.C, "P007", "allocation", "table", "priorSessions", "0");
                string line = ResearchLog.Last("session_start");
                if (line == null || !line.Contains("\"allocation\":\"table\"") || !line.Contains("\"priorSessions\":\"0\"")) problems.Add("session_start：" + line);
                var real = ResearchAllocation.Load();
                string snapshot = ResearchLog.SnapshotJson(session, null, null);
                if (real == null || !snapshot.Contains("\"allocation\":{\"sha256\":\"" + real.Sha256 + "\"")) problems.Add("快照里没有分组表的 SHA-256");
                session.End("test");
            }
            catch (Exception e)
            {
                problems.Add("异常：" + e.GetType().Name + " " + e.Message);
            }
            finally
            {
                if (ResearchSession.Current != null) ResearchSession.Current.End("test_reset");
                ResearchClock.Current = savedClock;
                ResearchLog.RootOverride = savedRoot;
            }
            lines.Add(Line(problems.Count == 0, "session_start 记分组和服务器字段；快照记分组表 SHA-256", problems));
            return lines;
        }

        /// <summary>
        /// 回归用的本机 healthz 服务器（127.0.0.1 随机端口）：Mode = ok（RAGFlow 的正常返回）/ other（不是 RAGFlow）/ hang（不回应，让客户端超时）。
        /// 记下每次请求的路径和有没有 Authorization 头。
        /// </summary>
        sealed class FakeHealthServer : IDisposable
        {
            public readonly int Port;
            public volatile string Mode = "ok";
            readonly System.Net.HttpListener listener = new System.Net.HttpListener();
            readonly List<string> requests = new List<string>();
            readonly List<System.Net.HttpListenerContext> held = new List<System.Net.HttpListenerContext>();
            readonly object gate = new object();

            public FakeHealthServer()
            {
                Port = FreePort();
                listener.Prefixes.Add("http://127.0.0.1:" + Port + "/");
                listener.Start();
                listener.BeginGetContext(OnContext, null);
            }

            public static int FreePort()
            {
                var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                probe.Start();
                int port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
                probe.Stop();
                return port;
            }

            public List<string> Requests { get { lock (gate) return new List<string>(requests); } }

            void OnContext(IAsyncResult ar)
            {
                System.Net.HttpListenerContext context;
                try { context = listener.EndGetContext(ar); }
                catch (Exception) { return; }
                try { listener.BeginGetContext(OnContext, null); }
                catch (Exception) { }
                string mode = Mode;
                lock (gate)
                {
                    requests.Add(context.Request.Url.AbsolutePath + (string.IsNullOrEmpty(context.Request.Headers["Authorization"]) ? "" : " +Authorization"));
                    if (mode == "hang") { held.Add(context); return; }
                }
                byte[] body = System.Text.Encoding.UTF8.GetBytes(mode == "ok" ? "{\"db\":\"ok\",\"redis\":\"ok\",\"doc_engine\":\"ok\",\"storage\":\"ok\",\"status\":\"ok\"}" : "{\"hello\":\"world\"}");
                try
                {
                    context.Response.ContentType = "application/json";
                    context.Response.ContentLength64 = body.Length;
                    context.Response.OutputStream.Write(body, 0, body.Length);
                    context.Response.Close();
                }
                catch (Exception) { }
            }

            public void Dispose()
            {
                lock (gate)
                {
                    foreach (var c in held)
                        try { c.Response.Abort(); } catch (Exception) { }
                    held.Clear();
                }
                try { listener.Stop(); listener.Close(); } catch (Exception) { }
            }
        }

        static FakeHealthServer activeHealthServer;

        static void WriteTestQaConfig(string path, string url, bool withKey)
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            System.IO.File.WriteAllText(path, "{\n  \"qaApiUrl\": \"" + url + "\",\n  \"protocol\": \"ragflow\",\n  \"qaBackend\": \"ragflow\",\n  \"chatId\": \"testchat\""
                + (withKey ? ",\n  \"apiKey\": \"" + TestApiKey + "\"" : "") + "\n}\n");
            QAServerConfig.Apply(true);
        }

        static void TypeCode(ResearchStartPanel panel, string digits)
        {
            Click(panel.clearButton);
            foreach (char d in digits)
                Click(panel.keyButtons.FirstOrDefault(b => b != null && b.GetComponentInChildren<TMP_Text>(true) != null && b.GetComponentInChildren<TMP_Text>(true).text == d.ToString()));
        }

        /// <summary>按钮实际画出来的颜色（Image 颜色 × ColorTint 当前色）。</summary>
        static Color ShownColor(Button button)
        {
            var g = button != null ? button.targetGraphic : null;
            return g != null ? g.color * g.canvasRenderer.GetColor() : Color.clear;
        }

        static bool SameColor(Color a, Color b)
        {
            return Mathf.Abs(a.r - b.r) < 0.02f && Mathf.Abs(a.g - b.g) < 0.02f && Mathf.Abs(a.b - b.b) < 0.02f && Mathf.Abs(a.a - b.a) < 0.02f;
        }

        static string StartLabelText(ResearchStartPanel panel)
        {
            var label = panel.startButton != null ? panel.startButton.GetComponentInChildren<TMP_Text>(true) : null;
            return label != null ? label.text : "null";
        }

        static IEnumerator RunStartGuard(List<string> report)
        {
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
            var flow = ResearchFlow.Instance;
            var panel = flow != null ? flow.startPanel : null;
            if (panel == null || panel.checkText == null || panel.serverText == null || panel.recheckButton == null || panel.statusText == null || panel.conditionAButton == null || panel.conditionCButton == null)
            {
                report.Add(Line(false, "开始页防错", new[] { "缺少 ResearchFlow / 开始页 / 核对结果 checkText / 服务器一行 serverText / 「重新检查」按钮 / 状态文字 / 条件按钮" }));
                yield break;
            }
            if (activeHealthServer != null) { activeHealthServer.Dispose(); activeHealthServer = null; }
            string root = FreshStartRoot();
            ResearchLog.RootOverride = root;
            ResearchAllocation.TestOverride = TestAllocation();
            FakeSession(root, "20261016-175118-aaaa", "P902", "C", "ended user_end\n");
            string qaConfig = root + "/qa_config.json";
            try
            {
                // 1. 空编号、表外编号：不能开始；条件按钮只显示、不能点
                flow.ShowStartPage();
                yield return TourEditorRegression.Seconds(0.4);
                var problems = new List<string>();
                if (panel.startButton.interactable) problems.Add("空编号时「开始参观」可以点");
                if (panel.conditionAButton.interactable || panel.conditionCButton.interactable) problems.Add("条件按钮还能点");
                if (!panel.checkText.text.Contains(TestRangesText)) problems.Add("空编号时没写分组表的范围：「" + panel.checkText.text + "」");
                TypeCode(panel, "10086");
                if (panel.Code != "10086" || panel.startButton.interactable || panel.Selected != TourMode.None) problems.Add("P10086：可以开始 " + panel.startButton.interactable + "，条件 " + panel.Selected);
                if (!panel.checkText.text.Contains("P10086 不在分组表里") || !panel.checkText.text.Contains(TestRangesText)) problems.Add("P10086 的提示：「" + panel.checkText.text + "」");
                int mark = ResearchLog.Mark;
                Click(panel.startButton);
                yield return TourEditorRegression.Frames(2);
                if (ResearchSession.Current != null || ResearchLog.Mark != mark) problems.Add("表外编号开出了会话");
                yield return TourEditorRegression.Seconds(0.3); // 按钮颜色渐变 0.08 s，等它结束再截图
                TourEditorRegression.PanelShot("314_AC_开始页_表外编号");
                TypeCode(panel, "7");
                if (panel.startButton.interactable) problems.Add("「7」（P7）不等于 P007，不应能开始");
                report.Add(Line(problems.Count == 0, "开始页防错：空编号、表外编号（P10086、P7）不能开始，提示分组表的范围；条件按钮不能点", problems));

                // 2. 表内编号：自动带出条件、点条件按钮改不了、一次就开始，session_start 记分组字段
                problems = new List<string>();
                TypeCode(panel, "001");
                if (panel.Selected != TourMode.A || !panel.startButton.interactable || !panel.checkText.text.Contains("条件 A")) problems.Add("P001：条件 " + panel.Selected + "，可以开始 " + panel.startButton.interactable + "，提示「" + panel.checkText.text + "」");
                yield return TourEditorRegression.Seconds(0.3);
                if (panel.theme != null)
                {
                    if (!SameColor(ShownColor(panel.conditionAButton), panel.theme.primaryButton.normal)) problems.Add("带出的「条件 A」显示成 " + ShownColor(panel.conditionAButton) + "（应为主按钮金色）");
                    if (!SameColor(ShownColor(panel.conditionCButton), panel.theme.secondaryButton.disabled)) problems.Add("没带出的「条件 C」显示成 " + ShownColor(panel.conditionCButton) + "（应为暗色）");
                }
                Click(panel.conditionCButton);
                if (panel.Selected != TourMode.A) problems.Add("点「条件 C」改掉了分组表的条件");
                TypeCode(panel, "007");
                if (panel.Selected != TourMode.C || panel.Confirming) problems.Add("P007：条件 " + panel.Selected + "，确认中 " + panel.Confirming);
                Click(panel.startButton);
                yield return TourEditorRegression.Frames(3);
                var session = ResearchSession.Current;
                string start = ResearchLog.Last("session_start");
                if (session == null || session.Condition != TourMode.C || session.ParticipantCode != "P007") problems.Add("点一次没开成 C / P007：" + (session == null ? "null" : session.Condition + " / " + session.ParticipantCode));
                foreach (string key in new[] { "\"allocation\":\"table\"", "\"allocationSha\":\"" + TestAllocationSha.Substring(0, 12) + "\"", "\"allocationBlock\":\"2\"", "\"priorSessions\":\"0\"", "\"qaServer\":\"online\"", "\"warnings\":\"\"" })
                    if (start == null || !start.Contains(key)) problems.Add("session_start 缺 " + key + "：" + start);
                flow.EndSession("test");
                yield return TourEditorRegression.Seconds(0.4); // 开会话时打开的新手引导要 0.2 s 淡出，等它关完再测按钮
                report.Add(Line(problems.Count == 0, "开始页防错：表内编号自动带出条件、点条件按钮改不了、点一次开始，session_start 记 allocation / priorSessions / qaServer", problems));

                // 3. 本机已有同编号会话：提醒，第一次点击只变红，5 s 不点复原，改编号也复原，5 s 内再点才开始
                problems = new List<string>();
                TypeCode(panel, "902");
                if (!panel.checkText.text.Contains("本机已有 1 个会话") || !panel.checkText.text.Contains("10-16 17:51")) problems.Add("P902 的提醒：「" + panel.checkText.text + "」");
                Click(panel.startButton);
                yield return TourEditorRegression.Frames(2);
                if (ResearchSession.Current != null) problems.Add("第一次点击就开始了");
                if (!panel.Confirming || StartLabelText(panel) != StartGuard.ConfirmLabel) problems.Add("第一次点击后：确认中 " + panel.Confirming + "，按钮「" + StartLabelText(panel) + "」");
                report.AddRange(TourEditorRegression.CheckButtons("A/C 开始页（确认中）", panel.transform));
                yield return TourEditorRegression.Seconds(0.3);
                if (panel.theme != null && !SameColor(ShownColor(panel.startButton), panel.theme.errorColor)) problems.Add("确认中的开始按钮显示成 " + ShownColor(panel.startButton) + "（应为红色）");
                TourEditorRegression.PanelShot("315_AC_开始页_重复编号确认");
                yield return TourEditorRegression.Seconds(StartGuard.ConfirmSeconds + 0.4);
                if (panel.Confirming || StartLabelText(panel) != StartGuard.StartLabel) problems.Add("5 s 后没复原：确认中 " + panel.Confirming + "，按钮「" + StartLabelText(panel) + "」");
                Click(panel.startButton);
                Click(panel.backspaceButton);
                if (panel.Confirming) problems.Add("改了编号还在确认中");
                TypeCode(panel, "902");
                Click(panel.startButton);
                yield return TourEditorRegression.Frames(1);
                Click(panel.startButton);
                yield return TourEditorRegression.Frames(3);
                session = ResearchSession.Current;
                start = ResearchLog.Last("session_start");
                if (session == null || session.ParticipantCode != "P902") problems.Add("点两次没开成 P902");
                if (start == null || !start.Contains("\"priorSessions\":\"1\"") || !start.Contains("\"warnings\":\"prior_sessions\"")) problems.Add("session_start：" + start);
                flow.EndSession("test");
                yield return TourEditorRegression.Frames(2);
                TypeCode(panel, "902");
                if (!panel.checkText.text.Contains("本机已有 2 个会话")) problems.Add("结束后再输 902 应是 2 个会话：「" + panel.checkText.text + "」");
                report.Add(Line(problems.Count == 0, "开始页防错：本机已有同编号会话时提醒，第一次点击只变红「仍要开始」，5 s 或改编号就复原，再点才开始并记 priorSessions", problems));

                // 4. 问答服务器：本机测试服务器（真的发请求）——在线、超时、连不上、不是 RAGFlow、未设置
                ResearchStartPanel.ServerStatusForTests = null;
                activeHealthServer = new FakeHealthServer();
                QAServerConfig.PathOverride = qaConfig;
                WriteTestQaConfig(qaConfig, "http://127.0.0.1:" + activeHealthServer.Port, true);
                problems = new List<string>();
                int requestsBefore = activeHealthServer.Requests.Count;
                flow.ShowStartPage();
                if (panel.Server == null || panel.Server.State != QaServerState.Checking || !panel.serverText.text.Contains("检查中")) problems.Add("开始页出现时没开始检查：" + (panel.Server == null ? "null" : panel.Server.State.ToString()) + "「" + panel.serverText.text + "」");
                double until = EditorApplication.timeSinceStartup + 8;
                while (panel.Server != null && panel.Server.State == QaServerState.Checking && EditorApplication.timeSinceStartup < until) yield return TourEditorRegression.Frames(1);
                string host = "127.0.0.1:" + activeHealthServer.Port;
                if (panel.Server == null || panel.Server.State != QaServerState.Online || !panel.serverText.text.Contains("在线") || !panel.serverText.text.Contains(host)) problems.Add("本机 healthz：" + (panel.Server == null ? "null" : panel.Server.State + " " + panel.Server.Detail) + "「" + panel.serverText.text + "」");
                var requests = activeHealthServer.Requests.Skip(requestsBefore).ToList();
                if (requests.Count != 1 || requests[0] != RagflowProtocol.HealthPath) problems.Add("请求应是 1 次 " + RagflowProtocol.HealthPath + "、不带 Key：" + string.Join("，", requests));
                TypeCode(panel, "003");
                Click(panel.startButton);
                yield return TourEditorRegression.Frames(3);
                start = ResearchLog.Last("session_start");
                if (ResearchSession.Current == null || start == null || !start.Contains("\"qaServer\":\"online\"")) problems.Add("在线时点一次没开成，或 session_start 没记 online：" + start);
                flow.EndSession("test");
                yield return TourEditorRegression.Seconds(0.3);
                if (panel.Server == null || panel.Server.State != QaServerState.Checking && panel.Server.State != QaServerState.Online) problems.Add("结束参观回到开始页时没重新检查");
                until = EditorApplication.timeSinceStartup + 8;
                while (panel.Server != null && panel.Server.State == QaServerState.Checking && EditorApplication.timeSinceStartup < until) yield return TourEditorRegression.Frames(1);
                report.Add(Line(problems.Count == 0, "问答服务器：开始页出现时只读访问一次 healthz（不带 Key），在线时显示地址、点一次开始；结束参观回来再查", problems));

                problems = new List<string>();
                activeHealthServer.Mode = "hang";
                double t0 = EditorApplication.timeSinceStartup;
                Click(panel.recheckButton);
                if (panel.Server == null || panel.Server.State != QaServerState.Checking) problems.Add("点「重新检查」没开始检查");
                until = t0 + 10;
                while (panel.Server != null && panel.Server.State == QaServerState.Checking && EditorApplication.timeSinceStartup < until) yield return TourEditorRegression.Frames(1);
                double waited = EditorApplication.timeSinceStartup - t0;
                if (panel.Server == null || panel.Server.State != QaServerState.Offline || !panel.Server.Detail.Contains("超时")) problems.Add("不回应的服务器：" + (panel.Server == null ? "null" : panel.Server.State + " " + panel.Server.Detail));
                if (waited < StartGuard.ProbeTimeoutSeconds - 0.5 || waited > StartGuard.ProbeTimeoutSeconds + 3) problems.Add("超时用了 " + waited.ToString("0.0") + " s（应约 5 s）");
                report.Add(Line(problems.Count == 0, "问答服务器：不回应时约 5 s 后判为离线（超时）", problems));

                problems = new List<string>();
                activeHealthServer.Mode = "other";
                Click(panel.recheckButton);
                until = EditorApplication.timeSinceStartup + 8;
                while (panel.Server != null && panel.Server.State == QaServerState.Checking && EditorApplication.timeSinceStartup < until) yield return TourEditorRegression.Frames(1);
                if (panel.Server == null || panel.Server.State != QaServerState.Offline || !panel.Server.Detail.Contains("不是 RAGFlow")) problems.Add("不是 RAGFlow：" + (panel.Server == null ? "null" : panel.Server.State + " " + panel.Server.Detail));
                int closed = FakeHealthServer.FreePort();
                WriteTestQaConfig(qaConfig, "http://127.0.0.1:" + closed, true);
                Click(panel.recheckButton);
                until = EditorApplication.timeSinceStartup + 8;
                while (panel.Server != null && panel.Server.State == QaServerState.Checking && EditorApplication.timeSinceStartup < until) yield return TourEditorRegression.Frames(1);
                if (panel.Server == null || panel.Server.State != QaServerState.Offline || !panel.serverText.text.Contains("离线") || !panel.serverText.text.Contains("127.0.0.1:" + closed)) problems.Add("关着的端口：" + (panel.Server == null ? "null" : panel.Server.State + " " + panel.Server.Detail) + "「" + panel.serverText.text + "」");
                TypeCode(panel, "002"); // B 组详情资料卡（2026-10-28）：只有 C 组提醒问答服务器，换成 C 组的 P002（原来是 A 组的 P004）
                if (!panel.checkText.text.Contains("问答服务器离线")) problems.Add("离线时编号核对没提醒：「" + panel.checkText.text + "」");
                Click(panel.startButton);
                yield return TourEditorRegression.Frames(2);
                if (ResearchSession.Current != null || !panel.Confirming) problems.Add("离线时第一次点击就开始了");
                yield return TourEditorRegression.Seconds(0.3);
                TourEditorRegression.PanelShot("316_AC_开始页_服务器离线确认");
                Click(panel.startButton);
                yield return TourEditorRegression.Frames(3);
                start = ResearchLog.Last("session_start");
                if (ResearchSession.Current == null || start == null || !start.Contains("\"qaServer\":\"offline\"") || !start.Contains("\"warnings\":\"qa_offline\"")) problems.Add("离线时点两次没开成，或没记 offline：" + start);
                flow.EndSession("test");
                yield return TourEditorRegression.Frames(2);
                report.Add(Line(problems.Count == 0, "问答服务器：不是 RAGFlow、连不上都判为离线；离线时开始要再点一次，session_start 记 qaServer=offline", problems));

                problems = new List<string>();
                int before = activeHealthServer.Requests.Count;
                WriteTestQaConfig(qaConfig, "http://127.0.0.1:" + activeHealthServer.Port, false);
                Click(panel.recheckButton);
                yield return TourEditorRegression.Seconds(0.5);
                if (panel.Server == null || panel.Server.State != QaServerState.Unset || !panel.serverText.text.Contains("未设置") || !panel.serverText.text.Contains("API Key")) problems.Add("没有 Key：" + (panel.Server == null ? "null" : panel.Server.State.ToString()) + "「" + panel.serverText.text + "」");
                if (activeHealthServer.Requests.Count != before) problems.Add("未设置时还去联网了");
                var texts = ResearchLog.Since(mark).Concat(new[] { panel.serverText.text, panel.checkText.text, panel.statusText.text });
                if (texts.Any(t => t != null && t.Contains(TestApiKey))) problems.Add("API Key 出现在日志或开始页上");
                report.Add(Line(problems.Count == 0, "问答服务器：没有 Key 时显示未设置、不联网；日志和开始页上都没有 Key", problems));
            }
            finally
            {
                if (activeHealthServer != null) { activeHealthServer.Dispose(); activeHealthServer = null; }
                QAServerConfig.PathOverride = null;
                QAServerConfig.Apply(true);
            }
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }

        // ---------------------------------------------------------------- 阶段 9：参观时长（总时长、每个地标的停留、扣除进后台）

        /// <summary>某条日志行里一个字段的值（字段都按字符串写）；没有时为 null。</summary>
        static string FieldOf(string line, string key)
        {
            if (line == null) return null;
            var m = System.Text.RegularExpressions.Regex.Match(line, "\"" + System.Text.RegularExpressions.Regex.Escape(key) + "\":\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>核对一行日志里的若干字段，不对的写进 problems。</summary>
        static void ExpectFields(string label, string line, List<string> problems, params string[] keyValues)
        {
            if (line == null) { problems.Add(label + "：没有这一行"); return; }
            for (int i = 0; i + 1 < keyValues.Length; i += 2)
            {
                string actual = FieldOf(line, keyValues[i]);
                if (actual != keyValues[i + 1]) problems.Add(label + " " + keyValues[i] + " = " + (actual ?? "（没有）") + "（应为 " + keyValues[i + 1] + "）");
            }
        }

        static List<string> DurationRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var savedClock = ResearchClock.Current;
            var savedRoot = ResearchLog.RootOverride;
            ResearchLog.RootOverride = ResearchTestKit.TestLogRoot;
            var fake = new FakeClock { Now = 100 };
            ResearchClock.Current = fake;
            try
            {
                if (ResearchSession.Current != null) ResearchSession.Current.End("test_reset");
                var session = ResearchSession.Start(TourMode.A, "P007");
                fake.Advance(10);
                session.SetBackground(true, fake.Now);   // 110 s 进后台
                fake.Advance(5);
                session.SetBackground(true, fake.Now);   // 重复调用不重新计时
                if (Math.Abs(session.BackgroundSeconds(fake.Now) - 5) > 1e-6) problems.Add("后台中途 BackgroundSeconds = " + session.BackgroundSeconds(fake.Now) + "（应为 5，含还没结束的这段）");
                fake.Advance(5);
                session.SetBackground(false, fake.Now);  // 120 s 回前台
                session.SetBackground(false, fake.Now);
                fake.Advance(20);
                if (Math.Abs(session.BackgroundSeconds(fake.Now) - 10) > 1e-6) problems.Add("BackgroundSeconds = " + session.BackgroundSeconds(fake.Now) + "（应为 10）");
                // 地点停留由 RegionController 累加（Play Mode 例程 RunDurations 测）；这里直接给大门 20 s / 有效 15 s
                session.Places.Get("seu_door_01").VisitCount = 1;
                session.Places.Get("seu_door_01").DwellSeconds = 20;
                session.Places.Get("seu_door_01").ActiveSeconds = 15;
                int mark = ResearchLog.Mark;
                session.End("test");                     // 140 s 结束：总 40 s、后台 10 s、有效 30 s
                var since = ResearchLog.Since(mark);
                var types = since.Select(l => FieldOf(l, "type")).ToList();
                int iDur = types.IndexOf("session_durations"), iEnd = types.IndexOf("session_end");
                if (iDur < 0 || iEnd < 0 || iDur > iEnd) problems.Add("session_durations 应在 session_end 之前：" + string.Join(",", types.ToArray()));
                string dur = iDur >= 0 ? since[iDur] : null;
                ExpectFields("session_durations", dur, problems,
                    "totalMs", "40000", "activeMs", "30000", "backgroundMs", "10000", "noPlaceMs", "20000", "noPlaceActiveMs", "15000",
                    "seu_door_01_visits", "1", "seu_door_01_dwellMs", "20000", "seu_door_01_activeMs", "15000",
                    "seu_qian_01_visits", "0", "seu_qian_01_dwellMs", "0", "seu_qian_01_activeMs", "0",
                    "seu_dlt_01_visits", "0", "seu_dlt_01_dwellMs", "0", "seu_dlt_01_activeMs", "0",
                    "seu_mei_01_visits", "0", "seu_mei_01_dwellMs", "0", "seu_mei_01_activeMs", "0");
                var fields = session.DurationFields(fake.Now);
                if (fields.Length % 2 != 0) problems.Add("DurationFields 不是成对的键值");
            }
            catch (Exception e)
            {
                problems.Add("异常：" + e.GetType().Name + " " + e.Message);
            }
            finally
            {
                if (ResearchSession.Current != null) ResearchSession.Current.End("test_reset");
                ResearchClock.Current = savedClock;
                ResearchLog.RootOverride = savedRoot;
            }
            lines.Add(Line(problems.Count == 0, "参观时长：进后台的时间单独累计（重复调用不重复计）；结束时在 session_end 前写 session_durations（总 / 有效 / 后台 / 没选地点 / 4 个地标各自的次数和停留）", problems));
            return lines;
        }

        static IEnumerator RunDurations(List<string> report)
        {
            StartTourSession(TourMode.A, "P210");
            yield return TourEditorRegression.Frames(3);
            var flow = ResearchFlow.Instance;
            var region = RegionController.Instance;
            var session = ResearchSession.Current;
            if (flow == null || region == null || session == null)
            {
                report.Add(Line(false, "参观时长", new[] { "缺少 ResearchFlow / RegionController / 会话" }));
                ResearchTestKit.ResetAll();
                yield break;
            }
            var fake = UseFakeClock();
            fake.Now = session.StartedAt; // 从会话开始算起，时间全由假时钟给
            int mark = ResearchLog.Mark;
            var problems = new List<string>();

            // 0–10 s 没选地点；10 s 进大门；40–60 s 摘头显（进后台）；70 s 离开；75 s 进梅庵；90 s 切回大门（重访）；98 s 结束参观。
            fake.Advance(10);
            region.Activate("seu_door_01", "test");
            yield return TourEditorRegression.Frames(1);
            fake.Advance(30);
            flow.SimulatePause(true);
            fake.Advance(20);
            flow.SimulatePause(false);
            yield return TourEditorRegression.Frames(1);
            fake.Advance(10);
            flow.OnLeaveClicked();
            fake.Advance(5);
            region.Activate("seu_mei_01", "test");
            yield return TourEditorRegression.Frames(1);
            fake.Advance(15);
            region.Activate("seu_door_01", "test"); // 切换：先离开梅庵（switch）再进大门
            yield return TourEditorRegression.Frames(1);
            fake.Advance(8);
            string sessionId = session.SessionId;
            flow.EndSession("user_end");
            yield return TourEditorRegression.Frames(2);

            var since = ResearchLog.Since(mark);
            var exits = since.Where(l => FieldOf(l, "type") == "region_exit").ToList();
            if (exits.Count != 3) problems.Add("region_exit 有 " + exits.Count + " 条（应为 3）");
            else
            {
                ExpectFields("大门第 1 次离开", exits[0], problems, "placeId", "seu_door_01", "reason", "user_leave", "durationMs", "60000", "activeMs", "40000");
                ExpectFields("梅庵离开（切换）", exits[1], problems, "placeId", "seu_mei_01", "reason", "switch", "durationMs", "15000", "activeMs", "15000");
                ExpectFields("大门第 2 次离开（结束参观）", exits[2], problems, "placeId", "seu_door_01", "durationMs", "8000", "activeMs", "8000");
            }
            string dur = since.LastOrDefault(l => FieldOf(l, "type") == "session_durations");
            ExpectFields("session_durations", dur, problems,
                "totalMs", "98000", "backgroundMs", "20000", "activeMs", "78000", "noPlaceMs", "15000", "noPlaceActiveMs", "15000",
                "seu_door_01_visits", "2", "seu_door_01_dwellMs", "68000", "seu_door_01_activeMs", "48000",
                "seu_mei_01_visits", "1", "seu_mei_01_dwellMs", "15000", "seu_mei_01_activeMs", "15000",
                "seu_qian_01_visits", "0", "seu_dlt_01_visits", "0");
            var onDisk = ReadEvents(sessionId, problems);
            if (!onDisk.Any(e => e.type == "session_durations")) problems.Add("events.jsonl 里没有 session_durations");
            report.Add(Line(problems.Count == 0, "参观时长：每次离开地点记钟表时长和有效时长（扣掉摘头显那段）；结束参观时汇总总时长 98 s、有效 78 s、没选地点 15 s、大门 2 次 68 s（有效 48 s）、梅庵 15 s", problems));

            // 普通导览不记研究日志（时长也不记）
            mark = ResearchLog.Mark;
            flow.StartSession(TourMode.Demo, "");
            yield return TourEditorRegression.Frames(2);
            fake.Advance(30);
            flow.EndSession("test");
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(ResearchLog.Mark == mark, "参观时长：普通导览不记", ResearchLog.Mark == mark ? null : new[] { "写了 " + (ResearchLog.Mark - mark) + " 行" }));
            ResearchTestKit.ResetAll();
            yield return TourEditorRegression.Frames(2);
        }
    }
}
#endif
