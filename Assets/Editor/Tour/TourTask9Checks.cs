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
using Image = UnityEngine.UI.Image;
using Object = UnityEngine.Object;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 9 的一键回归检查：问答挑战的题库、答题反馈和结算。
    /// - 静态：题库资源能读到、4 个地标各有 3～5 道已校核的题、每题字段齐全；全部题目和界面文字不缺字；选项按钮 ≥ 700×90、文字 ≥ 36 号；
    ///   答题界面没有 Canvas / 滚动 / 拖动控件，按钮平贴；答对特效没有灯光、粒子上限合计 ≤ 200；QuizChallengeController 的增量接口。
    /// - Play Mode：大门挑战的完整流程（答对、答错、结算、进度页星级，逐项检查并截图）；临时题库的 3 题、4 题、5 题组各全对一次、全错一次；
    ///   4 个地标的正式题库各全对一次、全错一次；开发模式与未校核题目；倒计时（默认关闭，打开后超时算答错）；题库为空时的占位题；可点击性。
    ///   临时题库通过 QuizBank.TestOverride 注入，题库资源本身不改；检查前后保存、还原游览进度，不影响其他任务的检查。
    /// 菜单 SRTP/编辑器回归/问答挑战检查（静态）可以在 Edit Mode 下单独跑静态部分。
    /// </summary>
    static class TourTask9Checks
    {
        const float SimDistance = 0.5f;
        const float SimWidth = 0.283f;
        static readonly Vector2 MinOption = new Vector2(700f, 90f);
        const float MinOptionFont = 36f;
        const int MaxParticles = 200;

        /// <summary>每个地标用来模拟识别的目标（与任务 8 相同）。</summary>
        static readonly string[,] Targets = { { "seu_door_01", "door8" }, { "seu_dlt_01", "hall11" }, { "seu_mei_01", "mei11" }, { "seu_qian_01", "qian11" } };

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("任务9 问答挑战", Run);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "任务9 " + title, problems);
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

        /// <summary>逐位相等。Vector2 的 == 有 1e-5 的容差，比 x = ±176 处 float 的 1 ulp（1.5e-5）还小，这里写明是精确比较。</summary>
        static bool SamePosition(Vector2 a, Vector2 b)
        {
            return a.x == b.x && a.y == b.y;
        }

        static string Exact(Vector2 v)
        {
            return "(" + v.x.ToString("R") + ", " + v.y.ToString("R") + ")";
        }

        static bool Near(Color a, Color b, float tolerance = 0.02f)
        {
            return Mathf.Abs(a.r - b.r) < tolerance && Mathf.Abs(a.g - b.g) < tolerance && Mathf.Abs(a.b - b.b) < tolerance && Mathf.Abs(a.a - b.a) < tolerance;
        }

        // ---------------------------------------------------------------- 静态检查

        [MenuItem("SRTP/编辑器回归/问答挑战检查（静态）")]
        static void StaticMenu()
        {
            var lines = StaticChecks();
            Debug.Log("[TourTask9Checks] " + (lines.Any(l => l.StartsWith("FAIL ")) ? "FAIL" : "PASS") + "\n" + string.Join("\n", lines));
        }

        public static List<string> StaticChecks()
        {
            var lines = new List<string>();

            // 1. 题库资源：固定路径，能用 Resources 读到
            var problems = new List<string>();
            var bank = Resources.Load<QuizBank>(QuizBank.ResourcePath);
            var asset = AssetDatabase.LoadAssetAtPath<QuizBank>(ApplyQuizChallenge.BankPath);
            if (asset == null) problems.Add("没有 " + ApplyQuizChallenge.BankPath);
            if (bank == null || bank != asset) problems.Add("Resources.Load(\"" + QuizBank.ResourcePath + "\") 没有读到这个资源");
            lines.Add(Line(problems.Count == 0, "题库资源 " + ApplyQuizChallenge.BankPath + " 能用 Resources 读取", problems));
            if (bank == null) return lines;

            // 2. 每个地标：3～5 道已校核的题，每题有题干、三个不同的选项、正确项、讲解和出处
            foreach (var landmark in TourLandmarkRules.Landmarks)
            {
                problems = new List<string>();
                var group = bank.Find(landmark.LocationId);
                int verified = 0, total = 0;
                if (group == null) problems.Add("没有题组");
                else
                {
                    total = group.questions.Count;
                    if (group.landmarkName != landmark.LandmarkName) problems.Add("地标名=" + group.landmarkName);
                    for (int i = 0; i < group.questions.Count; i++)
                    {
                        var q = group.questions[i];
                        string at = "第 " + (i + 1) + " 题";
                        if (q == null) { problems.Add(at + "为空"); continue; }
                        if (string.IsNullOrWhiteSpace(q.question)) problems.Add(at + "没有题干");
                        for (int k = 0; k < 3; k++)
                            if (string.IsNullOrWhiteSpace(q.Option(k))) problems.Add(at + "选项 " + "ABC"[k] + " 为空");
                        if (q.optionA == q.optionB || q.optionA == q.optionC || q.optionB == q.optionC) problems.Add(at + "选项重复");
                        if (q.correct < 0 || q.correct > 2) problems.Add(at + "正确项=" + q.correct);
                        if (string.IsNullOrWhiteSpace(q.explanation)) problems.Add(at + "没有讲解");
                        if (string.IsNullOrWhiteSpace(q.source)) problems.Add(at + "没有出处");
                        if (q.verified) verified++;
                    }
                    if (verified < QuizChallengeController.MinQuestionCount) problems.Add("已校核 " + verified + " 题，不足 3 题（正式运行时不开放挑战）");
                }
                lines.Add(Line(problems.Count == 0, "题库 " + landmark.LandmarkName + "（" + landmark.LocationId + "）：" + total + " 题，已校核 " + verified
                    + " 题；每题有题干、三个不同的选项、正确项、讲解和出处", problems));
            }
            lines.Add("INFO 任务9 题库共 " + bank.QuestionCount + " 题（审核稿 " + ApplyQuizChallenge.SeedQuestionCount + " 题），开发模式勾选框=" + bank.devMode
                + "（只在编辑器和 Development Build 生效），倒计时=" + bank.countdownEnabled + " / " + bank.countdownSeconds + " s");
            lines.Add(Line(!bank.countdownEnabled, "倒计时默认关闭"));

            var view = Object.FindObjectsOfType<QuizChallengeView>(true).FirstOrDefault();
            if (view == null || view.quiz == null || view.quiz.quizChallengeRoot == null || view.theme == null)
            {
                lines.Add(Line(false, "场景里的答题界面", "缺少 QuizChallengeView（或它的控制器、答题面板、主题）"));
                return lines;
            }

            // 3. 缺字：全部题目文字、运行时拼出的文字、答题界面的静态文字
            lines.Add(CharChecks(bank, view));

            // 4. 布局与射线
            lines.AddRange(LayoutChecks(view));

            // 5. 答对特效
            lines.Add(EffectCheck());

            // 6. 既有导览脚本的增量接口
            problems = new List<string>();
            var type = typeof(QuizChallengeController);
            // 用反射读常量：直接比较两个常量会被编译器判定为恒真 / 恒假，产生警告。
            var minField = type.GetField("MinQuestionCount", BindingFlags.Public | BindingFlags.Static);
            var maxField = type.GetField("MaxQuestionCount", BindingFlags.Public | BindingFlags.Static);
            int min = minField != null ? (int)minField.GetValue(null) : -1;
            int max = maxField != null ? (int)maxField.GetValue(null) : -1;
            if (min != 3 || max != 5) problems.Add("题数范围 " + min + "～" + max);
            var expected = new Dictionary<string, Type>
            {
                { "ChallengeCompleted", typeof(Action<string, int, int>) },
                { "QuestionShown", typeof(Action<int, int>) },
                { "AnswerSelected", typeof(Action<int, int, bool>) },
                { "ChallengeClosed", typeof(Action) },
            };
            foreach (var pair in expected)
            {
                var e = type.GetEvent(pair.Key, BindingFlags.Public | BindingFlags.Static);
                if (e == null || e.EventHandlerType != pair.Value) problems.Add("事件 " + pair.Key + " 不存在或签名不对");
            }
            lines.Add(Line(problems.Count == 0, "QuizChallengeController：每组 3～5 题；保留 ChallengeCompleted，新增 QuestionShown / AnswerSelected / ChallengeClosed", problems));
            return lines;
        }

        static string CharChecks(QuizBank bank, QuizChallengeView view)
        {
            var problems = new List<string>();
            var theme = view.theme;
            var body = theme.bodyFont;
            var title = theme.titleFont != null ? theme.titleFont : body;
            int pieces = 0;
            Action<TMP_FontAsset, string, string> check = (font, text, where) => { pieces++; CheckChars(font, text, where, problems); };
            foreach (var group in bank.groups)
            {
                check(body, group.landmarkName + "\n第 5 / 5 题", group.locationId + " 进度");
                check(body, group.landmarkName + "：答对 5 / 5 题", group.locationId + " 结算");
                for (int i = 0; i < group.questions.Count; i++)
                {
                    var q = group.questions[i];
                    string at = group.locationId + " 第 " + (i + 1) + " 题";
                    check(body, q.question, at + "题干");
                    check(body, "A. " + q.optionA + "B. " + q.optionB + "C. " + q.optionC, at + "选项");
                    check(body, q.explanation, at + "讲解");
                    check(body, view.sourcePrefix + q.source, at + "出处");
                }
            }
            check(body, view.hintText + view.correctTitle + view.wrongTitle + view.timeoutTitle + view.unverifiedTag + view.placeholderTag + view.sourcePrefix
                + view.placeholderSource + string.Format(view.countdownFormat, 20) + view.perfectComment + string.Join("", view.starComments) + view.stampCaptionText, "答题界面文字");
            check(title, view.completeTitle, "结算标题");
            var manager = Object.FindObjectsOfType<PanelManager>(true).FirstOrDefault();
            if (manager != null) check(body, manager.quizPendingHint, "题目待校核提示");
            foreach (var text in view.quiz.quizChallengeRoot.GetComponentsInChildren<TMP_Text>(true))
                check(text.font, text.text, text.name);
            return Line(problems.Count == 0, "题目和答题界面的文字没有缺字（" + pieces + " 段，含运行时拼出的进度、成绩、出处和提示）", problems);
        }

        static void CheckChars(TMP_FontAsset font, string text, string where, List<string> problems)
        {
            if (font == null || string.IsNullOrEmpty(text)) return;
            uint[] missing;
            if (!font.HasCharacters(text, out missing, true, false))
                problems.Add(where + " 缺字「" + new string(missing.Distinct().Select(u => (char)u).ToArray()) + "」（" + font.name + "）");
        }

        static List<string> LayoutChecks(QuizChallengeView view)
        {
            var lines = new List<string>();
            var root = view.quiz.quizChallengeRoot.transform;
            var canvas = Object.FindObjectsOfType<Canvas>(true);

            // 选项按钮 ≥ 700×90，文字 ≥ 36 号、不自动缩小，自动换行
            var problems = new List<string>();
            foreach (var option in view.options)
            {
                if (option == null || option.button == null || option.label == null) { problems.Add("选项没有接好"); continue; }
                var size = ((RectTransform)option.button.transform).rect.size;
                if (size.x < MinOption.x - 0.01f || size.y < MinOption.y - 0.01f) problems.Add(option.button.name + " " + size.x + "×" + size.y);
                if (option.label.fontSize < MinOptionFont || (option.label.enableAutoSizing && option.label.fontSizeMin < MinOptionFont)) problems.Add(option.label.name + " 字号 " + option.label.fontSize);
                if (!option.label.enableWordWrapping) problems.Add(option.label.name + " 没有自动换行");
                if (option.ring == null || option.mark == null || option.ring.raycastTarget || option.mark.raycastTarget) problems.Add(option.button.name + " 的高亮框 / 勾没有接好或接收射线");
            }
            var question = view.quiz.questionText;
            if (question == null || !question.enableWordWrapping) problems.Add("题干没有自动换行");
            lines.Add(Line(problems.Count == 0, "选项按钮 ≥ 700×90、文字 ≥ 36 号；题干自动换行", problems));

            // 单 Canvas；答题界面没有滚动、拖动、下拉控件；按钮平贴；装饰图形不接收射线
            problems = new List<string>();
            if (canvas.Length != 1) problems.Add("Canvas 数量 " + canvas.Length);
            foreach (var type in new[] { typeof(Canvas), typeof(ScrollRect), typeof(Scrollbar), typeof(Slider), typeof(Dropdown), typeof(TMP_Dropdown), typeof(TMP_InputField) })
                foreach (var found in root.GetComponentsInChildren(type, true))
                    problems.Add(found.name + " 上有 " + type.Name);
            var canvasRoot = canvas.Length > 0 ? canvas[0].transform : null;
            var buttons = root.GetComponentsInChildren<Button>(true);
            foreach (var button in buttons)
                for (var t = button.transform; t != null && t != canvasRoot; t = t.parent)
                    if (t.localRotation != Quaternion.identity || Mathf.Abs(t.localPosition.z) > 1e-4f) { problems.Add(button.name + " 不平贴（" + t.name + "）"); break; }
            var allowed = new HashSet<Graphic>(buttons.Select(b => b.targetGraphic).Where(g => g != null));
            var rootImage = root.GetComponent<Image>();
            if (rootImage != null) allowed.Add(rootImage); // 模态面板的底图：挡住下层按钮
            foreach (var graphic in root.GetComponentsInChildren<Graphic>(true))
                if (graphic.raycastTarget && !allowed.Contains(graphic)) problems.Add(graphic.name + " 接收射线");
            if (view.progressButton == null || view.progressButton.onClick.GetPersistentEventCount() != 1 || view.progressButton.onClick.GetPersistentMethodName(0) != "OnProgressClicked")
                problems.Add("「查看进度」没有接到 QuizChallengeView.OnProgressClicked");
            if (view.dots.Length != ApplyQuizChallenge.DotCount || view.stars.Length != 3 || view.stamp == null || view.resultTitle == null || view.footText == null)
                problems.Add("进度点 / 星星 / 印章 / 结果标题 / 提示行没有接好");
            lines.Add(Line(problems.Count == 0, "答题界面：单 Canvas，没有滚动、拖动和下拉控件，" + buttons.Length + " 个按钮平贴，装饰图形不接收射线", problems));

            // 结果卡片在选项右侧、不盖住选项；进度页卡片有 3 颗星
            problems = new List<string>();
            var card = view.quiz.resultPanel != null ? view.quiz.resultPanel.transform as RectTransform : null;
            var cardRect = CanvasRect(card, canvasRoot);
            foreach (var option in view.options)
                if (option != null && option.button != null && CanvasRect((RectTransform)option.button.transform, canvasRoot).Overlaps(cardRect)) problems.Add("结果卡片盖住 " + option.button.name);
            // 作答前的提示卡片必须排在结果卡片之前（同一个父物体），结果卡片才会盖住它。
            var idle = card != null && card.parent != null ? card.parent.Find("QuizIdleCard") : null;
            if (idle == null) problems.Add("没有作答前的提示卡片");
            else if (idle.GetSiblingIndex() > card.GetSiblingIndex()) problems.Add("提示卡片排在结果卡片之后，会盖住讲解");
            var progressPanel = Object.FindObjectsOfType<ProgressPanel>(true).FirstOrDefault();
            if (progressPanel == null || progressPanel.cards.Any(cardItem => cardItem.stars == null || cardItem.stars.Length != 3 || cardItem.star == null)) problems.Add("进度页卡片没有 3 颗星");
            lines.Add(Line(problems.Count == 0, "结果卡片在选项右侧、不盖住选项，画在作答前的提示卡片之上；进度页每张卡片有 3 颗星", problems));
            return lines;
        }

        static string EffectCheck()
        {
            var problems = new List<string>();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ApplyQuizChallenge.EffectPath);
            int particles = 0;
            if (prefab == null) problems.Add("没有 " + ApplyQuizChallenge.EffectPath);
            else
            {
                if (prefab.GetComponentsInChildren<Light>(true).Length > 0) problems.Add("有灯光");
                foreach (var component in prefab.GetComponentsInChildren<Component>(true))
                    if (component != null && component.GetType().Name.StartsWith("CFXR")) problems.Add("有 " + component.GetType().Name);
                foreach (var system in prefab.GetComponentsInChildren<ParticleSystem>(true))
                {
                    particles += system.main.maxParticles;
                    if (system.main.playOnAwake) problems.Add(system.name + " 自动播放");
                    var renderer = system.GetComponent<ParticleSystemRenderer>();
                    if (renderer.sortingOrder != 1) problems.Add(system.name + " 排序 " + renderer.sortingOrder);
                    if (renderer.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) problems.Add(system.name + " 投射阴影");
                    foreach (var material in renderer.sharedMaterials)
                        if (material != null && !AssetDatabase.GetAssetPath(material).StartsWith("Assets/Tour/Effects/")) problems.Add(system.name + " 用了原包材质 " + material.name);
                }
                if (particles > MaxParticles) problems.Add("粒子上限合计 " + particles);
            }
            return Line(problems.Count == 0, "答对特效：没有灯光和 CFXR 脚本，粒子上限合计 " + particles + " ≤ " + MaxParticles + "，不投射阴影，画在答题面板之上，材质是项目副本", problems);
        }

        static Rect CanvasRect(RectTransform rect, Transform canvas)
        {
            if (rect == null || canvas == null) return new Rect();
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var a = canvas.InverseTransformPoint(corners[0]);
            var b = canvas.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        // ---------------------------------------------------------------- Play Mode

        sealed class Context
        {
            public PanelManager Manager;
            public TourProgress Progress;
            public QuizChallengeController Quiz;
            public QuizChallengeView View;
            public QuizBank Bank;
            public Button QuizNav;
            public Dictionary<string, ObserverBehaviour> Targets = new Dictionary<string, ObserverBehaviour>();
        }

        static Context Find(List<string> report)
        {
            var observers = TourTargetSimulator.EnabledObservers();
            var c = new Context
            {
                Manager = PanelManager.Instance,
                Progress = TourProgress.Instance,
                Quiz = Object.FindObjectOfType<QuizChallengeController>(true),
                View = Object.FindObjectOfType<QuizChallengeView>(true),
                Bank = Resources.Load<QuizBank>(QuizBank.ResourcePath),
            };
            for (int i = 0; i < Targets.GetLength(0); i++)
            {
                var observer = observers.FirstOrDefault(o => o.TargetName == Targets[i, 1]);
                if (observer != null) c.Targets[Targets[i, 0]] = observer;
            }
            if (c.Manager != null)
            {
                var entry = c.Manager.entries.FirstOrDefault(e => e.id == PanelManager.QuizId);
                c.QuizNav = entry != null ? entry.navButton : null;
            }
            bool ok = c.Manager != null && c.Progress != null && c.Quiz != null && c.View != null && c.Bank != null && c.QuizNav != null && c.Targets.Count == 4;
            if (!ok) report.Add(Line(false, "Play Mode 对象", "缺少 PanelManager / TourProgress / 答题控制器 / QuizChallengeView / 题库 / 「挑战」按钮 / 4 个地标的目标"));
            return ok ? c : null;
        }

        static IEnumerator Run(List<string> report)
        {
            report.AddRange(StaticChecks());
            var c = Find(report);
            if (c == null) yield break;

            bool suppressed = TourProgress.SuppressPopups;
            TourProgress.SuppressPopups = true;
            foreach (var observer in c.Targets.Values) Set(observer, Status.NO_POSE);
            c.Manager.CloseCurrent();
            if (NarrationManager.Instance != null) NarrationManager.Instance.Stop();
            QuizBank.TestOverride = null;
            QuizBank.DevModeOverride = null;
            GuideQuizDefaults.Reload(c.Quiz);
            yield return TourEditorRegression.Seconds(0.5);
            // 其他任务（任务 8 的重启后检查）依赖进度存档：先保存，结束时原样还原。
            string snapshot = JsonUtility.ToJson(c.Progress.Data);
            c.Progress.ResetProgress();

            try
            {
                var steps = LoadedBanks(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = DoorWalkthrough(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = ShakeReturn(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = GroupSizes(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = RealBanks(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = DevMode(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = Countdown(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                Placeholders(c, report);
            }
            finally
            {
                QuizBank.TestOverride = null;
                QuizBank.DevModeOverride = null;
                c.Quiz.CloseChallenge();
                c.Manager.CloseCurrent();
                GuideQuizDefaults.Reload(c.Quiz);
                foreach (var observer in c.Targets.Values) Set(observer, Status.NO_POSE);
                File.WriteAllText(TourProgress.FilePath, snapshot);
                c.Progress.Load();
                TourProgress.SuppressPopups = suppressed;
            }
            var restored = c.Bank.groups.All(g => { var set = c.Quiz.quizSets.FirstOrDefault(s => s.locationId == g.locationId); return set != null && set.questions.Length == g.questions.Count(q => q.verified); });
            report.Add(Line(restored && JsonUtility.ToJson(c.Progress.Data) == snapshot, "检查结束后还原正式题库和游览进度"));
        }

        /// <summary>运行时装进控制器的题目与题库一致（只装已校核的题，顺序、正确项、出处都对）。</summary>
        static IEnumerator LoadedBanks(Context c, List<string> report)
        {
            foreach (var landmark in TourLandmarkRules.Landmarks)
            {
                var problems = new List<string>();
                var group = c.Bank.Find(landmark.LocationId);
                var set = c.Quiz.quizSets.FirstOrDefault(s => s != null && s.locationId == landmark.LocationId);
                var expected = c.Bank.Playable(group, false);
                if (set == null) problems.Add("控制器里没有这个地标的题组");
                else
                {
                    if (set.landmarkName != landmark.LandmarkName) problems.Add("地标名=" + set.landmarkName);
                    if (set.questions.Length != Math.Min(expected.Count, QuizChallengeController.MaxQuestionCount)) problems.Add("题数 " + set.questions.Length + "，题库可用 " + expected.Count);
                    for (int i = 0; i < Math.Min(set.questions.Length, expected.Count); i++)
                    {
                        var a = set.questions[i];
                        var b = expected[i];
                        if (a.questionText != b.question || a.optionA != b.optionA || a.optionB != b.optionB || a.optionC != b.optionC || a.correctAnswerIndex != b.correct
                            || a.explanation != b.explanation || a.source != b.source || !a.verified)
                            problems.Add("第 " + (i + 1) + " 题与题库不一致");
                    }
                }
                report.Add(Line(problems.Count == 0, "运行时题库 " + landmark.LandmarkName + "：" + (set != null ? set.questions.Length : 0) + " 题，与 QuizBank 一致", problems));
            }
            yield break;
        }

        // ---------------------------------------------------------------- 大门：完整流程

        static IEnumerator DoorWalkthrough(Context c, List<string> report)
        {
            var theme = c.View.theme;
            var door = c.Targets["seu_door_01"];
            Set(door, Status.TRACKED);
            yield return TourEditorRegression.Seconds(1.2); // 识别特效和数字人打招呼
            Click(c.QuizNav);
            yield return TourEditorRegression.Seconds(0.6);

            // ---- 第 1 题：作答前
            var problems = new List<string>();
            int total = c.Quiz.CurrentQuestionCount;
            if (c.Manager.CurrentId != PanelManager.QuizId || !c.Quiz.quizQuestionArea.activeInHierarchy) problems.Add("「挑战」没有打开答题面板");
            if (total != c.Bank.Playable(c.Bank.Find("seu_door_01"), false).Count) problems.Add("题数 " + total);
            int shownDots = c.View.dots.Count(d => d.gameObject.activeSelf);
            if (shownDots != total) problems.Add("进度点 " + shownDots + " 个");
            else if (!Near(c.View.dots[0].color, theme.accentColor)) problems.Add("当前题的进度点不是金色");
            if (c.View.tagRoot.activeSelf) problems.Add("已校核的题显示了「待校核」");
            if (c.Quiz.resultPanel.activeInHierarchy) problems.Add("作答前显示了结果卡片");
            if (c.View.footText.text != c.View.hintText) problems.Add("提示行=" + c.View.footText.text);
            if (!c.Quiz.progressText.text.Contains("第 1 / " + total + " 题")) problems.Add("进度文字=" + c.Quiz.progressText.text.Replace("\n", " / "));
            report.Add(Line(problems.Count == 0, "大门挑战打开：" + total + " 题，进度点、提示行、未作答状态", problems));
            report.AddRange(TourEditorRegression.CheckButtons("任务9 答题中", c.Quiz.quizChallengeRoot.transform));
            report.Add(FitCheck(c));
            ShowQuestion(c);
            TourEditorRegression.PanelShot("92_任务9_答题中");

            // ---- 答对：变绿、打勾、特效、音效、数字人 Win、讲解和出处
            int sounds = QuizChallengeView.SuccessSoundCount, effects = QuizChallengeView.EffectPlayCount;
            var question = c.Quiz.CurrentQuestion;
            int right = question.correctAnswerIndex;
            Click(c.View.options[right].button);
            yield return TourEditorRegression.Seconds(0.25);
            TourEditorRegression.PanelShot("93_任务9_答对");
            report.Add(TourEditorRegression.PerfLine("任务9 答对（特效播放中）"));
            var effect = c.View.correctEffect;
            bool effectPlaying = effect != null && effect.isPlaying && effect.particleCount > 0;
            yield return TourEditorRegression.Seconds(0.35);
            problems = new List<string>();
            if (!c.Quiz.HasAnswered) problems.Add("点选项没有作答");
            var picked = c.View.options[right];
            if (!Near(picked.button.colors.disabledColor, theme.successColor) || !Near(picked.button.targetGraphic.canvasRenderer.GetColor(), theme.successColor)) problems.Add("选中的正确项没有变绿");
            if (!picked.mark.gameObject.activeSelf || picked.mark.sprite != theme.FindIcon("check_circle")) problems.Add("正确项没有打勾");
            if (picked.ring.gameObject.activeSelf) problems.Add("答对时不应出现高亮框");
            for (int i = 0; i < 3; i++)
                if (i != right && (c.View.options[i].mark.gameObject.activeSelf || !Near(c.View.options[i].button.colors.disabledColor, theme.secondaryButton.disabled))) problems.Add("选项 " + "ABC"[i] + " 没有变暗");
            if (QuizChallengeView.SuccessSoundCount != sounds + 1) problems.Add("成功音效 " + (QuizChallengeView.SuccessSoundCount - sounds) + " 次");
            if (QuizChallengeView.EffectPlayCount != effects + 1 || !effectPlaying) problems.Add("特效没有播放");
            if (effect != null && effect.transform.localPosition.z > -1f) problems.Add("特效没有放在 Canvas 前面");
            if (c.View.resultTitle.text != c.View.correctTitle || !Near(c.View.resultTitle.color, theme.successColor)) problems.Add("结果标题=" + c.View.resultTitle.text);
            if (c.View.explanationText.text != question.explanation) problems.Add("讲解=" + c.View.explanationText.text);
            if (c.View.footText.text != c.View.sourcePrefix + question.source) problems.Add("出处=" + c.View.footText.text);
            if (!Near(c.View.dots[0].color, theme.successColor)) problems.Add("第 1 个进度点不是绿色");
            if (!c.Quiz.resultPanel.activeInHierarchy || !c.Quiz.nextButton.gameObject.activeInHierarchy) problems.Add("没有显示结果卡片和「下一题」");
            report.Add(Line(problems.Count == 0, "答对：选项变绿并打勾、特效、成功音效、结果卡片显示讲解和出处", problems));
            report.Add(AvatarWin());
            report.AddRange(TourEditorRegression.CheckButtons("任务9 答对后", c.Quiz.quizChallengeRoot.transform));

            // ---- 第 2 题：选项复位
            Click(c.Quiz.nextButton);
            yield return TourEditorRegression.Seconds(0.3);
            problems = new List<string>();
            for (int i = 0; i < 3; i++)
            {
                var option = c.View.options[i];
                if (option.mark.gameObject.activeSelf || option.ring.gameObject.activeSelf) problems.Add("选项 " + "ABC"[i] + " 的勾或高亮框没有清掉");
                if (!option.button.interactable || !Near(option.button.targetGraphic.canvasRenderer.GetColor(), option.button.colors.normalColor)) problems.Add("选项 " + "ABC"[i] + " 没有恢复可点的颜色");
            }
            if (c.Quiz.resultPanel.activeInHierarchy) problems.Add("结果卡片没有隐藏");
            if (c.Quiz.CurrentQuestionIndex != 1) problems.Add("题号=" + c.Quiz.CurrentQuestionIndex);
            if (c.View.correctEffect != null && c.View.correctEffect.particleCount > 0) problems.Add("上一题的特效还在播放");
            report.Add(Line(problems.Count == 0, "下一题：选项颜色、勾、高亮框、结果卡片和特效复位", problems));

            // ---- 答错：变红、抖动、正确项变绿加框、讲解
            int errors = QuizChallengeView.ErrorSoundCount, shakes = QuizChallengeView.ShakeCount;
            question = c.Quiz.CurrentQuestion;
            right = question.correctAnswerIndex;
            int wrong = (right + 1) % 3;
            var wrongRect = (RectTransform)c.View.options[wrong].button.transform;
            Vector2 home = wrongRect.anchoredPosition;
            Click(c.View.options[wrong].button);
            float maxOffset = 0f;
            for (int i = 0; i < 6; i++)
            {
                yield return TourEditorRegression.Frames(1);
                maxOffset = Mathf.Max(maxOffset, Mathf.Abs(wrongRect.anchoredPosition.x - home.x));
            }
            // 轮询到抖动结束、选错的选项变成错误色（上限 3 s），不靠固定等待。
            double settleDeadline = EditorApplication.timeSinceStartup + 3.0;
            while ((c.View.IsShaking || !Near(c.View.options[wrong].button.targetGraphic.canvasRenderer.GetColor(), theme.errorColor)) && EditorApplication.timeSinceStartup < settleDeadline)
                yield return TourEditorRegression.Frames(1);
            problems = new List<string>();
            if (maxOffset < 1f || QuizChallengeView.ShakeCount != shakes + 1) problems.Add("选错的选项没有抖动（最大位移 " + maxOffset.ToString("0.0") + "）");
            if (!SamePosition(wrongRect.anchoredPosition, home) || wrongRect.localPosition.z != 0f) problems.Add("抖动后没有逐位回到原位：" + Exact(wrongRect.anchoredPosition) + "，原位 " + Exact(home) + "，z=" + wrongRect.localPosition.z.ToString("R"));
            if (c.View.IsShaking) problems.Add("3 s 内没有停止抖动");
            if (!Near(c.View.options[wrong].button.targetGraphic.canvasRenderer.GetColor(), theme.errorColor)) problems.Add("选错的选项没有变红");
            if (!c.View.options[wrong].mark.gameObject.activeSelf || c.View.options[wrong].mark.sprite != theme.FindIcon("cancel")) problems.Add("选错的选项没有打叉");
            var answer = c.View.options[right];
            if (!Near(answer.button.targetGraphic.canvasRenderer.GetColor(), theme.successColor) || !answer.ring.gameObject.activeSelf || !answer.mark.gameObject.activeSelf) problems.Add("正确项没有高亮（变绿、打勾、加框）");
            if (QuizChallengeView.ErrorSoundCount != errors + 1) problems.Add("错误音效 " + (QuizChallengeView.ErrorSoundCount - errors) + " 次");
            if (c.View.resultTitle.text != c.View.wrongTitle || !Near(c.View.resultTitle.color, theme.errorColor)) problems.Add("结果标题=" + c.View.resultTitle.text);
            if (c.View.explanationText.text != question.explanation) problems.Add("讲解=" + c.View.explanationText.text);
            if (!Near(c.View.dots[1].color, theme.errorColor)) problems.Add("第 2 个进度点不是红色");
            report.Add(Line(problems.Count == 0, "答错：选项抖动（最大 " + maxOffset.ToString("0.0") + "）后变红打叉，正确项变绿、打勾、加框，显示讲解，错误音效", problems));
            TourEditorRegression.PanelShot("94_任务9_答错");
            report.AddRange(TourEditorRegression.CheckButtons("任务9 答错后", c.Quiz.quizChallengeRoot.transform));

            // ---- 其余题答对，结算：星级、印章、成绩
            Click(c.Quiz.nextButton);
            yield return TourEditorRegression.Frames(2);
            while (!c.Quiz.successPanel.activeInHierarchy && c.Quiz.CurrentQuestion != null)
            {
                Click(c.View.options[c.Quiz.CurrentQuestion.correctAnswerIndex].button);
                yield return TourEditorRegression.Frames(2);
                Click(c.Quiz.nextButton);
                yield return TourEditorRegression.Frames(2);
            }
            int correct = total - 1;
            int stars = QuizBank.Stars(correct, total);
            int stampSounds = QuizChallengeView.StampSoundCount;
            for (int i = 0; i < 60 && !c.View.SettleFinished; i++) yield return TourEditorRegression.Seconds(0.05);
            yield return TourEditorRegression.Seconds(0.1);
            problems = new List<string>();
            if (!c.Quiz.successPanel.activeInHierarchy) problems.Add("没有进入结算");
            if (c.View.LastStars != stars) problems.Add("星级 " + c.View.LastStars + "，应为 " + stars);
            int lit = c.View.stars.Count(s => Near(s.color, theme.accentColor));
            if (lit != stars) problems.Add("点亮的星 " + lit + " 颗");
            var stop = c.Progress.route.Find("seu_door_01");
            if (c.View.stamp.sprite != stop.stamp || c.View.stamp.color.a < 0.99f) problems.Add("没有盖上大门的印章");
            if (QuizChallengeView.StampSoundCount != stampSounds + 1) problems.Add("盖章音效 " + (QuizChallengeView.StampSoundCount - stampSounds) + " 次");
            if (c.View.successTitle.text != c.View.completeTitle) problems.Add("标题=" + c.View.successTitle.text);
            string expectedLine = "四牌楼大门：答对 " + correct + " / " + total + " 题";
            if (c.View.successText.text != expectedLine) problems.Add("成绩=" + c.View.successText.text);
            if (c.View.commentText.text != c.View.starComments[stars]) problems.Add("评语=" + c.View.commentText.text);
            var record = c.Progress.Get("seu_door_01");
            if (record == null || record.challengeAttempts != 1 || record.bestCorrect != correct || record.bestTotal != total) problems.Add("游览进度没有记下成绩");
            report.Add(Line(problems.Count == 0, "结算：" + expectedLine + "，" + stars + " 星（正确率 " + (100 * correct / total) + "%），盖上大门印章，成绩记入游览进度", problems));
            TourEditorRegression.PanelShot("95_任务9_结算");
            report.AddRange(TourEditorRegression.CheckButtons("任务9 结算", c.Quiz.quizChallengeRoot.transform));

            // ---- 「查看进度」：进度页大门卡片显示同样的星级
            Click(c.View.progressButton);
            yield return TourEditorRegression.Seconds(0.6);
            problems = new List<string>();
            var panel = Object.FindObjectOfType<ProgressPanel>();
            if (c.Manager.CurrentId != PanelManager.ProgressId || panel == null) problems.Add("没有打开进度页（CurrentId=" + c.Manager.CurrentId + "）");
            else
            {
                if (c.Quiz.quizChallengeRoot.activeInHierarchy) problems.Add("答题面板没有关闭");
                int index = c.Progress.route.IndexOf("seu_door_01");
                var cardItem = panel.cards[index];
                if (!cardItem.star.gameObject.activeSelf) problems.Add("大门卡片没有星级");
                int cardLit = cardItem.stars.Count(s => Near(s.color, theme.accentColor));
                if (cardLit != stars) problems.Add("大门卡片点亮 " + cardLit + " 颗星");
                if (cardItem.statusText.text != panel.challengeText) problems.Add("状态=" + cardItem.statusText.text);
                for (int i = 0; i < panel.cards.Length; i++)
                    if (i != index && panel.cards[i].star.gameObject.activeSelf) problems.Add("卡片 " + (i + 1) + " 不应有星级");
            }
            report.Add(Line(problems.Count == 0, "结算页「查看进度」打开进度页，大门卡片「已完成挑战」、" + stars + " 颗星", problems));
            TourEditorRegression.PanelShot("96_任务9_进度页星级");
            c.Manager.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4);
            Set(door, Status.NO_POSE);
            yield return TourEditorRegression.Frames(3);
        }

        /// <summary>
        /// 答错抖动在任何帧时刻结束都逐位回到原位（2026-10-19 回归偶发：最后一帧落在结束前不到 1 ms 时，选项只偏 1e-5 量级，
        /// RectTransform 把「放回原位」这次赋值当成没变化忽略掉，选项一直停在原位旁边）。点错一次后，在同一帧里拨抖动的开始时间、
        /// 直接调 QuizChallengeView.Update：大偏移 → 末帧小偏移（约 −6e-5）→ 结束；再把选项放到原位旁 6e-5 处关闭挑战，看 ResetOptions。
        /// </summary>
        static IEnumerator ShakeReturn(Context c, List<string> report)
        {
            var door = c.Targets["seu_door_01"];
            Set(door, Status.TRACKED);
            yield return TourEditorRegression.Frames(3);
            Click(c.QuizNav);
            yield return TourEditorRegression.Seconds(0.3);
            var problems = new List<string>();
            string detail = "";
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var start = typeof(QuizChallengeView).GetField("shakeStart", flags);
            var update = typeof(QuizChallengeView).GetMethod("Update", flags);
            var question = c.Quiz.CurrentQuestion;
            if (!c.Quiz.quizQuestionArea.activeInHierarchy || question == null) problems.Add("「挑战」没有打开答题面板");
            else if (start == null || update == null) problems.Add("QuizChallengeView 找不到 shakeStart / Update");
            else
            {
                int wrong = (question.correctAnswerIndex + 1) % 3;
                var rect = (RectTransform)c.View.options[wrong].button.transform;
                Vector2 home = rect.anchoredPosition;
                Click(c.View.options[wrong].button);
                if (!c.View.IsShaking) problems.Add("点错后没有开始抖动");
                else
                {
                    // 同一帧里 Time.unscaledTime 不变，Update 算出的 t 只取决于这里拨的开始时间。
                    float now = Time.unscaledTime, seconds = c.View.shakeSeconds, last = 0f;
                    foreach (float t in new[] { 0.06f, 1f - 4e-4f, 1.5f })
                    {
                        start.SetValue(c.View, now - seconds * t);
                        update.Invoke(c.View, null);
                        if (t < 1f) last = rect.anchoredPosition.x - home.x;
                    }
                    detail = "（末帧偏移 " + last.ToString("0.0E+0") + "）";
                    if (c.View.IsShaking) problems.Add("t = 1.5 后仍在抖动");
                    if (!SamePosition(rect.anchoredPosition, home) || rect.localPosition.z != 0f) problems.Add("抖动结束后没有逐位回到原位：" + Exact(rect.anchoredPosition) + "，原位 " + Exact(home));
                }
                // 关闭挑战（ResetOptions）：先挪远再挪到原位旁 6e-5 处，保证这两次赋值都生效。
                rect.anchoredPosition = home + new Vector2(5f, 0f);
                rect.anchoredPosition = home + new Vector2(-6e-5f, 0f);
                bool moved = !SamePosition(rect.anchoredPosition, home);
                c.Quiz.CloseChallenge();
                if (!moved) problems.Add("没能把选项放到原位旁 6e-5 处（检查的前提不成立）");
                else if (!SamePosition(rect.anchoredPosition, home)) problems.Add("关闭挑战后没有逐位回到原位：" + Exact(rect.anchoredPosition) + "，原位 " + Exact(home));
                // 不管结果如何，都让后面的检查从精确的原位开始。
                rect.anchoredPosition = home + new Vector2(5f, 0f);
                rect.anchoredPosition = home;
            }
            c.Quiz.CloseChallenge();
            c.Manager.CloseCurrent();
            Set(door, Status.NO_POSE);
            yield return TourEditorRegression.Frames(3);
            report.Add(Line(problems.Count == 0, "答错抖动在任何帧时刻结束都逐位回到原位：同一帧拨时间走大偏移 → 末帧 → 结束" + detail + "；关闭挑战时同样逐位放回", problems));
        }

        static readonly string[] WinStates = { "victory", "ThumbsUp", "Heart" };

        /// <summary>数字人在答对后做 Win（手势层进入 victory / ThumbsUp / Heart 之一）。</summary>
        static string AvatarWin()
        {
            var animator = GuideAvatarController.SharedAnimator;
            if (animator == null || !animator.isActiveAndEnabled) return Line(false, "答对时数字人做 Win", "共用的数字人 Animator 不可用");
            int layer = -1;
            for (int i = 0; i < animator.layerCount && layer < 0; i++)
                foreach (var state in WinStates)   // 叮东吉祥物（2026-10-20）：Win 有三种花样（欢呼 victory、点赞、爱心）
                    if (animator.GetCurrentAnimatorStateInfo(i).IsName(state) || animator.GetNextAnimatorStateInfo(i).IsName(state)) { layer = i; break; }
            return Line(layer >= 0, "答对时数字人做 Win（第 " + layer + " 层进入 victory / ThumbsUp / Heart）", "各层当前状态都不是 victory / ThumbsUp / Heart");
        }

        /// <summary>每道题的题干、选项、讲解都放得下（不滚动）：逐题写进界面量一遍，最后恢复第 1 题。</summary>
        static string FitCheck(Context c)
        {
            var problems = new List<string>();
            var question = c.Quiz.questionText;
            var explanation = c.View.explanationText;
            float minStem = float.MaxValue;
            int count = 0;
            foreach (var group in c.Bank.groups)
                foreach (var q in group.questions)
                {
                    count++;
                    string at = group.landmarkName + "「" + q.question + "」";
                    question.text = q.question;
                    question.ForceMeshUpdate();
                    minStem = Mathf.Min(minStem, question.fontSize);
                    if (question.isTextOverflowing || question.textInfo.lineCount > 3) problems.Add(at + " 题干放不下（" + question.textInfo.lineCount + " 行）");
                    for (int k = 0; k < 3; k++)
                    {
                        var label = c.View.options[k].label;
                        string text = "ABC"[k] + ". " + q.Option(k);
                        float width = label.rectTransform.rect.width - label.margin.x - label.margin.z;
                        if (label.GetPreferredValues(text, width, 0f).y > label.fontSize * 1.6f) problems.Add(at + " 选项 " + "ABC"[k] + " 超过一行");
                    }
                    var area = explanation.rectTransform.rect;
                    if (explanation.GetPreferredValues(q.explanation, area.width - explanation.margin.x - explanation.margin.z, 0f).y > area.height) problems.Add(at + " 讲解放不进卡片");
                }
            return Line(problems.Count == 0, "全部 " + count + " 题的题干（自动缩放后最小 " + minStem.ToString("0") + " 号）、选项（一行）和讲解都放得下，不需要滚动", problems);
        }

        /// <summary>把界面恢复成当前题（量完尺寸之后）。</summary>
        static void ShowQuestion(Context c)
        {
            var q = c.Quiz.CurrentQuestion;
            if (q == null) return;
            c.Quiz.questionText.text = q.questionText;
            c.View.explanationText.text = q.explanation;
        }

        // ---------------------------------------------------------------- 3 / 4 / 5 题的组、正式题库

        static QuizBank TempBank(string locationId, string landmarkName, int verified, int unverified)
        {
            var bank = ScriptableObject.CreateInstance<QuizBank>();
            bank.hideFlags = HideFlags.DontSave;
            var group = new QuizBank.Group { locationId = locationId, landmarkName = landmarkName };
            for (int i = 0; i < verified + unverified; i++)
                group.questions.Add(new QuizBank.Question
                {
                    question = "测试题 " + (i + 1) + "：哪个选项正确？",
                    optionA = "选项一",
                    optionB = "选项二",
                    optionC = "选项三",
                    correct = i % 3,
                    explanation = "测试讲解 " + (i + 1) + "。",
                    source = "一键回归临时题库",
                    verified = i < verified,
                });
            bank.groups.Add(group);
            return bank;
        }

        sealed class Outcome { public int Correct = -1, Total = -1, Stars, Questions, Events; public List<string> Problems = new List<string>(); }

        /// <summary>识别 target，点「挑战」，按 allCorrect 全选正确项或全选错误项答完，结算后关闭。</summary>
        static IEnumerator Play(Context c, ObserverBehaviour target, bool allCorrect, Outcome outcome)
        {
            Action<string, int, int> record = (id, correct, total) => { outcome.Correct = correct; outcome.Total = total; outcome.Events++; };
            QuizChallengeController.ChallengeCompleted += record;
            try
            {
                Set(target, Status.TRACKED);
                yield return TourEditorRegression.Frames(3);
                Click(c.QuizNav);
                yield return TourEditorRegression.Seconds(0.3);
                if (!c.Quiz.quizQuestionArea.activeInHierarchy) { outcome.Problems.Add("没有打开答题面板"); yield break; }
                outcome.Questions = c.Quiz.CurrentQuestionCount;
                for (int guard = 0; guard < 10 && !c.Quiz.successPanel.activeInHierarchy; guard++)
                {
                    var q = c.Quiz.CurrentQuestion;
                    if (c.View.dots.Count(d => d.gameObject.activeSelf) != outcome.Questions) outcome.Problems.Add("第 " + (guard + 1) + " 题进度点数不对");
                    int pick = allCorrect ? q.correctAnswerIndex : (q.correctAnswerIndex + 1) % 3;
                    Click(c.View.options[pick].button);
                    yield return TourEditorRegression.Frames(2);
                    if (!c.Quiz.HasAnswered) { outcome.Problems.Add("第 " + (guard + 1) + " 题点选项没有作答"); break; }
                    Click(c.Quiz.nextButton);
                    yield return TourEditorRegression.Frames(2);
                }
                outcome.Stars = c.View.LastStars;
                if (!c.Quiz.successPanel.activeInHierarchy) outcome.Problems.Add("没有进入结算");
                Click(c.Quiz.closeSuccessButton);
                yield return TourEditorRegression.Seconds(0.3);
                if (c.Quiz.quizChallengeRoot.activeInHierarchy) outcome.Problems.Add("「返回导览」没有关闭答题面板");
            }
            finally
            {
                QuizChallengeController.ChallengeCompleted -= record;
                Set(target, Status.NO_POSE);
            }
            yield return TourEditorRegression.Frames(3);
        }

        static string Describe(Outcome o, int expectedQuestions, bool allCorrect)
        {
            int expectedCorrect = allCorrect ? expectedQuestions : 0;
            int expectedStars = QuizBank.Stars(expectedCorrect, expectedQuestions);
            if (o.Questions != expectedQuestions) o.Problems.Add("题数 " + o.Questions);
            if (o.Events != 1) o.Problems.Add("挑战完成事件 " + o.Events + " 次");
            if (o.Correct != expectedCorrect || o.Total != expectedQuestions) o.Problems.Add("成绩 " + o.Correct + " / " + o.Total);
            if (o.Stars != expectedStars) o.Problems.Add("星级 " + o.Stars + "，应为 " + expectedStars);
            return (allCorrect ? "全对 " : "全错 ") + o.Correct + " / " + o.Total + "、" + o.Stars + " 星";
        }

        static IEnumerator GroupSizes(Context c, List<string> report)
        {
            var door = c.Targets["seu_door_01"];
            foreach (int size in new[] { 3, 4, 5 })
            {
                QuizBank.TestOverride = TempBank("seu_door_01", "四牌楼大门", size, 0);
                GuideQuizDefaults.Reload(c.Quiz);
                var problems = new List<string>();
                var summary = new List<string>();
                foreach (bool allCorrect in new[] { true, false })
                {
                    var outcome = new Outcome();
                    var steps = Play(c, door, allCorrect, outcome);
                    while (steps.MoveNext()) yield return steps.Current;
                    summary.Add(Describe(outcome, size, allCorrect));
                    problems.AddRange(outcome.Problems.Select(p => (allCorrect ? "全对：" : "全错：") + p));
                }
                report.Add(Line(problems.Count == 0, size + " 题的组（临时题库）自动答完：" + string.Join("；", summary), problems));
            }
            QuizBank.TestOverride = null;
            GuideQuizDefaults.Reload(c.Quiz);
        }

        static IEnumerator RealBanks(Context c, List<string> report)
        {
            foreach (var landmark in TourLandmarkRules.Landmarks)
            {
                int expected = Math.Min(c.Bank.Playable(c.Bank.Find(landmark.LocationId), false).Count, QuizChallengeController.MaxQuestionCount);
                var problems = new List<string>();
                var summary = new List<string>();
                foreach (bool allCorrect in new[] { true, false })
                {
                    var outcome = new Outcome();
                    var steps = Play(c, c.Targets[landmark.LocationId], allCorrect, outcome);
                    while (steps.MoveNext()) yield return steps.Current;
                    summary.Add(Describe(outcome, expected, allCorrect));
                    problems.AddRange(outcome.Problems.Select(p => (allCorrect ? "全对：" : "全错：") + p));
                }
                report.Add(Line(problems.Count == 0, "正式题库 " + landmark.LandmarkName + "（" + expected + " 题）自动答完：" + string.Join("；", summary), problems));
            }
        }

        // ---------------------------------------------------------------- 开发模式、倒计时、占位题

        static IEnumerator DevMode(Context c, List<string> report)
        {
            var door = c.Targets["seu_door_01"];
            var problems = new List<string>();
            // 3 道已校核 + 2 道未校核：正式模式只出 3 题；开发模式出 5 题，未校核的标「待校核」。
            QuizBank.TestOverride = TempBank("seu_door_01", "四牌楼大门", 3, 2);
            QuizBank.DevModeOverride = false;
            GuideQuizDefaults.Reload(c.Quiz);
            var set = c.Quiz.quizSets.FirstOrDefault(s => s.locationId == "seu_door_01");
            if (set == null || set.questions.Length != 3 || set.questions.Any(q => !q.verified)) problems.Add("正式模式下装了 " + (set == null ? 0 : set.questions.Length) + " 题");
            QuizBank.DevModeOverride = true;
            GuideQuizDefaults.Reload(c.Quiz);
            set = c.Quiz.quizSets.FirstOrDefault(s => s.locationId == "seu_door_01");
            if (set == null || set.questions.Length != 5) problems.Add("开发模式下装了 " + (set == null ? 0 : set.questions.Length) + " 题");
            Set(door, Status.TRACKED);
            yield return TourEditorRegression.Frames(3);
            Click(c.QuizNav);
            yield return TourEditorRegression.Seconds(0.3);
            var tags = new List<bool>();
            for (int guard = 0; guard < 10 && c.Quiz.CurrentQuestion != null && !c.Quiz.successPanel.activeInHierarchy; guard++)
            {
                tags.Add(c.View.tagRoot.activeSelf && c.View.tagText.text == c.View.unverifiedTag);
                if (guard == 3) TourEditorRegression.PanelShot("97_任务9_开发模式_待校核");
                Click(c.View.options[c.Quiz.CurrentQuestion.correctAnswerIndex].button);
                yield return TourEditorRegression.Frames(2);
                Click(c.Quiz.nextButton);
                yield return TourEditorRegression.Frames(2);
            }
            if (!tags.SequenceEqual(new[] { false, false, false, true, true })) problems.Add("「待校核」标签=" + string.Join(",", tags));
            c.Quiz.CloseChallenge();
            c.Manager.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);

            // 只有 2 道已校核：正式模式下这个地标不开放挑战，点「挑战」提示题目还在校核中。
            QuizBank.TestOverride = TempBank("seu_door_01", "四牌楼大门", 2, 2);
            QuizBank.DevModeOverride = false;
            GuideQuizDefaults.Reload(c.Quiz);
            if (c.Quiz.quizSets.Any(s => s.locationId == "seu_door_01")) problems.Add("已校核不足 3 题时仍然装了题组");
            Click(c.QuizNav);
            yield return TourEditorRegression.Seconds(0.3);
            if (c.Quiz.quizChallengeRoot.activeInHierarchy) problems.Add("已校核不足 3 题时打开了答题面板");
            if (c.Manager.CurrentHint != c.Manager.quizPendingHint) problems.Add("提示=" + c.Manager.CurrentHint);
            Set(door, Status.NO_POSE);
            yield return TourEditorRegression.Frames(3);
            QuizBank.TestOverride = null;
            QuizBank.DevModeOverride = null;
            GuideQuizDefaults.Reload(c.Quiz);
            report.Add(Line(problems.Count == 0 && QuizBank.DevBuild, "开发模式：未校核的题只在开发模式下出现并标「待校核」；已校核不足 3 题的地标不开放挑战并提示「" + c.Manager.quizPendingHint + "」", problems));
        }

        static IEnumerator Countdown(Context c, List<string> report)
        {
            var door = c.Targets["seu_door_01"];
            var problems = new List<string>();
            // 默认关闭：正式题库打开挑战时没有倒计时
            Set(door, Status.TRACKED);
            yield return TourEditorRegression.Frames(3);
            Click(c.QuizNav);
            yield return TourEditorRegression.Seconds(0.3);
            if (c.View.CountdownRunning || c.View.countdownRoot.activeSelf) problems.Add("默认打开了倒计时");
            c.Manager.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);

            // 打开后（临时题库，3 s）：倒计时条随时间缩短，超时算答错，标题「时间到」，正确项高亮
            var bank = TempBank("seu_door_01", "四牌楼大门", 3, 0);
            bank.countdownEnabled = true;
            bank.countdownSeconds = 3f;
            QuizBank.TestOverride = bank;
            GuideQuizDefaults.Reload(c.Quiz);
            int timeouts = QuizChallengeView.TimeoutCount;
            Click(c.QuizNav);
            yield return TourEditorRegression.Seconds(0.3);
            float width0 = c.View.countdownFill.sizeDelta.x;
            if (!c.View.CountdownRunning || !c.View.countdownRoot.activeInHierarchy) problems.Add("打开后没有倒计时");
            yield return TourEditorRegression.Seconds(1.2);
            float width1 = c.View.countdownFill.sizeDelta.x;
            if (!(width1 < width0 - 1f)) problems.Add("倒计时条没有缩短（" + width0.ToString("0") + " → " + width1.ToString("0") + "）");
            for (int i = 0; i < 40 && !c.Quiz.HasAnswered; i++) yield return TourEditorRegression.Seconds(0.1);
            yield return TourEditorRegression.Seconds(0.2);
            int right = c.Quiz.CurrentQuestion != null ? c.Quiz.CurrentQuestion.correctAnswerIndex : 0;
            if (!c.Quiz.HasAnswered || QuizChallengeView.TimeoutCount != timeouts + 1) problems.Add("超时没有自动作答");
            if (c.View.resultTitle.text != c.View.timeoutTitle) problems.Add("标题=" + c.View.resultTitle.text);
            if (!c.View.options[right].ring.gameObject.activeSelf) problems.Add("超时后正确项没有高亮");
            if (c.View.countdownRoot.activeSelf) problems.Add("作答后倒计时条没有隐藏");
            if (c.Quiz.CorrectCount != 0) problems.Add("超时算成答对");
            c.Manager.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);
            Set(door, Status.NO_POSE);
            yield return TourEditorRegression.Frames(3);
            QuizBank.TestOverride = null;
            GuideQuizDefaults.Reload(c.Quiz);
            report.Add(Line(problems.Count == 0, "倒计时：默认关闭；打开后倒计时条缩短，超时算答错、显示「时间到」并高亮正确项", problems));
        }

        /// <summary>题库为空时，GuideQuizDefaults 照旧装 4 组占位题；题库有题时一律用题库。</summary>
        static void Placeholders(Context c, List<string> report)
        {
            var problems = new List<string>();
            var empty = ScriptableObject.CreateInstance<QuizBank>();
            empty.hideFlags = HideFlags.DontSave;
            var saved = c.Quiz.quizSets;
            c.Quiz.quizSets = new QuizChallengeController.LandmarkQuizSet[0]; // 与场景里序列化的状态相同：没有题
            GuideQuizDefaults.EnsureDefaults(c.Quiz, empty);
            var sets = c.Quiz.quizSets;
            if (sets == null || sets.Length != 4 || sets.Any(s => s.questions == null || s.questions.Length != 3)) problems.Add("题库为空时没有装 4 组 × 3 题的占位题");
            else if (sets.SelectMany(s => s.questions).Any(q => q.verified || !string.IsNullOrEmpty(q.source))) problems.Add("占位题被标成了已校核");
            GuideQuizDefaults.EnsureDefaults(c.Quiz, c.Bank);
            sets = c.Quiz.quizSets;
            if (sets == null || sets.Length != 4 || sets.Any(s => s.questions.Any(q => !q.verified))) problems.Add("题库有题时没有换回题库");
            if (sets == null || sets.Length == 0) c.Quiz.quizSets = saved;
            Object.DestroyImmediate(empty);
            report.Add(Line(problems.Count == 0, "GuideQuizDefaults：题库为空时装占位题（4 组 × 3 题），题库有题时一律用题库", problems));
        }
    }
}
#endif
