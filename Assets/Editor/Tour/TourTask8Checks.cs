#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using SRTP.Tour.Dev;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Vuforia;
using Object = UnityEngine.Object;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 8 的一键回归检查：新手引导、游览进度（集章）、地图、到访提示、完成总结、寻找提示，以及退出再进入 Play Mode 后进度保留。
    /// 第一阶段在 Play Mode 里按推荐路线模拟到访 4 个地标；第二阶段由 TourEditorRegression 退出、再进入 Play Mode 之后执行。
    /// 菜单 SRTP/编辑器回归/新手引导与进度检查（静态）可以在 Edit Mode 下单独跑静态部分。
    /// </summary>
    static class TourTask8Checks
    {
        const float SimDistance = 0.5f;
        const float SimWidth = 0.283f;
        const float ClearHalfHeight = 350f; // 路线第 2.6 节：视野中心约 ±10°

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("任务8 新手引导、游览进度与地图", Run);
            TourEditorRegression.RegisterAfterRestart("任务8 进度保留与首次启动引导", BeforeRestart, AfterRestart);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "任务8 " + title, problems);
        }

        static string Line(bool ok, string title, string detail)
        {
            return Line(ok, title, new[] { detail });
        }

        static void Click(Button button)
        {
            ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current), ExecuteEvents.pointerClickHandler);
        }

        static void Set(ObserverBehaviour observer, Status status)
        {
            TourTargetSimulator.SetStatus(observer, status, SimDistance, SimWidth);
        }

        // ---------------------------------------------------------------- 静态检查

        [MenuItem("SRTP/编辑器回归/新手引导与进度检查（静态）")]
        static void StaticMenu()
        {
            var lines = StaticChecks();
            Debug.Log("[TourTask8Checks] " + (lines.Any(l => l.StartsWith("FAIL ")) ? "FAIL" : "PASS") + "\n" + string.Join("\n", lines));
        }

        public static List<string> StaticChecks()
        {
            var lines = new List<string>();

            // 1. 缩略图：数据库每个目标一张，长边 256；原图仍在原处（原图的哈希由 E2 锁定）。
            var problems = new List<string>();
            var targets = TourLandmarkRules.ReadDatabaseTargets().Keys.ToList();
            foreach (string target in targets)
            {
                string source = "Assets/Editor/Vuforia/ImageTargetTextures/SEU_AR/" + target + "_scaled.jpg";
                if (!File.Exists(source)) problems.Add("原图不在原处：" + source);
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(ApplyTourProgress.ThumbnailRoot + "/" + target + ".jpg");
                if (texture == null) { problems.Add("缺少缩略图 " + target); continue; }
                if (Mathf.Max(texture.width, texture.height) != ApplyTourProgress.ThumbnailSize) problems.Add(target + " 尺寸 " + texture.width + "x" + texture.height);
            }
            var extra = Directory.GetFiles(ApplyTourProgress.ThumbnailRoot, "*.jpg").Select(Path.GetFileNameWithoutExtension).Except(targets).ToList();
            if (extra.Count > 0) problems.Add("多出的缩略图：" + string.Join("、", extra));
            lines.Add(Line(problems.Count == 0 && targets.Count == 15, "缩略图：" + targets.Count + " 个目标各一张、长边 " + ApplyTourProgress.ThumbnailSize + "，原图未移动", problems));

            // 2. 路线配置：大门 → 前工院 → 大礼堂 → 梅庵（2026-10-04 用户确认），每站有印章、缩略图和图钉位置。
            problems = new List<string>();
            var route = AssetDatabase.LoadAssetAtPath<TourRouteConfig>(ApplyTourProgress.RouteConfigPath);
            var expected = new[] { "seu_door_01", "seu_qian_01", "seu_dlt_01", "seu_mei_01" };
            if (route == null) problems.Add("没有 " + ApplyTourProgress.RouteConfigPath);
            else
            {
                if (!route.stops.Select(s => s.locationId).SequenceEqual(expected)) problems.Add("顺序=" + string.Join(",", route.stops.Select(s => s.locationId)));
                foreach (var stop in route.stops)
                {
                    if (stop.stamp == null) problems.Add(stop.locationId + " 没有印章");
                    if (Resources.Load<Texture2D>(stop.thumbnail) == null) problems.Add(stop.locationId + " 缩略图加载失败：" + stop.thumbnail);
                    if (stop.mapPixel.x < 0f || stop.mapPixel.y < 0f || stop.mapPixel.x > route.mapSize.x || stop.mapPixel.y > route.mapSize.y) problems.Add(stop.locationId + " 图钉在地图外");
                    if (route.NameOf(stop.locationId) == stop.locationId) problems.Add(stop.locationId + " 在地标目录里没有名字");
                }
                if (route.map == null || route.emptyStamp == null) problems.Add("缺少地图或空印章");
            }
            lines.Add(Line(problems.Count == 0, "路线配置：" + string.Join(" → ", expected.Select(id => route != null ? route.NameOf(id) : id)), problems));

            // 3. 新增贴图边长 ≤ 1024（路线第 2.7 节）
            problems = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ApplyTourProgress.Root }))
            {
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid));
                if (texture != null && Mathf.Max(texture.width, texture.height) > 1024) problems.Add(texture.name + " " + texture.width + "x" + texture.height);
            }
            lines.Add(Line(problems.Count == 0, "新增贴图边长 ≤ 1024", problems));

            // 4. 场景结构
            lines.AddRange(SceneChecks());

            // 5. 既有导览脚本的增量修改：只新增了静态事件
            var completed = typeof(QuizChallengeController).GetEvent("ChallengeCompleted", BindingFlags.Public | BindingFlags.Static);
            lines.Add(Line(completed != null && completed.EventHandlerType == typeof(Action<string, int, int>), "QuizChallengeController 新增静态事件 ChallengeCompleted(locationId, 答对, 题数)"));
            return lines;
        }

        static List<string> SceneChecks()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var canvases = Object.FindObjectsOfType<Canvas>(true);
            if (canvases.Length != 1) problems.Add("Canvas 数量 " + canvases.Length);
            var manager = Object.FindObjectsOfType<PanelManager>(true).FirstOrDefault();
            var onboarding = Object.FindObjectsOfType<OnboardingPanel>(true).FirstOrDefault();
            var progressPanel = Object.FindObjectsOfType<ProgressPanel>(true).FirstOrDefault();
            var summary = Object.FindObjectsOfType<TourSummaryPanel>(true).FirstOrDefault();
            var toast = Object.FindObjectsOfType<VisitToast>(true).FirstOrDefault();
            var hint = Object.FindObjectsOfType<SearchHint>(true).FirstOrDefault();
            var progress = Object.FindObjectsOfType<TourProgress>(true).FirstOrDefault();
            if (manager == null || onboarding == null || progressPanel == null || summary == null || toast == null || hint == null || progress == null || progress.route == null)
            {
                lines.Add(Line(false, "场景里的任务 8 对象", new[] { "缺少 PanelManager / 引导 / 进度 / 总结 / 到访提示 / 寻找提示 / TourProgress（或它的路线配置）" }));
                return lines;
            }
            Func<string, PanelManager.Entry> entry = id => manager.entries.FirstOrDefault(e => e.id == id);
            var progressEntry = entry(PanelManager.ProgressId);
            var helpEntry = entry(PanelManager.HelpId);
            var summaryEntry = entry(PanelManager.SummaryId);
            if (progressEntry == null || progressEntry.panel != progressPanel.gameObject || progressEntry.availability != PanelManager.Availability.Always) problems.Add("「进度」没有接到进度面板或不是始终可用");
            // 任务 12：新手引导（help）不在导航栏上了，从设置面板的「新手引导」打开。
            if (helpEntry == null || helpEntry.panel != onboarding.gameObject || helpEntry.availability != PanelManager.Availability.Always || helpEntry.navButton != null)
                problems.Add("新手引导没有作为不在导航栏上、始终可用的面板接到 PanelManager");
            if (summaryEntry == null || summaryEntry.panel != summary.gameObject || summaryEntry.navButton != null) problems.Add("完成总结没有作为不在导航栏上的互斥面板登记");
            foreach (var panel in new Component[] { onboarding, progressPanel, summary })
                if (panel.transform.parent == null || panel.transform.parent.name != "PanelArea") problems.Add(panel.name + " 不在 PanelArea 下");
            lines.Add(Line(problems.Count == 0, "场景结构：单 Canvas，引导 / 进度 / 总结接入 PanelManager", problems));

            // 可点击元素平贴在 Canvas 上：按钮及其所有上级都不旋转、z = 0。装饰性的印章、指北箭头、倒置的图钉可以旋转。
            // 地标手动选择（2026-10-15）起寻找提示改成地标选择卡，4 格是按钮：一并检查平贴，不再要求它不接收射线。
            problems = new List<string>();
            var canvas = canvases.Length > 0 ? canvases[0].transform : null;
            foreach (var root in new Component[] { onboarding, progressPanel, summary, hint })
                foreach (var button in root.GetComponentsInChildren<Button>(true))
                    for (var t = button.transform; t != null && t != canvas; t = t.parent)
                        if (t.localRotation != Quaternion.identity || Mathf.Abs(t.localPosition.z) > 1e-4f) { problems.Add(button.name + "（" + t.name + "）"); break; }
            // 到访提示只显示：没有按钮，图形都不接收射线。
            foreach (var overlay in new Component[] { toast })
            {
                if (overlay.GetComponentsInChildren<Selectable>(true).Length > 0) problems.Add(overlay.name + " 里有可交互控件");
                foreach (var graphic in overlay.GetComponentsInChildren<Graphic>(true))
                    if (graphic.raycastTarget) problems.Add(graphic.name + " 接收射线");
            }
            lines.Add(Line(problems.Count == 0, "按钮平贴（不旋转、z = 0，含地标选择卡）；到访提示没有按钮、不接收射线", problems));

            // 不进入视野中心 ±350：到访提示在上方，寻找提示在下方。
            problems = new List<string>();
            var toastRect = CanvasRect(toast.transform as RectTransform, canvas);
            var hintRect = CanvasRect(hint.transform as RectTransform, canvas);
            if (toastRect.yMin < ClearHalfHeight) problems.Add("到访提示下沿 y=" + toastRect.yMin.ToString("0"));
            if (hintRect.yMax > -ClearHalfHeight) problems.Add("寻找提示上沿 y=" + hintRect.yMax.ToString("0"));
            foreach (string name in new[] { "BottomNav", "HintText", "TopStatusBar" })
            {
                var other = canvas != null ? canvas.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(r => r.name == name) : null;
                if (other == null) continue;
                var rect = CanvasRect(other, canvas);
                if (rect.Overlaps(toastRect)) problems.Add("到访提示压住 " + name);
                if (rect.Overlaps(hintRect)) problems.Add("寻找提示压住 " + name);
            }
            lines.Add(Line(problems.Count == 0, "到访提示（y " + toastRect.yMin.ToString("0") + "～" + toastRect.yMax.ToString("0") + "）和寻找提示（y "
                + hintRect.yMin.ToString("0") + "～" + hintRect.yMax.ToString("0") + "）不进入视野中心 ±350、不压住状态条、提示文字和导航栏", problems));

            // 缺字：新界面里的静态文字，以及运行时会拼出来的文字（按各自的字体，含后备字体）。
            problems = new List<string>();
            foreach (var root in new Component[] { onboarding, progressPanel, summary, toast, hint })
                foreach (var text in root.GetComponentsInChildren<TMP_Text>(true))
                    CheckChars(text.font, text.text, text.name, problems);
            var body = progressPanel.theme != null ? progressPanel.theme.bodyFont : null;
            var title = progressPanel.theme != null && progressPanel.theme.titleFont != null ? progressPanel.theme.titleFont : body;
            foreach (var page in ApplyTourProgress.OnboardingPages)
            {
                CheckChars(title, page[0], "引导标题", problems);
                CheckChars(body, page[1] + page[2], "引导文字", problems);
            }
            var route = progress.route;
            foreach (var stop in route.stops)
            {
                string name = route.NameOf(stop.locationId);
                CheckChars(body, "已点亮：" + name + " 4 / 4", "到访提示", problems);
                CheckChars(title, name, "地标名", problems);
                CheckChars(body, progressPanel.currentPrefix + progressPanel.challengeText + progressPanel.visitedText + progressPanel.unvisitedText + progressPanel.nextText + name, "路线清单", problems);
            }
            CheckChars(title, "已点亮 4 / 4" + TourSummaryPanel.ChallengeText(10, 12, summary.noChallengeText) + summary.noChallengeText, "总结数值", problems);
            lines.Add(Line(problems.Count == 0, "新界面文字没有缺字（含运行时拼出的提示、状态和数值）", problems));
            return lines;
        }

        static void CheckChars(TMP_FontAsset font, string text, string where, List<string> problems)
        {
            if (font == null || string.IsNullOrEmpty(text)) return;
            uint[] missing;
            if (!font.HasCharacters(text, out missing, true, false))
                problems.Add(where + " 缺字「" + new string(missing.Distinct().Select(u => (char)u).ToArray()) + "」（" + font.name + "）");
        }

        /// <summary>RectTransform 在 Canvas 坐标系里的矩形（Canvas 中心为原点，单位与布局相同）。</summary>
        static Rect CanvasRect(RectTransform rect, Transform canvas)
        {
            if (rect == null || canvas == null) return new Rect();
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var a = canvas.InverseTransformPoint(corners[0]);
            var b = canvas.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        // ---------------------------------------------------------------- Play Mode：第一阶段

        sealed class Context
        {
            public PanelManager Manager;
            public TourProgress Progress;
            public OnboardingPanel Onboarding;
            public ProgressPanel Panel;
            public TourSummaryPanel Summary;
            public VisitToast Toast;
            public QuizChallengeController Quiz;
            public Button ProgressNav, HelpNav;
            // 任务 12：HelpNav 是设置面板里的「新手引导」按钮，要先用 SettingsNav 打开设置面板才点得到。
            public Button SettingsNav, SettingsClose;
            public ObserverBehaviour Door, Qian, Hall, Mei;
        }

        static Context Find(List<string> report)
        {
            var observers = TourTargetSimulator.EnabledObservers();
            Func<string, ObserverBehaviour> target = n => observers.FirstOrDefault(o => o.TargetName == n);
            var c = new Context
            {
                Manager = PanelManager.Instance,
                Progress = TourProgress.Instance,
                Onboarding = Object.FindObjectOfType<OnboardingPanel>(true),
                Panel = Object.FindObjectOfType<ProgressPanel>(true),
                Summary = Object.FindObjectOfType<TourSummaryPanel>(true),
                Toast = Object.FindObjectOfType<VisitToast>(true),
                Quiz = Object.FindObjectOfType<QuizChallengeController>(true),
                Door = target("door8"),
                Qian = target("qian11"),
                Hall = target("hall11"),
                Mei = target("mei11"),
            };
            if (c.Manager != null)
            {
                var progressEntry = c.Manager.entries.FirstOrDefault(e => e.id == PanelManager.ProgressId);
                var settingsEntry = c.Manager.entries.FirstOrDefault(e => e.id == PanelManager.SettingsId);
                var settings = Object.FindObjectOfType<SettingsPanel>(true);
                c.ProgressNav = progressEntry != null ? progressEntry.navButton : null;
                c.SettingsNav = settingsEntry != null ? settingsEntry.navButton : null;
                c.HelpNav = settings != null ? settings.onboardingButton : null;
                c.SettingsClose = settings != null ? settings.closeButton : null;
            }
            bool ok = c.Manager != null && c.Progress != null && c.Onboarding != null && c.Panel != null && c.Summary != null && c.Toast != null
                && c.Quiz != null && c.ProgressNav != null && c.HelpNav != null && c.SettingsNav != null && c.SettingsClose != null && c.Door != null && c.Qian != null && c.Hall != null && c.Mei != null;
            if (!ok) report.Add(Line(false, "Play Mode 对象", new[] { "缺少 PanelManager / TourProgress / 新面板 / 导航按钮 / door8 / qian11 / hall11 / mei11" }));
            return ok ? c : null;
        }

        static IEnumerator Run(List<string> report)
        {
            report.AddRange(StaticChecks());
            var c = Find(report);
            if (c == null) yield break;
            var route = c.Progress.route;
            foreach (var o in new[] { c.Door, c.Qian, c.Hall, c.Mei }) Set(o, Status.NO_POSE);
            c.Manager.CloseCurrent();
            if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
            yield return TourEditorRegression.Seconds(0.5);
            // 先清空再放开弹窗：前面各任务的检查期间可能已经"集齐"，总结在等弹窗放开。
            c.Progress.ResetProgress();
            TourProgress.SuppressPopups = false;

            var steps = Onboarding(c, report);
            while (steps.MoveNext()) yield return steps.Current;
            steps = ResetConfirm(c, report);
            while (steps.MoveNext()) yield return steps.Current;
            steps = Visits(c, report);
            while (steps.MoveNext()) yield return steps.Current;
            steps = ProgressPages(c, report);
            while (steps.MoveNext()) yield return steps.Current;

            // 存档内容（第二阶段会在重启后再核对一次）
            var problems = new List<string>();
            var saved = ReadSave(problems);
            if (saved != null)
            {
                int visited = saved.landmarks.Count(l => l.visited);
                if (visited != 4) problems.Add("到访 " + visited);
                if (saved.landmarks.Count(l => l.narrationDone) != 1) problems.Add("听完讲解 " + saved.landmarks.Count(l => l.narrationDone));
                if (!saved.summaryShown) problems.Add("summaryShown=false");
            }
            report.Add(Line(problems.Count == 0, "存档 " + TourProgress.FileName + " 记下 4 / 4、听完讲解 1、已弹过总结", problems));

            c.Manager.CloseCurrent();
            if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
            foreach (var o in new[] { c.Door, c.Qian, c.Hall, c.Mei }) Set(o, Status.NO_POSE);
            OnboardingPanel.MarkSeen();
            TourProgress.SuppressPopups = true; // 之后其他任务的检查照旧不弹
            yield return TourEditorRegression.Seconds(0.4);
        }

        static TourProgressData ReadSave(List<string> problems)
        {
            try
            {
                if (!File.Exists(TourProgress.FilePath)) { problems.Add("没有存档文件 " + TourProgress.FilePath); return null; }
                return JsonUtility.FromJson<TourProgressData>(File.ReadAllText(TourProgress.FilePath));
            }
            catch (Exception e)
            {
                problems.Add("存档读取失败：" + e.Message);
                return null;
            }
        }

        // ---- 1. 新手引导
        static IEnumerator Onboarding(Context c, List<string> report)
        {
            // 清空存档（进度已在上面清空 + 删除引导标记），走一遍启动流程。
            PlayerPrefs.DeleteKey(OnboardingPanel.SeenKey);
            c.Progress.ShowOnboardingIfFirstRun();
            yield return TourEditorRegression.Seconds(c.Progress.onboardingDelay + 0.6);
            report.Add(Line(c.Manager.CurrentId == PanelManager.HelpId && c.Onboarding.PageIndex == 0 && c.Progress.VisitedCount == 0,
                "清空存档后启动：自动打开新手引导第 1 页", "CurrentId=" + c.Manager.CurrentId + " 页=" + c.Onboarding.PageIndex));

            for (int page = 0; page < 3; page++)
            {
                var problems = new List<string>();
                var spec = ApplyTourProgress.OnboardingPages[page];
                if (c.Onboarding.PageIndex != page) problems.Add("页=" + c.Onboarding.PageIndex);
                if (c.Onboarding.titleText.text != spec[0] || c.Onboarding.line1Text.text != spec[1] || c.Onboarding.line2Text.text != spec[2]) problems.Add("文字与确认稿不一致");
                if (c.Onboarding.pageText.text != (page + 1) + " / 3") problems.Add("页码=" + c.Onboarding.pageText.text);
                for (int i = 0; i < c.Onboarding.pages.Length; i++)
                    if (c.Onboarding.pages[i].illustration.activeSelf != (i == page)) problems.Add("示意图 " + (i + 1) + (i == page ? " 没显示" : " 也显示了"));
                var art = c.Onboarding.pages[page].illustration;
                if (art.GetComponentsInChildren<Graphic>(false).Length == 0) problems.Add("示意图是空的");
                bool last = page == 2;
                if (c.Onboarding.skipButton.gameObject.activeSelf == last) problems.Add(last ? "最后一页还显示「跳过」" : "没有「跳过」");
                if (c.Onboarding.nextLabel.text != (last ? "开始游览" : "下一步")) problems.Add("按钮=" + c.Onboarding.nextLabel.text);
                report.Add(Line(problems.Count == 0, "引导第 " + (page + 1) + " 页：示意图 + 两行文字 + 「" + (last ? "开始游览" : "下一步") + "」" + (last ? "" : "「跳过」"), problems));
                report.AddRange(TourEditorRegression.CheckButtons("任务8 引导第 " + (page + 1) + " 页", c.Onboarding.transform));
                TourEditorRegression.PanelShot("80_新手引导第" + (page + 1) + "页");
                Click(c.Onboarding.nextButton);
                yield return TourEditorRegression.Seconds(0.5);
            }
            report.Add(Line(c.Manager.CurrentId == "" && OnboardingPanel.HasSeen, "「开始游览」关闭引导并记住已看过", "CurrentId=" + c.Manager.CurrentId));

            c.Progress.ShowOnboardingIfFirstRun();
            yield return TourEditorRegression.Seconds(c.Progress.onboardingDelay + 0.6);
            report.Add(Line(c.Manager.CurrentId == "", "看过之后再启动不再自动弹出", "CurrentId=" + c.Manager.CurrentId));

            // 「设置」→「新手引导」重看，「跳过」（任务 12 起导航栏的「帮助」换成了「设置」）
            PlayerPrefs.DeleteKey(OnboardingPanel.SeenKey);
            Click(c.SettingsNav);
            yield return TourEditorRegression.Seconds(0.5);
            Click(c.HelpNav);
            yield return TourEditorRegression.Seconds(0.5);
            bool opened = c.Manager.CurrentId == PanelManager.HelpId && c.Onboarding.PageIndex == 0;
            Click(c.Onboarding.nextButton);
            yield return TourEditorRegression.Seconds(0.3);
            Click(c.Onboarding.skipButton);
            yield return TourEditorRegression.Seconds(0.5);
            report.Add(Line(opened && c.Manager.CurrentId == "" && OnboardingPanel.HasSeen, "「设置」→「新手引导」打开引导第 1 页；「跳过」关闭并记住已看过",
                "打开=" + opened + " CurrentId=" + c.Manager.CurrentId + " 已看过=" + OnboardingPanel.HasSeen));
            Click(c.SettingsNav);
            yield return TourEditorRegression.Seconds(0.5);
            Click(c.HelpNav);
            yield return TourEditorRegression.Seconds(0.5);
            bool reopened = c.Manager.CurrentId == PanelManager.HelpId && c.Onboarding.PageIndex == 0;
            Click(c.SettingsNav); // 引导开着时点「设置」：切回设置面板（面板互斥）
            yield return TourEditorRegression.Seconds(0.5);
            bool back = c.Manager.CurrentId == PanelManager.SettingsId;
            Click(c.SettingsClose);
            yield return TourEditorRegression.Seconds(0.5);
            report.Add(Line(reopened && back && c.Manager.CurrentId == "", "再次从「设置」→「新手引导」从第 1 页开始重看；点「设置」切回设置面板，「关闭」关上",
                "重看=" + reopened + " 切回设置=" + back + " CurrentId=" + c.Manager.CurrentId));
        }

        // ---- 2. 重置进度的二次确认
        static IEnumerator ResetConfirm(Context c, List<string> report)
        {
            Set(c.Door, Status.TRACKED);
            yield return TourEditorRegression.Seconds(5.4);
            Set(c.Door, Status.NO_POSE);
            yield return TourEditorRegression.Seconds(0.3);
            int before = c.Progress.VisitedCount;

            Click(c.ProgressNav);
            yield return TourEditorRegression.Seconds(0.6);
            Click(c.Panel.resetButton);
            yield return TourEditorRegression.Seconds(0.3);
            var problems = new List<string>();
            if (before != 1) problems.Add("重置前到访数=" + before);
            if (!c.Panel.Confirming || !c.Panel.confirmGroup.activeSelf || c.Panel.resetButton.gameObject.activeSelf) problems.Add("没有进入确认状态");
            if (c.Progress.VisitedCount != 1) problems.Add("还没确认就清空了");
            report.Add(Line(problems.Count == 0, "点「重置进度」先原地要求确认，进度不变", problems));
            report.AddRange(TourEditorRegression.CheckButtons("任务8 重置确认", c.Panel.transform));
            TourEditorRegression.PanelShot("88_重置确认");

            Click(c.Panel.cancelButton);
            yield return TourEditorRegression.Seconds(0.3);
            report.Add(Line(!c.Panel.Confirming && c.Panel.resetButton.gameObject.activeSelf && c.Progress.VisitedCount == 1, "「取消」退出确认，进度不变"));

            Click(c.Panel.resetButton);
            yield return TourEditorRegression.Seconds(c.Panel.confirmSeconds + 0.4);
            report.Add(Line(!c.Panel.Confirming && c.Progress.VisitedCount == 1, "确认状态 " + c.Panel.confirmSeconds + " s 不操作自动取消"));

            Click(c.Panel.resetButton);
            yield return TourEditorRegression.Seconds(0.3);
            Click(c.Panel.confirmButton);
            yield return TourEditorRegression.Seconds(0.3);
            problems = new List<string>();
            if (c.Progress.VisitedCount != 0) problems.Add("到访数=" + c.Progress.VisitedCount);
            var saved = ReadSave(problems);
            if (saved != null && saved.landmarks.Any(l => l.visited || l.trackedSeconds > 0f)) problems.Add("存档里还有到访记录");
            if (c.Panel.countText.text != "已点亮 0 / 4") problems.Add("计数=" + c.Panel.countText.text);
            report.Add(Line(problems.Count == 0, "「确认重置」清空进度并写进存档", problems));
            Click(c.ProgressNav);
            yield return TourEditorRegression.Seconds(0.5);
        }

        // ---- 3. 按推荐路线到访
        static IEnumerator Visits(Context c, List<string> report)
        {
            var route = c.Progress.route;
            int toasts = VisitToast.ShownCount, sounds = VisitToast.SoundCount;

            // 大门：识别 3 s 后丢失 → 还没到访；再识别 2.4 s → 累计约 5.4 s 点亮。同时开始讲解，让它播完（检查"听完讲解"）。
            Set(c.Door, Status.TRACKED);
            yield return TourEditorRegression.Frames(2);
            NarrationPlayback.PlayOrResume();
            yield return TourEditorRegression.Seconds(3.0);
            Set(c.Door, Status.NO_POSE);
            yield return TourEditorRegression.Frames(3);
            var door = c.Progress.Get("seu_door_01");
            report.Add(Line(!door.visited && door.trackedSeconds > 2.5f && door.trackedSeconds < 3.6f, "大门识别累计 " + door.trackedSeconds.ToString("0.0") + " s：还没有到访"));
            Set(c.Door, Status.TRACKED);
            yield return TourEditorRegression.Seconds(2.4);
            report.Add(Line(door.visited && door.visitedBy == "tracked" && c.Progress.VisitedCount == 1,
                "大门再识别 2.4 s（累计 " + door.trackedSeconds.ToString("0.0") + " s）后点亮", "visitedBy=" + door.visitedBy + " 到访=" + c.Progress.VisitedCount));
            report.Add(Line(c.Toast.IsShowing && VisitToast.LastMessage == "已点亮：四牌楼大门 1 / 4" && VisitToast.ShownCount == toasts + 1 && VisitToast.SoundCount == sounds + 1,
                "到访提示「已点亮：四牌楼大门 1 / 4」并播放音效", "提示=" + VisitToast.LastMessage + " 次数=" + (VisitToast.ShownCount - toasts) + " 音效=" + (VisitToast.SoundCount - sounds)));
            TourEditorRegression.PanelShot("84_到访提示");
            Set(c.Door, Status.NO_POSE);
            for (int i = 0; i < 40 && NarrationPlayback.State == NarrationState.Playing; i++) yield return TourEditorRegression.Seconds(0.5);
            var clip = NarrationManager.Instance != null ? NarrationManager.Instance.currentClip : null;
            report.Add(Line(door.narrationDone && c.Progress.NarrationDoneCount == 1, "大门讲解播完（累计 " + door.narrationSeconds.ToString("0.0") + " s / "
                + (clip != null ? clip.length.ToString("0.0") : "?") + " s ≥ 90%）记为听完 1 个"));

            // 前工院：识别 5.3 s 点亮；挑战做两次（第一次全选 A，第二次全对），取最好一次。
            Set(c.Qian, Status.TRACKED);
            yield return TourEditorRegression.Seconds(5.3);
            var qian = c.Progress.Get("seu_qian_01");
            report.Add(Line(qian.visited && c.Progress.VisitedCount == 2 && VisitToast.LastMessage == "已点亮：前工院 2 / 4", "前工院识别 5.3 s 后点亮 2 / 4", "提示=" + VisitToast.LastMessage));
            var results = new List<int[]>();
            Action<string, int, int> record = (id, correct, total) => results.Add(new[] { correct, total });
            QuizChallengeController.ChallengeCompleted += record;
            var questionsField = typeof(QuizChallengeController).GetField("currentQuestions", BindingFlags.NonPublic | BindingFlags.Instance);
            var indexField = typeof(QuizChallengeController).GetField("currentQuestionIndex", BindingFlags.NonPublic | BindingFlags.Instance);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                c.Quiz.StartChallenge();
                yield return TourEditorRegression.Seconds(0.4);
                for (int guard = 0; guard < 10 && c.Quiz.successPanel != null && !c.Quiz.successPanel.activeInHierarchy; guard++)
                {
                    int answer = 0;
                    if (attempt == 1 && questionsField != null && indexField != null)
                    {
                        var questions = questionsField.GetValue(c.Quiz) as QuizChallengeController.QuizQuestion[];
                        int index = (int)indexField.GetValue(c.Quiz);
                        if (questions != null && index >= 0 && index < questions.Length) answer = questions[index].correctAnswerIndex;
                    }
                    c.Quiz.SelectAnswer(answer);
                    yield return TourEditorRegression.Frames(2);
                    c.Quiz.NextQuestion();
                    yield return TourEditorRegression.Frames(2);
                }
                yield return TourEditorRegression.Seconds(0.3);
                c.Quiz.CloseChallenge();
                yield return TourEditorRegression.Seconds(0.3);
            }
            QuizChallengeController.ChallengeCompleted -= record;
            var problems = new List<string>();
            if (results.Count != 2) problems.Add("挑战完成事件 " + results.Count + " 次");
            else
            {
                var best = results[0][0] * results[1][1] >= results[1][0] * results[0][1] ? results[0] : results[1];
                if (qian.challengeAttempts != 2 || qian.bestCorrect != best[0] || qian.bestTotal != best[1])
                    problems.Add("记录=" + qian.challengeAttempts + " 次 " + qian.bestCorrect + "/" + qian.bestTotal + "，应为 2 次 " + best[0] + "/" + best[1]);
                if (results[1][0] != results[1][1]) problems.Add("第二次没有全对：" + results[1][0] + "/" + results[1][1]);
            }
            report.Add(Line(problems.Count == 0, "前工院挑战两次（" + string.Join("、", results.Select(r => r[0] + "/" + r[1])) + "）：已完成挑战，取最好一次", problems));
            Set(c.Qian, Status.NO_POSE);

            // 大礼堂：只识别 1 s，丢失后讲解播满 10 s 点亮。
            Set(c.Hall, Status.TRACKED);
            yield return TourEditorRegression.Seconds(1.0);
            NarrationPlayback.PlayOrResume();
            yield return TourEditorRegression.Frames(2);
            Set(c.Hall, Status.NO_POSE);
            yield return TourEditorRegression.Seconds(10.4);
            var hall = c.Progress.Get("seu_dlt_01");
            report.Add(Line(hall.visited && hall.visitedBy == "narration" && hall.trackedSeconds < 2f && c.Progress.VisitedCount == 3 && VisitToast.LastMessage == "已点亮：大礼堂 3 / 4",
                "大礼堂识别 " + hall.trackedSeconds.ToString("0.0") + " s、讲解 " + hall.narrationSeconds.ToString("0.0") + " s：靠讲解点亮 3 / 4", "visitedBy=" + hall.visitedBy + " 提示=" + VisitToast.LastMessage));
            if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();

            // 梅庵：识别 5.3 s → 4 / 4，到访提示播完后自动弹出完成总结。
            Set(c.Mei, Status.TRACKED);
            yield return TourEditorRegression.Seconds(5.3);
            var mei = c.Progress.Get("seu_mei_01");
            report.Add(Line(mei.visited && c.Progress.VisitedCount == 4 && VisitToast.LastMessage == "已点亮：梅庵 4 / 4" && VisitToast.ShownCount == toasts + 4,
                "梅庵识别 5.3 s 后点亮 4 / 4（共弹出 4 次到访提示）", "提示=" + VisitToast.LastMessage + " 次数=" + (VisitToast.ShownCount - toasts)));
            yield return TourEditorRegression.Seconds(c.Progress.summaryDelay + 0.8);
            int correct, questionsTotal;
            c.Progress.ChallengeTotals(out correct, out questionsTotal);
            problems = new List<string>();
            if (c.Manager.CurrentId != PanelManager.SummaryId) problems.Add("CurrentId=" + c.Manager.CurrentId);
            if (!c.Progress.Data.summaryShown) problems.Add("summaryShown=false");
            if (c.Summary.visitedValue.text != "4 / 4") problems.Add("到访=" + c.Summary.visitedValue.text);
            if (c.Summary.narrationValue.text != "1 / 4") problems.Add("听完讲解=" + c.Summary.narrationValue.text);
            string challenge = TourSummaryPanel.ChallengeText(correct, questionsTotal, c.Summary.noChallengeText);
            if (c.Summary.challengeValue.text != challenge || questionsTotal != qian.bestTotal) problems.Add("正确率=" + c.Summary.challengeValue.text + "，应为 " + challenge);
            for (int i = 0; i < route.Count; i++)
                if (c.Summary.stamps[i].sprite != route.stops[i].stamp) problems.Add("第 " + (i + 1) + " 枚印章不对");
            report.Add(Line(problems.Count == 0, "集齐后自动弹出完成总结：到访 4 / 4、听完讲解 1 / 4、挑战正确率 " + challenge, problems));
            report.AddRange(TourEditorRegression.CheckButtons("任务8 完成总结", c.Summary.transform));
            TourEditorRegression.PanelShot("87_完成总结");

            Click(c.Summary.restartButton);
            yield return TourEditorRegression.Seconds(0.3);
            bool confirming = c.Summary.Confirming && c.Summary.confirmGroup.activeSelf;
            report.AddRange(TourEditorRegression.CheckButtons("任务8 完成总结（重新开始确认）", c.Summary.transform));
            Click(c.Summary.cancelButton);
            yield return TourEditorRegression.Seconds(0.3);
            report.Add(Line(confirming && !c.Summary.Confirming && c.Progress.VisitedCount == 4, "「重新开始」同样要二次确认，「取消」不清空"));
            Click(c.Summary.GetComponentsInChildren<Button>(true).First(b => b.name == "SummaryCloseButton"));
            yield return TourEditorRegression.Seconds(0.5);
            report.Add(Line(c.Manager.CurrentId == "", "完成总结「关闭」"));
            Set(c.Mei, Status.NO_POSE);
            yield return TourEditorRegression.Seconds(3.0);
            report.Add(Line(c.Manager.CurrentId == "", "总结只自动弹出一次", "CurrentId=" + c.Manager.CurrentId));
        }

        // ---- 4. 进度页与地图页（4 / 4，当前地点：大门）
        static IEnumerator ProgressPages(Context c, List<string> report)
        {
            var route = c.Progress.route;
            Set(c.Door, Status.TRACKED);
            yield return TourEditorRegression.Seconds(0.5);
            Click(c.ProgressNav);
            yield return TourEditorRegression.Seconds(0.6);
            var problems = new List<string>();
            var expectedStatus = new[] { "已到访", "已完成挑战", "已到访", "已到访" };
            if (c.Manager.CurrentId != PanelManager.ProgressId || c.Panel.ShowingMap) problems.Add("没有打开进度页");
            for (int i = 0; i < route.Count; i++)
            {
                var card = c.Panel.cards[i];
                if (card.nameText.text != route.NameOf(route.stops[i].locationId)) problems.Add("卡片 " + (i + 1) + " 名称=" + card.nameText.text);
                if (card.statusText.text != expectedStatus[i]) problems.Add("卡片 " + (i + 1) + " 状态=" + card.statusText.text);
                if (card.stamp.sprite != route.stops[i].stamp) problems.Add("卡片 " + (i + 1) + " 没有盖上印章");
                if (card.thumbnail.texture == null) problems.Add("卡片 " + (i + 1) + " 没有缩略图");
                if (card.star.gameObject.activeSelf != (i == 1)) problems.Add("卡片 " + (i + 1) + " 挑战星标=" + card.star.gameObject.activeSelf);
                if (card.highlight.gameObject.activeSelf != (i == 0)) problems.Add("卡片 " + (i + 1) + " 当前地点高亮=" + card.highlight.gameObject.activeSelf);
            }
            if (c.Panel.countText.text != "已点亮 4 / 4") problems.Add("计数=" + c.Panel.countText.text);
            if (!c.Panel.summaryButton.gameObject.activeSelf) problems.Add("集齐后没有「查看总结」");
            report.Add(Line(problems.Count == 0, "进度页：4 张卡片（缩略图、名称、状态、印章、挑战星标），已点亮 4 / 4，当前地点高亮", problems));
            report.AddRange(TourEditorRegression.CheckButtons("任务8 进度页", c.Panel.transform));
            TourEditorRegression.PanelShot("85_进度页");

            Click(c.Panel.mapTab);
            yield return TourEditorRegression.Seconds(0.4);
            problems = new List<string>();
            var theme = c.Panel.theme;
            if (!c.Panel.ShowingMap || !c.Panel.mapPage.activeSelf || c.Panel.progressPage.activeSelf) problems.Add("没有切到地图页");
            for (int i = 0; i < route.Count; i++)
            {
                var pin = c.Panel.pins[i];
                if (pin.fill.color != theme.accentColor) problems.Add("图钉 " + (i + 1) + " 不是已到访的金色");
                if (pin.ring.gameObject.activeSelf != (i == 0)) problems.Add("图钉 " + (i + 1) + " 当前地点光环=" + pin.ring.gameObject.activeSelf);
                if (pin.label.text != route.NameOf(route.stops[i].locationId) || pin.number.text != (i + 1).ToString()) problems.Add("图钉 " + (i + 1) + " 文字不对");
                var row = c.Panel.rows[i];
                if (row.highlight.gameObject.activeSelf != (i == 0)) problems.Add("清单第 " + (i + 1) + " 行高亮=" + row.highlight.gameObject.activeSelf);
            }
            if (!c.Panel.rows[0].statusText.text.StartsWith(c.Panel.currentPrefix)) problems.Add("第 1 行没有标「当前位置」：" + c.Panel.rows[0].statusText.text);
            if (c.Panel.routeCountText.text != "已点亮 4 / 4") problems.Add("计数=" + c.Panel.routeCountText.text);
            report.Add(Line(problems.Count == 0, "地图页：4 个图钉都变金色，当前地点（大门）有光环、清单第 1 行高亮", problems));
            report.AddRange(TourEditorRegression.CheckButtons("任务8 地图页", c.Panel.transform));
            TourEditorRegression.PanelShot("86_地图页");
            report.Add(TourEditorRegression.PerfLine("任务8 识别 door8 + 进度面板地图页"));

            // 查看页面不应改动进度：记下当前数据，最后比较。
            var saved = JsonUtility.ToJson(c.Progress.Data);
            Set(c.Door, Status.NO_POSE);
            yield return TourEditorRegression.Seconds(0.3);

            Click(c.Panel.progressTab);
            yield return TourEditorRegression.Seconds(0.3);
            Click(c.Panel.summaryButton);
            yield return TourEditorRegression.Seconds(0.6);
            report.Add(Line(c.Manager.CurrentId == PanelManager.SummaryId, "进度页「查看总结」打开总结（进度面板随之关闭）", "CurrentId=" + c.Manager.CurrentId));
            c.Manager.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            report.Add(Line(JsonUtility.ToJson(c.Progress.Data) == saved, "查看页面不改动进度"));
        }

        // ---------------------------------------------------------------- 第二阶段：退出再进入 Play Mode

        /// <summary>Edit Mode 下：确认存档在磁盘上，清掉新手引导标记（模拟"清空了引导标记、保留进度"的首次启动）。</summary>
        static void BeforeRestart(List<string> report)
        {
            var problems = new List<string>();
            var saved = ReadSave(problems);
            if (saved != null && saved.landmarks.Count(l => l.visited) != 4) problems.Add("到访 " + saved.landmarks.Count(l => l.visited));
            report.Add(Line(problems.Count == 0, "退出 Play Mode 后存档仍在磁盘上（4 / 4）", problems));
            PlayerPrefs.DeleteKey(OnboardingPanel.SeenKey);
            PlayerPrefs.Save();
            report.Add("INFO 任务8 重启前清掉新手引导标记，保留进度存档");
        }

        static IEnumerator AfterRestart(List<string> report)
        {
            var c = Find(report);
            if (c == null) yield break;
            yield return TourEditorRegression.Seconds(1.0); // 启动后约 1 s 打开引导；回归在启动 4.5 s 后才到这里

            var problems = new List<string>();
            var qian = c.Progress.Get("seu_qian_01");
            if (c.Progress.VisitedCount != 4) problems.Add("到访 " + c.Progress.VisitedCount);
            if (c.Progress.NarrationDoneCount != 1) problems.Add("听完讲解 " + c.Progress.NarrationDoneCount);
            if (qian == null || qian.challengeAttempts != 2 || qian.bestTotal <= 0) problems.Add("前工院挑战成绩没有保留");
            if (!c.Progress.Data.summaryShown) problems.Add("summaryShown 没有保留");
            report.Add(Line(problems.Count == 0, "退出再进入 Play Mode 后进度保留：4 / 4、听完讲解 1、前工院挑战 "
                + (qian != null ? qian.bestCorrect + "/" + qian.bestTotal : "?"), problems));
            report.Add(Line(c.Manager.CurrentId == PanelManager.HelpId && c.Onboarding.PageIndex == 0, "清掉引导标记后启动：自动打开新手引导",
                "CurrentId=" + c.Manager.CurrentId));
            TourEditorRegression.PanelShot("90_重启后_新手引导");

            Click(c.Onboarding.skipButton);
            yield return TourEditorRegression.Seconds(0.5);
            Click(c.ProgressNav);
            yield return TourEditorRegression.Seconds(0.6);
            problems = new List<string>();
            if (c.Panel.countText.text != "已点亮 4 / 4") problems.Add("计数=" + c.Panel.countText.text);
            var expectedStatus = new[] { "已到访", "已完成挑战", "已到访", "已到访" };
            for (int i = 0; i < c.Panel.cards.Length; i++)
                if (c.Panel.cards[i].statusText.text != expectedStatus[i]) problems.Add("卡片 " + (i + 1) + "=" + c.Panel.cards[i].statusText.text);
            report.Add(Line(problems.Count == 0 && c.Manager.CurrentId == PanelManager.ProgressId, "重启后进度页显示已点亮 4 / 4", problems));
            report.AddRange(TourEditorRegression.CheckButtons("任务8 重启后进度页", c.Panel.transform));
            TourEditorRegression.PanelShot("91_重启后_进度页");
            c.Manager.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
        }
    }
}
#endif
