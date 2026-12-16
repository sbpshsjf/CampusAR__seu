#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using SRTP.Tour.Dev;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Vuforia;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 地标与识别目标的统一规则（任务 2 确认）。回归检查以这张表为准，
    /// 不依赖场景里填写的数据，所以能发现"目标绑定到别的地标"这类错误。
    /// </summary>
    public static class TourLandmarkRules
    {
        public sealed class Landmark
        {
            public readonly string TargetPrefix;    // 数据库目标名的前缀，不区分大小写
            public readonly string LandmarkName;    // 界面显示的中文名
            public readonly string LocationId;      // 发给问答后端的 location_id
            public readonly string ContentKeyword;  // 该地标可见文字里一定出现的词（任务 6 起 3D 长文本停用，由标题牌的地标名提供）

            public Landmark(string targetPrefix, string landmarkName, string locationId, string contentKeyword)
            {
                TargetPrefix = targetPrefix;
                LandmarkName = landmarkName;
                LocationId = locationId;
                ContentKeyword = contentKeyword;
            }
        }

        public const string DatabaseXml = "Assets/StreamingAssets/Vuforia/SEU_AR.xml";
        public const string DataSetPath = "Vuforia/SEU_AR.xml";

        /// <summary>locationId 的统一格式：seu_地标缩写_两位序号。</summary>
        public static readonly Regex LocationIdRule = new Regex(@"^seu_[a-z]+_\d{2}$");

        public static readonly Landmark[] Landmarks =
        {
            new Landmark("door", "四牌楼大门", "seu_door_01", "大门"),
            new Landmark("hall", "大礼堂", "seu_dlt_01", "大礼堂"),
            new Landmark("mei", "梅庵", "seu_mei_01", "梅庵"),
            new Landmark("qian", "前工院", "seu_qian_01", "前工院"),
        };

        public static Landmark ForTarget(string targetName)
        {
            if (string.IsNullOrEmpty(targetName)) return null;
            return Landmarks.FirstOrDefault(l => targetName.StartsWith(l.TargetPrefix, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>读取数据库里的全部 ImageTarget：目标名 → 尺寸。</summary>
        public static Dictionary<string, Vector2> ReadDatabaseTargets()
        {
            var result = new Dictionary<string, Vector2>(StringComparer.Ordinal);
            foreach (var element in XDocument.Load(DatabaseXml).Descendants("ImageTarget"))
            {
                var size = ((string)element.Attribute("size") ?? "").Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                result[(string)element.Attribute("name")] = new Vector2(
                    float.Parse(size[0], System.Globalization.CultureInfo.InvariantCulture),
                    float.Parse(size[1], System.Globalization.CultureInfo.InvariantCulture));
            }
            return result;
        }

        public static string PathOf(Transform t)
        {
            var names = new List<string>();
            for (; t != null; t = t.parent) names.Add(t.name);
            names.Reverse();
            return string.Join("/", names);
        }

        public static string Line(bool ok, string title, IList<string> problems = null)
        {
            return (ok ? "PASS " : "FAIL ") + title + (ok || problems == null || problems.Count == 0 ? "" : " :: " + string.Join("; ", problems));
        }

        /// <summary>
        /// 任务 2 的检查（E3f）：每个数据库目标恰好对应 1 个启用的 ObserverBehaviour，绑定正确的地标，
        /// 尺寸与数据库一致，locationId 符合统一规则。可以在 Edit Mode 下运行；
        /// 在 Play Mode 下必须在识别模拟之前调用（模拟器会缩放目标）。
        /// </summary>
        public static List<string> CheckTargets()
        {
            var lines = new List<string>();
            var database = ReadDatabaseTargets();
            var all = UnityEngine.Object.FindObjectsOfType<ObserverBehaviour>(true)
                .Where(o => !string.IsNullOrEmpty(o.TargetName)).ToList();
            var enabled = all.Where(o => o.isActiveAndEnabled).ToList();
            lines.Add("INFO E3f database targets=" + database.Count + " scene observers=" + all.Count + " enabled=" + enabled.Count);

            int covered = 0;
            foreach (var entry in database.OrderBy(e => e.Key, StringComparer.Ordinal))
            {
                var matches = enabled.Where(o => o.TargetName == entry.Key).ToList();
                var problems = new List<string>();
                string detail = "";
                if (matches.Count != 1)
                {
                    problems.Add("启用的对象数=" + matches.Count + (matches.Count > 1 ? "（" + string.Join("、", matches.Select(m => PathOf(m.transform))) + "）" : ""));
                }
                else
                {
                    var target = matches[0];
                    detail = " " + PathOf(target.transform);
                    CheckTarget(target, entry.Value, problems);
                    if (problems.Count == 0) covered++;
                }
                lines.Add(Line(problems.Count == 0, "E3f " + entry.Key + detail, problems));
            }

            var outside = enabled.Where(o => !database.ContainsKey(o.TargetName)).Select(o => o.TargetName + "@" + PathOf(o.transform)).ToList();
            lines.Add(Line(outside.Count == 0, "E3f 没有数据库之外的启用目标", outside));

            // locationId 规则对停用的重复对象同样适用，免得以后重新启用时带回旧写法。
            var narrations = all.SelectMany(o => o.GetComponentsInChildren<LandmarkNarration>(true)).Distinct().ToList();
            var badIds = narrations.Where(n => !LocationIdRule.IsMatch(n.locationId ?? "") || Landmarks.All(l => l.LocationId != n.locationId))
                .Select(n => PathOf(n.transform) + "=" + n.locationId).ToList();
            lines.Add(Line(badIds.Count == 0, "E3f locationId 规则（含停用对象，共 " + narrations.Count + " 个 LandmarkNarration）", badIds));

            // 手柄射线点不到 3D 按钮，目标下的 HoloLens 按钮必须保持停用。
            var buttons = all.SelectMany(o => o.GetComponentsInChildren<Transform>(true))
                .Where(t => t.name == "PressableButtonHoloLens2").ToList();
            var activeButtons = buttons.Where(t => t.gameObject.activeSelf).Select(PathOf).ToList();
            lines.Add(Line(activeButtons.Count == 0, "E3f HoloLens 按钮已停用 " + (buttons.Count - activeButtons.Count) + "/" + buttons.Count, activeButtons));

            if (Application.isPlaying)
            {
                // 题库在运行时由 GuideQuizDefaults 安装（任务 9 起从 QuizBank 装题），只能在 Play Mode 下检查。
                var quiz = UnityEngine.Object.FindObjectOfType<QuizChallengeController>(true);
                var missing = new List<string>();
                foreach (var landmark in Landmarks)
                {
                    var set = quiz == null || quiz.quizSets == null ? null : quiz.quizSets.FirstOrDefault(s => s != null && s.locationId == landmark.LocationId);
                    if (set == null) missing.Add(landmark.LocationId + " 没有题库");
                    else if (set.landmarkName != landmark.LandmarkName) missing.Add(landmark.LocationId + " 的题库名称是 " + set.landmarkName);
                    else if (set.questions == null || set.questions.Length < QuizChallengeController.MinQuestionCount || set.questions.Length > QuizChallengeController.MaxQuestionCount)
                        missing.Add(landmark.LocationId + " 的题目数 " + (set.questions == null ? 0 : set.questions.Length) + " 不在 3～5 之间");
                }
                lines.Add(Line(missing.Count == 0, "E3f 题库 ID 与地标一致", missing));
            }

            lines.Add(Line(covered == database.Count && outside.Count == 0, "E3f database coverage " + covered + "/" + database.Count));
            return lines;
        }

        static void CheckTarget(ObserverBehaviour target, Vector2 databaseSize, List<string> problems)
        {
            var landmark = ForTarget(target.TargetName);
            if (landmark == null) { problems.Add("目标名不属于任何地标"); return; }

            var image = target as ImageTargetBehaviour;
            if (image == null) problems.Add("不是 ImageTargetBehaviour");
            else
            {
                var serialized = new SerializedObject(image);
                if (image.ImageTargetType != ImageTargetType.PREDEFINED) problems.Add("类型不是 From Database：" + image.ImageTargetType);
                var dataSet = serialized.FindProperty("mDataSetPath").stringValue;
                if (dataSet != DataSetPath) problems.Add("数据库路径=" + dataSet);
                var size = image.GetSize();
                if (Mathf.Abs(size.x - databaseSize.x) > 1e-4f || Mathf.Abs(size.y - databaseSize.y) > 1e-4f)
                    problems.Add("尺寸 " + size.x + "x" + size.y + " 与数据库 " + databaseSize.x + "x" + databaseSize.y + " 不一致");
            }
            if ((target.transform.lossyScale - Vector3.one).sqrMagnitude > 1e-8f) problems.Add("transform 缩放不是 1：" + target.transform.lossyScale);

            var handler = target.GetComponent<DefaultObserverEventHandler>();
            if (handler == null || !handler.enabled) problems.Add("缺少启用的 DefaultObserverEventHandler");

            var binder = target.GetComponent<VuforiaTargetNarrationBinder>();
            if (binder == null || !binder.enabled) problems.Add("缺少启用的 VuforiaTargetNarrationBinder");
            else if (binder.playMediaEntry == null) problems.Add("binder.playMediaEntry 为空");

            // binder 在 Awake 里按"手动赋值 > 自身 > 子物体"取数据，这里用同样的顺序。
            var narration = binder != null && binder.data != null ? binder.data : target.GetComponentInChildren<LandmarkNarration>(true);
            if (narration == null) problems.Add("缺少 LandmarkNarration");
            else
            {
                if (!narration.transform.IsChildOf(target.transform)) problems.Add("讲解数据来自别的对象：" + PathOf(narration.transform));
                if (narration.landmarkName != landmark.LandmarkName) problems.Add("landmarkName=" + narration.landmarkName + " 期望 " + landmark.LandmarkName);
                if (narration.locationId != landmark.LocationId) problems.Add("locationId=" + narration.locationId + " 期望 " + landmark.LocationId);
                if (narration.narrationClip == null) problems.Add("没有讲解音频");
            }

            if (!target.GetComponentsInChildren<TMP_Text>(true).Any(t => (t.text ?? "").Contains(landmark.ContentKeyword)))
                problems.Add("内容文字不含「" + landmark.ContentKeyword + "」");
            // 任务 7：数字人改为全场景共用 1 个（AvatarPresenter 管理），每个目标下只需要一个锚点；旧的 Character1 已停用。
            if (!target.transform.Cast<Transform>().Any(c => c.name == AvatarPresenter.AnchorName))
                problems.Add("没有数字人锚点 " + AvatarPresenter.AnchorName);
        }

        [MenuItem("SRTP/编辑器回归/目标覆盖检查（静态）")]
        [MenuItem("SRTP/EditorRegression/CheckTargets")]
        public static void CheckTargetsMenu()
        {
            var lines = CheckTargets();
            Debug.Log("[TourRegression] E3f " + (lines.Any(l => l.StartsWith("FAIL ")) ? "FAIL" : "PASS") + "\n" + string.Join("\n", lines));
        }
    }

    /// <summary>
    /// 一键回归（E3）：进入 Play Mode，依次做冒烟、识别链路模拟、UI 可点击性、性能快照和各任务登记的检查，
    /// 把结果写入 Logs/TourRegression.txt，然后退出 Play Mode。
    /// </summary>
    public static class TourEditorRegression
    {
        const string PendingKey = "SRTP.TourRegression.Pending";
        const string ShotFolderKey = "SRTP.TourRegression.ShotFolder";
        // 任务 8："退出再进入 Play Mode"的第二阶段。第一阶段的报告行和截图目录存在 SessionState 里，跨程序集重载带过去。
        const string PhaseKey = "SRTP.TourRegression.Phase";
        const string SavedReportKey = "SRTP.TourRegression.Report";
        const string ShotDirKey = "SRTP.TourRegression.ShotDir";
        // 任务 8：回归会改动游览进度存档和新手引导标记，开跑前备份到这里，结束后还原。
        const string UserStateDir = "Library/TourRegressionUserState";
        const string ReportPath = "Logs/TourRegression.txt";
        const float SimDistance = 0.5f;    // "屏幕测试"档：距离 0.5 m
        const float SimWidth = 0.283f;     // "屏幕测试"档：宽 0.283 m
        const double StartupSeconds = 4.5; // PicoRuntimeBridge 在编辑器里约 3 s 后创建射线并设置 Canvas.worldCamera
        const double SmokeSeconds = 10;
        const double TimeoutSeconds = 1500; // B 组详情资料卡（2026-10-28）多了 5 个例程，1200 → 1500；地标互动展品（2026-10-19）多了 11 个例程（全量超过 720 s），720 → 1200；任务 8 起回归带截图约 280 s，原来的 300 s 太紧；任务 10 的检查约多 2 分钟（视频要等开始播放、提示条要等 8 s 超时），480 → 720

        /// <summary>开发日志"已知错误白名单"里的条目。只在这里登记，其余 Error / Exception 一律算失败。</summary>
        static readonly string[] ErrorWhitelist = { "GenericJoystickController" };

        static readonly List<KeyValuePair<string, Func<bool>>> Extensions = new List<KeyValuePair<string, Func<bool>>>();
        static readonly List<KeyValuePair<string, Func<List<string>, IEnumerator>>> Routines = new List<KeyValuePair<string, Func<List<string>, IEnumerator>>>();
        static readonly List<KeyValuePair<string, Action<List<string>>>> BeforeRestart = new List<KeyValuePair<string, Action<List<string>>>>();
        static readonly List<KeyValuePair<string, Func<List<string>, IEnumerator>>> AfterRestart = new List<KeyValuePair<string, Func<List<string>, IEnumerator>>>();
        static readonly List<KeyValuePair<string, Func<List<string>, IEnumerator>>> BeforeExit = new List<KeyValuePair<string, Func<List<string>, IEnumerator>>>();
        static readonly List<string> Report = new List<string>();
        static readonly List<string> Errors = new List<string>();
        static int whitelistedErrors;
        static IEnumerator routine;
        static object waiting;
        static double beginTime;
        static double playStartTime;
        static string currentShotDir; // 带截图运行时的截图目录；否则为 null

        sealed class WaitFrames { public int UntilFrame; }
        sealed class WaitSeconds { public double Until; }

        public static object Frames(int count) { return new WaitFrames { UntilFrame = Time.frameCount + count }; }
        public static object Seconds(double seconds) { return new WaitSeconds { Until = EditorApplication.timeSinceStartup + seconds }; }

        // 任务 11：检查故意走失败路径时，被测代码自己会记 Error（例如 QAPanelController 请求失败时的 Debug.LogError）。
        // 在 BeginExpectedErrors 与 EndExpectedErrors 之间，第一行含 tag 的 Error 只计数、不算进 E3a，由检查自己核对条数；
        // 其他 Error 照常拦截，作用域外也照常拦截。检查结束时作用域还开着算失败（见 Run）。
        static string expectedErrorTag;
        static int expectedErrorCount;

        public static void BeginExpectedErrors(string tag)
        {
            lock (Errors) { expectedErrorTag = tag; expectedErrorCount = 0; }
        }

        /// <summary>结束作用域，返回作用域内记到的预期 Error 条数。</summary>
        public static int EndExpectedErrors()
        {
            lock (Errors)
            {
                int count = expectedErrorCount;
                expectedErrorTag = null;
                expectedErrorCount = 0;
                return count;
            }
        }

        static bool ExpectedErrorScopeOpen { get { lock (Errors) return expectedErrorTag != null; } }

        [MenuItem("SRTP/编辑器回归/运行全部")]
        [MenuItem("SRTP/EditorRegression/RunAll")]
        public static void RunAll() { Launch(""); }

        [MenuItem("SRTP/编辑器回归/运行全部并截图")]
        [MenuItem("SRTP/EditorRegression/RunAllWithScreenshots")]
        public static void RunAllWithScreenshotsMenu() { Launch("回归截图"); }

        /// <summary>运行回归，并把"未识别 + 每个启用目标"的截图存到 DevScreenshots/&lt;taskFolder&gt;/&lt;时间&gt;/。</summary>
        public static void RunAllWithScreenshots(string taskFolder) { Launch(taskFolder); }

        /// <summary>
        /// 扩展点（E3e）：后续任务在自己的 [InitializeOnLoadMethod] 里登记检查项，回归结束前会逐个执行。
        /// 检查项在 Play Mode 下运行，返回 true 表示通过。
        /// </summary>
        public static void RegisterCheck(string name, Func<bool> check)
        {
            Extensions.RemoveAll(e => e.Key == name);
            Extensions.Add(new KeyValuePair<string, Func<bool>>(name, check));
        }

        /// <summary>
        /// 扩展点（E3e）的协程版本：检查需要跨帧等待（例如等动画播完）时用它。
        /// 协程里用 yield return TourEditorRegression.Frames(n) 或 Seconds(s) 等待，
        /// 把以 "PASS " / "FAIL " / "INFO " 开头的结果行加进传入的列表。
        /// </summary>
        public static void RegisterRoutine(string name, Func<List<string>, IEnumerator> routine)
        {
            Routines.RemoveAll(e => e.Key == name);
            Routines.Add(new KeyValuePair<string, Func<List<string>, IEnumerator>>(name, routine));
        }

        /// <summary>
        /// 扩展点（任务 8）：需要"退出再进入 Play Mode"之后才能检查的内容。第一阶段（全部检查 + E3a 冒烟）结束后，
        /// 回归退出 Play Mode，在 Edit Mode 下依次执行各任务的 beforeRestart（可以为 null，例如清掉某个标记），
        /// 再重新进入 Play Mode，执行 afterRestart 协程，最后再做一次 E3a 冒烟。报告行的写法与 RegisterRoutine 相同。
        /// </summary>
        public static void RegisterAfterRestart(string name, Action<List<string>> beforeRestart, Func<List<string>, IEnumerator> afterRestart)
        {
            BeforeRestart.RemoveAll(e => e.Key == name);
            AfterRestart.RemoveAll(e => e.Key == name);
            if (beforeRestart != null) BeforeRestart.Add(new KeyValuePair<string, Action<List<string>>>(name, beforeRestart));
            AfterRestart.Add(new KeyValuePair<string, Func<List<string>, IEnumerator>>(name, afterRestart));
        }

        /// <summary>
        /// 扩展点（任务 12）：第一阶段所有检查（E3e）跑完之后、E3a 冒烟和退出 Play Mode 之前执行的协程（仍在 Play Mode 里）。
        /// 用来在 Play Mode 里做出"要带过重启"的改动（例如通过设置面板改设置），又不影响其他任务的检查：
        /// 各任务检查的执行顺序不固定，在自己的检查里改了就会影响排在后面的检查。配合 RegisterAfterRestart 使用。
        /// </summary>
        public static void RegisterBeforeExit(string name, Func<List<string>, IEnumerator> routine)
        {
            BeforeExit.RemoveAll(e => e.Key == name);
            BeforeExit.Add(new KeyValuePair<string, Func<List<string>, IEnumerator>>(name, routine));
        }

        static void Launch(string screenshotFolder)
        {
            if (routine != null || SessionState.GetBool(PendingKey, false))
            {
                Debug.Log("[TourRegression] 回归已在运行。");
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.Log("[TourRegression] 请先退出 Play Mode：回归要从头记录 Play Mode 的日志。");
                return;
            }
            SaveUserState();
            SessionState.SetBool(PendingKey, true);
            SessionState.SetString(ShotFolderKey, screenshotFolder ?? "");
            SessionState.SetInt(PhaseKey, 1);
            SessionState.EraseString(SavedReportKey);
            SessionState.EraseString(ShotDirKey);
            // 进入 Play Mode 会重载程序集，之后由 Resume 接手；如果关闭了重载，就由这个回调接手。
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.EnterPlaymode();
        }

        static void OnPlayModeStateChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(PendingKey, false)) Begin();
        }

        [InitializeOnLoadMethod]
        static void Resume()
        {
            if (!SessionState.GetBool(PendingKey, false))
            {
                // 上一次回归没来得及还原存档（例如中途关了编辑器）：这里补上。
                if (!EditorApplication.isPlayingOrWillChangePlaymode) RestoreUserState();
                return;
            }
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                // 标记是上一次没跑完留下的（例如中途重新编译）。
                SessionState.EraseBool(PendingKey);
                RestoreUserState();
                return;
            }
            Begin();
        }

        static void Begin()
        {
            if (routine != null) return;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            Report.Clear();
            int phase = SessionState.GetInt(PhaseKey, 1);
            if (phase == 2) Report.AddRange(SessionState.GetString(SavedReportKey, "").Split('\n').Where(l => l.Length > 0));
            lock (Errors) { Errors.Clear(); whitelistedErrors = 0; expectedErrorTag = null; expectedErrorCount = 0; }
            Application.logMessageReceivedThreaded += OnLog;
            beginTime = EditorApplication.timeSinceStartup;
            playStartTime = 0;
            waiting = null;
            // 任务 8：前面各任务的检查跑的时候不弹到访提示、寻找提示和总结（它们会改变那些检查的画面）；任务 8 的检查自己打开。
            // 重启后的第二阶段按真实启动来，不压制。
            TourProgress.SuppressPopups = phase == 1;
            // 叮东互动（2026-10-24）：回归里叮东不主动说话、不弹选项卡（会改变气泡和卡片区的检查结果）
            SRTP.Tour.DingdongInteraction.SuppressForTests = true;
            // A/C 实验（2026-10-16）：App 启动先进开始页；回归不弹开始页、不开会话，旧检查按 v22b 的行为跑，研究检查自己开会话。
            SRTP.Tour.Research.ResearchFlow.UseLegacyForTests();
            routine = phase == 2 ? RunAfterRestart() : Run(SessionState.GetString(ShotFolderKey, ""));
            EditorApplication.update += Tick;
        }

        static void OnLog(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            string first = (condition ?? "").Split('\n')[0];
            lock (Errors)
            {
                if (expectedErrorTag != null && first.IndexOf(expectedErrorTag, StringComparison.Ordinal) >= 0) { expectedErrorCount++; return; }
                if (ErrorWhitelist.Any(w => first.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)) whitelistedErrors++;
                else Errors.Add(type + ": " + first);
            }
        }

        static void Tick()
        {
            if (routine == null) return;
            try
            {
                if (EditorApplication.timeSinceStartup - beginTime > TimeoutSeconds)
                {
                    Report.Add("FAIL runner 超时（" + TimeoutSeconds + " s）");
                    Finish();
                    return;
                }
                if (!EditorApplication.isPlaying)
                {
                    if (playStartTime > 0)
                    {
                        Report.Add("FAIL runner Play Mode 在回归结束前退出");
                        Finish();
                    }
                    return;
                }
                if (playStartTime <= 0) playStartTime = EditorApplication.timeSinceStartup;

                var frames = waiting as WaitFrames;
                if (frames != null && Time.frameCount < frames.UntilFrame) return;
                var seconds = waiting as WaitSeconds;
                if (seconds != null && EditorApplication.timeSinceStartup < seconds.Until) return;

                if (routine.MoveNext()) waiting = routine.Current;
                else if (restartRequested) Restart();
                else Finish();
            }
            catch (Exception e)
            {
                Report.Add("FAIL runner 异常：" + e.GetType().Name + " " + e.Message);
                Debug.LogException(e);
                Finish();
            }
        }

        static IEnumerator Run(string screenshotFolder)
        {
            var scene = SceneManager.GetActiveScene();
            Report.Add("TourRegression " + DateTime.Now.ToString("s") + " scene=" + scene.path);
            yield return Seconds(StartupSeconds);

            // 任务 2：静态检查要在识别模拟之前做。
            Report.AddRange(TourLandmarkRules.CheckTargets());

            string shotDir = string.IsNullOrEmpty(screenshotFolder) ? null : TourScreenshot.SessionDir(screenshotFolder);
            currentShotDir = shotDir;
            if (shotDir != null)
            {
                yield return Frames(2);
                AddShot(shotDir, "00_未识别");
            }

            // E3b 识别链路模拟：一次只识别一个目标。
            var observers = TourTargetSimulator.EnabledObservers().OrderBy(o => o.TargetName, StringComparer.Ordinal).ToList();
            Report.Add("INFO E3b enabled observers=" + observers.Count);
            int index = 0;
            foreach (var observer in observers)
            {
                index++;
                TourTargetSimulator.SetStatus(observer, Status.TRACKED, SimDistance, SimWidth);
                yield return Frames(3);
                Report.Add(CheckVisible(observer, "TRACKED"));
                if (shotDir != null)
                {
                    yield return Seconds(1.0);
                    AddShot(shotDir, index.ToString("00") + "_" + observer.TargetName);
                }
                Report.Add(CheckQuiz(observer));

                TourTargetSimulator.SetStatus(observer, Status.EXTENDED_TRACKED, SimDistance, SimWidth);
                yield return Frames(3);
                Report.Add(CheckVisible(observer, "EXTENDED_TRACKED"));

                TourTargetSimulator.SetStatus(observer, Status.NO_POSE, SimDistance, SimWidth);
                yield return Frames(3);
                Report.Add(CheckCleared(observer));
            }

            // E3c UI 可点击性 + E3d 性能快照：未识别时。
            yield return Frames(3);
            Report.AddRange(CheckButtons("未识别"));
            Report.Add(Perf("未识别"));

            // 识别 door8 并打开答题面板时再做一遍（路线第 2.7 节规定的性能场景）。
            var door = observers.FirstOrDefault(o => o.TargetName == "door8");
            var quiz = UnityEngine.Object.FindObjectOfType<QuizChallengeController>(true);
            if (door != null)
            {
                TourTargetSimulator.SetStatus(door, Status.TRACKED, SimDistance, SimWidth);
                yield return Frames(3);
                Report.AddRange(CheckButtons("识别 door8"));
                if (quiz != null) quiz.StartChallenge();
                yield return Frames(5);
                // 任务 6：识别特效只播约 1 s。等它播完再记性能快照，否则数字取决于 door8 上一次识别是否在 10 s 冷却之内
                // （带截图运行时 E3b 更慢，冷却已过，特效会播）。特效播放中的数字由任务 6 的检查单独记录。
                for (int i = 0; i < 300 && TargetFoundEffect.ActiveCount > 0; i++) yield return Frames(1);
                Report.AddRange(CheckButtons("识别 door8 + 答题面板", quiz != null && quiz.quizChallengeRoot != null ? quiz.quizChallengeRoot.transform : null));
                Report.Add(Perf("识别 door8 + 答题面板"));
                if (quiz != null) quiz.CloseChallenge();
                TourTargetSimulator.SetStatus(door, Status.NO_POSE, SimDistance, SimWidth);
                yield return Frames(3);
            }

            // 各面板打开时的可点击性（任务 3）；带截图运行时顺便截取每个面板（E4）。
            var panels = PanelStates(observers, shotDir);
            while (panels.MoveNext()) yield return panels.Current;

            // E3e 各任务登记的检查。
            foreach (var extension in Extensions.ToArray())
            {
                bool ok;
                try { ok = extension.Value(); }
                catch (Exception e) { ok = false; Report.Add("INFO E3e " + extension.Key + " 抛出 " + e.GetType().Name + "：" + e.Message); }
                Report.Add(TourLandmarkRules.Line(ok, "E3e " + extension.Key));
            }
            foreach (var extension in Routines.ToArray())
            {
                int before = Report.Count;
                // 叮东对话问答（2026-10-25）：上一个例程关掉问答后叮东还在挥手 / 走回（约 2.3 s），立刻收尾，免得下一个例程看到走动中的叮东
                if (AvatarPresenter.Instance != null) AvatarPresenter.Instance.FinishChatNow();
                var steps = extension.Value(Report);
                while (true)
                {
                    bool more;
                    try { more = steps.MoveNext(); }
                    catch (Exception e) { more = false; Report.Add("FAIL E3e " + extension.Key + " 抛出 " + e.GetType().Name + "：" + e.Message); }
                    if (!more) break;
                    yield return steps.Current;
                }
                if (ExpectedErrorScopeOpen)
                {
                    EndExpectedErrors();
                    Report.Add("FAIL E3e " + extension.Key + " 结束时「预期错误」作用域没有关闭");
                }
                bool failed = Report.Skip(before).Any(l => l.StartsWith("FAIL "));
                Report.Add(TourLandmarkRules.Line(!failed, "E3e " + extension.Key));
            }
            Report.Add("INFO E3e extension checks=" + (Extensions.Count + Routines.Count));

            // 任务 12：退出前的协程（只在有重启阶段时有意义）。
            foreach (var extension in BeforeExit.ToArray())
            {
                int before = Report.Count;
                var steps = extension.Value(Report);
                while (true)
                {
                    bool more;
                    try { more = steps.MoveNext(); }
                    catch (Exception e) { more = false; Report.Add("FAIL 退出前 " + extension.Key + " 抛出 " + e.GetType().Name + "：" + e.Message); }
                    if (!more) break;
                    yield return steps.Current;
                }
                bool failed = Report.Skip(before).Any(l => l.StartsWith("FAIL "));
                Report.Add(TourLandmarkRules.Line(!failed, "退出前 " + extension.Key));
            }

            // E3a 冒烟：Play Mode 至少运行 10 s，全程没有白名单之外的 Error / Exception。
            while (EditorApplication.timeSinceStartup - playStartTime < SmokeSeconds) yield return Seconds(0.5);
            yield return Frames(2);
            List<string> errors;
            int whitelisted;
            lock (Errors) { errors = Errors.Distinct().ToList(); whitelisted = whitelistedErrors; }
            Report.Add(TourLandmarkRules.Line(errors.Count == 0,
                "E3a smoke play=" + (EditorApplication.timeSinceStartup - playStartTime).ToString("0.0") + "s errors=" + errors.Count + " whitelisted=" + whitelisted, errors));

            // 任务 8：有需要重启后检查的内容时，退出 Play Mode 再进入，接着跑第二阶段。
            if (AfterRestart.Count > 0) restartRequested = true;
        }

        static bool restartRequested;

        /// <summary>第二阶段：重新进入 Play Mode 之后，执行各任务登记的 afterRestart，再做一次 E3a 冒烟。</summary>
        static IEnumerator RunAfterRestart()
        {
            string dir = SessionState.GetString(ShotDirKey, "");
            currentShotDir = dir.Length > 0 ? dir : null;
            Report.Add("INFO 重启 Play Mode 后继续 " + DateTime.Now.ToString("s"));
            yield return Seconds(StartupSeconds);
            foreach (var extension in AfterRestart.ToArray())
            {
                int before = Report.Count;
                var steps = extension.Value(Report);
                while (true)
                {
                    bool more;
                    try { more = steps.MoveNext(); }
                    catch (Exception e) { more = false; Report.Add("FAIL 重启后 " + extension.Key + " 抛出 " + e.GetType().Name + "：" + e.Message); }
                    if (!more) break;
                    yield return steps.Current;
                }
                bool failed = Report.Skip(before).Any(l => l.StartsWith("FAIL "));
                Report.Add(TourLandmarkRules.Line(!failed, "重启后 " + extension.Key));
            }
            while (EditorApplication.timeSinceStartup - playStartTime < SmokeSeconds) yield return Seconds(0.5);
            yield return Frames(2);
            List<string> errors;
            int whitelisted;
            lock (Errors) { errors = Errors.Distinct().ToList(); whitelisted = whitelistedErrors; }
            Report.Add(TourLandmarkRules.Line(errors.Count == 0,
                "E3a smoke（重启后）play=" + (EditorApplication.timeSinceStartup - playStartTime).ToString("0.0") + "s errors=" + errors.Count + " whitelisted=" + whitelisted, errors));
        }

        /// <summary>第一阶段结束：保存报告，退出 Play Mode；回到 Edit Mode 后执行 beforeRestart，再进入 Play Mode。</summary>
        static void Restart()
        {
            Application.logMessageReceivedThreaded -= OnLog;
            EditorApplication.update -= Tick;
            SessionState.SetString(SavedReportKey, string.Join("\n", Report));
            SessionState.SetString(ShotDirKey, currentShotDir ?? "");
            SessionState.SetInt(PhaseKey, 2);
            routine = null;
            waiting = null;
            currentShotDir = null;
            restartRequested = false;
            EditorApplication.playModeStateChanged += OnRestartStateChanged;
            EditorApplication.isPlaying = false;
        }

        static void OnRestartStateChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode) return;
            EditorApplication.playModeStateChanged -= OnRestartStateChanged;
            var lines = new List<string>();
            foreach (var action in BeforeRestart.ToArray())
            {
                try { action.Value(lines); }
                catch (Exception e) { lines.Add("FAIL 重启前 " + action.Key + " 抛出 " + e.GetType().Name + "：" + e.Message); }
            }
            if (lines.Count > 0) SessionState.SetString(SavedReportKey, SessionState.GetString(SavedReportKey, "") + "\n" + string.Join("\n", lines));
            // 进入 Play Mode 会重载程序集，之后由 Resume 接手；如果关闭了重载，就由这个回调接手。
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorApplication.EnterPlaymode();
        }

        // ------------------------------------------------------------ 用户存档的备份与还原（任务 8）

        /// <summary>
        /// 开跑前：备份游览进度存档和新手引导标记，然后改成测试用的状态（没有存档、引导已看过）。
        /// 任务 12：同时备份用户的设置（TourSettings 的全部键），回归一律从默认设置开始跑。
        /// </summary>
        static void SaveUserState()
        {
            RestoreUserState(); // 上一次没还原的先还原
            Directory.CreateDirectory(UserStateDir);
            string path = TourProgress.FilePath;
            if (File.Exists(path)) File.Copy(path, UserStateDir + "/" + TourProgress.FileName, true);
            File.WriteAllText(UserStateDir + "/onboarding.txt", PlayerPrefs.HasKey(OnboardingPanel.SeenKey) ? PlayerPrefs.GetInt(OnboardingPanel.SeenKey).ToString() : "absent");
            File.WriteAllLines(UserStateDir + "/settings.txt", TourSettings.AllKeys.Select(k => k + "=" + (PlayerPrefs.HasKey(k) ? PlayerPrefs.GetInt(k).ToString() : "absent")).ToArray());
            foreach (string key in TourSettings.AllKeys) PlayerPrefs.DeleteKey(key);
            DeleteProgressFiles();
            PlayerPrefs.SetInt(OnboardingPanel.SeenKey, 1);
            PlayerPrefs.Save();
        }

        static void DeleteProgressFiles()
        {
            string path = TourProgress.FilePath;
            foreach (string file in new[] { path, path + ".tmp" })
                if (File.Exists(file)) File.Delete(file);
        }

        /// <summary>还原开跑前的存档和引导标记（必须在退出 Play Mode 之后：TourProgress 退出时还会存一次档）。</summary>
        static void RestoreUserState()
        {
            if (!Directory.Exists(UserStateDir)) return;
            try
            {
                DeleteProgressFiles();
                string saved = UserStateDir + "/" + TourProgress.FileName;
                if (File.Exists(saved)) File.Copy(saved, TourProgress.FilePath, true);
                string flagFile = UserStateDir + "/onboarding.txt";
                string flag = File.Exists(flagFile) ? File.ReadAllText(flagFile).Trim() : "absent";
                int value;
                if (int.TryParse(flag, out value)) PlayerPrefs.SetInt(OnboardingPanel.SeenKey, value);
                else PlayerPrefs.DeleteKey(OnboardingPanel.SeenKey);
                string settingsFile = UserStateDir + "/settings.txt";
                if (File.Exists(settingsFile))
                {
                    foreach (string line in File.ReadAllLines(settingsFile))
                    {
                        int eq = line.IndexOf('=');
                        if (eq <= 0) continue;
                        string key = line.Substring(0, eq);
                        if (int.TryParse(line.Substring(eq + 1), out value)) PlayerPrefs.SetInt(key, value);
                        else PlayerPrefs.DeleteKey(key);
                    }
                }
                PlayerPrefs.Save();
                Directory.Delete(UserStateDir, true);
                Debug.Log("[TourRegression] 已还原游览进度存档、新手引导标记（" + flag + "）和用户设置。");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[TourRegression] 还原用户存档失败，备份留在 " + UserStateDir + "：" + e.Message);
            }
        }

        static void OnFinishedStateChanged(PlayModeStateChange change)
        {
            if (change != PlayModeStateChange.EnteredEditMode) return;
            EditorApplication.playModeStateChanged -= OnFinishedStateChanged;
            RestoreUserState();
        }

        /// <summary>
        /// 通过导航栏（PanelManager）逐个打开讲解、问答、答题（含答题结果、挑战完成）、视频面板。
        /// 每次都不先关上一个面板，直接点下一个入口，检查面板互斥；每个状态做一遍可点击性检查；shotDir 不为空时截图。
        /// 只调用本地的开关逻辑（不联网、不录音）。用 hall11：四个地标里大门没有视频。
        /// </summary>
        static IEnumerator PanelStates(List<ObserverBehaviour> observers, string shotDir)
        {
            var target = observers.FirstOrDefault(o => o.TargetName == "hall11");
            var quiz = UnityEngine.Object.FindObjectOfType<QuizChallengeController>(true);
            var manager = PanelManager.Instance;
            if (target == null || quiz == null || manager == null)
            {
                Report.Add("FAIL E3c 面板状态：缺少 hall11 / QuizChallengeController / PanelManager");
                yield break;
            }

            yield return Seconds(0.4); // 等上一个状态的面板关闭、按钮颜色过渡结束
            if (shotDir != null) AddPanelShot(shotDir, "19_未识别");
            TourTargetSimulator.SetStatus(target, Status.TRACKED, SimDistance, SimWidth);
            yield return Seconds(0.6);
            Report.Add(CheckExclusive(manager, "", "识别 hall11，未打开面板"));
            Report.AddRange(CheckButtons("识别 hall11"));
            if (shotDir != null) AddPanelShot(shotDir, "20_识别hall11");

            manager.OnNavClicked(PanelManager.NarrationId); // 任务 5：打开讲解面板，同时开始播放
            yield return Seconds(1.5);
            Report.Add(CheckExclusive(manager, PanelManager.NarrationId, "讲解面板"));
            Report.AddRange(CheckButtons("讲解面板"));
            if (shotDir != null) AddPanelShot(shotDir, "21_讲解面板");

            manager.OnNavClicked(PanelManager.QaId); // 讲解面板还开着
            yield return Seconds(0.6);
            Report.Add(CheckExclusive(manager, PanelManager.QaId, "问答面板"));
            Report.AddRange(CheckButtons("问答面板"));
            if (shotDir != null) AddPanelShot(shotDir, "22_问答面板");

            manager.OnNavClicked(PanelManager.QuizId); // 问答面板还开着
            yield return Seconds(0.6);
            Report.Add(CheckExclusive(manager, PanelManager.QuizId, "答题面板"));
            Report.AddRange(CheckButtons("答题面板"));
            if (shotDir != null) AddPanelShot(shotDir, "23_答题面板");

            quiz.SelectAnswer(0);
            yield return Seconds(0.6);
            Report.Add(CheckExclusive(manager, PanelManager.QuizId, "答题结果"));
            Report.AddRange(CheckButtons("答题结果"));
            if (shotDir != null) AddPanelShot(shotDir, "24_答题结果");

            for (int guard = 0; guard < 10 && quiz.successPanel != null && !quiz.successPanel.activeInHierarchy; guard++)
            {
                quiz.NextQuestion();
                yield return Frames(2);
                if (quiz.successPanel.activeInHierarchy) break;
                quiz.SelectAnswer(0);
                yield return Frames(2);
            }
            yield return Seconds(0.6);
            Report.Add(CheckExclusive(manager, PanelManager.QuizId, "挑战完成"));
            Report.AddRange(CheckButtons("挑战完成"));
            if (shotDir != null) AddPanelShot(shotDir, "25_挑战完成");

            manager.OnNavClicked(PanelManager.MediaId); // 挑战完成面板还开着
            yield return Seconds(1.0);
            Report.Add(CheckExclusive(manager, PanelManager.MediaId, "视频面板"));
            Report.AddRange(CheckButtons("视频面板"));
            if (shotDir != null) AddPanelShot(shotDir, "26_视频面板");

            // 既有脚本绕过导航栏直接打开面板时，也只保留刚打开的那个。
            quiz.StartChallenge();
            yield return Seconds(0.4);
            Report.Add(CheckExclusive(manager, PanelManager.QuizId, "视频开着时由既有脚本直接打开答题"));

            manager.CloseCurrent();
            yield return Seconds(0.6);
            Report.Add(CheckExclusive(manager, "", "全部关闭"));

            if (NarrationManager.Instance != null) NarrationManager.Instance.Stop(); // 讲解面板那一步开始的讲解
            TourTargetSimulator.SetStatus(target, Status.NO_POSE, SimDistance, SimWidth);
            yield return Frames(3);
        }

        /// <summary>面板互斥：只有 expectedId 对应的面板是打开的（expectedId 为空表示都关着）。</summary>
        static string CheckExclusive(PanelManager manager, string expectedId, string state)
        {
            var problems = new List<string>();
            foreach (var entry in manager.entries)
            {
                if (entry.panel == null) continue;
                bool open = entry.panel.activeInHierarchy;
                if (open != (entry.id == expectedId)) problems.Add(entry.panel.name + (open ? " 是打开的" : " 没有打开"));
            }
            if (manager.CurrentId != expectedId) problems.Add("CurrentId=" + manager.CurrentId);
            return TourLandmarkRules.Line(problems.Count == 0, "E3c 面板互斥（" + state + "）", problems);
        }

        /// <summary>面板截图：50° 能看全状态条、面板和导航栏；90° 接近头显单眼视场。</summary>
        static void AddPanelShot(string dir, string name)
        {
            Report.Add("INFO E4 " + TourScreenshot.Capture(dir, name + "_界面", 50f, 2560, 1440));
            Report.Add("INFO E4 " + TourScreenshot.Capture(dir, name + "_90度", 90f));
        }

        /// <summary>给各任务登记的检查用：带截图运行时截一组面板截图，否则什么都不做。</summary>
        public static void PanelShot(string name)
        {
            if (currentShotDir != null) AddPanelShot(currentShotDir, name);
        }

        /// <summary>带截图运行时的截图目录；不截图时为 null（任务 6 起，各任务的检查自己决定截什么）。</summary>
        public static string CurrentShotDir { get { return currentShotDir; } }

        /// <summary>
        /// E3d 性能快照的同一口径（批次、SetPass、三角形、蒙皮网格、可见贴图），给各任务的检查记录额外的场景用。
        /// 返回以 "INFO " 开头的一行。
        /// </summary>
        public static string PerfLine(string state)
        {
            return "INFO" + Perf(state).Substring("PASS".Length);
        }

        static void AddShot(string dir, string name)
        {
            Report.Add("INFO E4 " + TourScreenshot.Capture(dir, name));
            Report.Add("INFO E4 " + TourScreenshot.Capture(dir, name + "_近景", 40f));
        }

        static LandmarkNarration NarrationOf(ObserverBehaviour observer)
        {
            var binder = observer.GetComponent<VuforiaTargetNarrationBinder>();
            return binder != null && binder.data != null ? binder.data : observer.GetComponentInChildren<LandmarkNarration>(true);
        }

        static string Title(ObserverBehaviour observer, string phase)
        {
            var landmark = TourLandmarkRules.ForTarget(observer.TargetName);
            return "E3b " + observer.TargetName + " " + phase + (landmark == null ? "" : " [" + landmark.LandmarkName + " / " + landmark.LocationId + "]");
        }

        /// <summary>TRACKED / EXTENDED_TRACKED：地点、讲解和内容都属于这个目标的地标。</summary>
        static string CheckVisible(ObserverBehaviour observer, string phase)
        {
            var problems = new List<string>();
            var landmark = TourLandmarkRules.ForTarget(observer.TargetName);
            var narration = NarrationOf(observer);
            if (landmark == null) problems.Add("目标名不属于任何地标");
            if (narration == null) problems.Add("缺少 LandmarkNarration");

            var context = AppContext.I;
            if (context == null) problems.Add("AppContext 不存在");
            else
            {
                if (narration != null && context.CurrentLocationId != narration.locationId)
                    problems.Add("CurrentLocationId=" + context.CurrentLocationId + " 不等于目标数据 " + narration.locationId);
                if (landmark != null && context.CurrentLocationId != landmark.LocationId)
                    problems.Add("CurrentLocationId=" + context.CurrentLocationId + " 期望 " + landmark.LocationId);
                if (landmark != null && context.CurrentLandmarkName != landmark.LandmarkName)
                    problems.Add("CurrentLandmarkName=" + context.CurrentLandmarkName + " 期望 " + landmark.LandmarkName);
            }

            var manager = NarrationManager.Instance;
            if (manager == null) problems.Add("NarrationManager 不存在");
            else if (narration != null)
            {
                if (manager.currentLandmarkName != narration.landmarkName) problems.Add("讲解名称=" + manager.currentLandmarkName);
                if (manager.currentClip == null || manager.currentClip != narration.narrationClip)
                    problems.Add("讲解音频=" + (manager.currentClip == null ? "空" : manager.currentClip.name));
            }

            var renderers = observer.GetComponentsInChildren<Renderer>(false);
            if (renderers.Length == 0) problems.Add("目标下没有内容渲染器");
            var hidden = renderers.Where(r => !r.enabled).Select(r => r.name).ToList();
            if (hidden.Count > 0) problems.Add("渲染器未启用：" + string.Join("、", hidden));
            if (landmark != null && !observer.GetComponentsInChildren<TMP_Text>(false).Any(t => t.enabled && (t.text ?? "").Contains(landmark.ContentKeyword)))
                problems.Add("可见正文不含「" + landmark.ContentKeyword + "」");

            var binder = observer.GetComponent<VuforiaTargetNarrationBinder>();
            if (binder == null || binder.playMediaEntry == null) problems.Add("没有播放影像入口");
            else if (binder.playMediaEntry.playMediaPanel != null && !binder.playMediaEntry.playMediaPanel.activeSelf) problems.Add("播放影像按钮未显示");

            return TourLandmarkRules.Line(problems.Count == 0, Title(observer, phase), problems);
        }

        /// <summary>识别到目标时点"开始问答挑战"能打开这个地标的题库。只在本地开关面板，不联网、不录音。</summary>
        static string CheckQuiz(ObserverBehaviour observer)
        {
            var problems = new List<string>();
            var quiz = UnityEngine.Object.FindObjectOfType<QuizChallengeController>(true);
            if (quiz == null || quiz.quizChallengeRoot == null) problems.Add("QuizChallengeController 不可用");
            else
            {
                quiz.StartChallenge();
                if (!quiz.quizChallengeRoot.activeSelf) problems.Add("题库没有打开（没有匹配的 locationId）");
                quiz.CloseChallenge();
            }
            return TourLandmarkRules.Line(problems.Count == 0, Title(observer, "quiz"), problems);
        }

        /// <summary>NO_POSE：地点清除，内容隐藏。</summary>
        static string CheckCleared(ObserverBehaviour observer)
        {
            var problems = new List<string>();
            var context = AppContext.I;
            if (context != null && !(string.IsNullOrEmpty(context.CurrentLocationId) && string.IsNullOrEmpty(context.CurrentLandmarkName)))
                problems.Add("地点没有清除：" + context.CurrentLocationId + " / " + context.CurrentLandmarkName);
            var visible = observer.GetComponentsInChildren<Renderer>(false).Where(r => r.enabled).Select(r => r.name).ToList();
            if (visible.Count > 0) problems.Add("渲染器仍然显示：" + string.Join("、", visible));
            var binder = observer.GetComponent<VuforiaTargetNarrationBinder>();
            if (binder != null && binder.playMediaEntry != null && binder.playMediaEntry.playMediaPanel != null && binder.playMediaEntry.playMediaPanel.activeSelf)
                problems.Add("播放影像按钮没有隐藏");
            return TourLandmarkRules.Line(problems.Count == 0, Title(observer, "NO_POSE"), problems);
        }

        /// <summary>
        /// E3c：与 PicoRuntimeBridge.HandRay 相同的算法。取 Canvas 平面上的点，用 canvas.worldCamera 换成屏幕坐标，
        /// 交给 GraphicRaycaster，取最上层命中物体，再向上找 IPointerClickHandler，结果必须正好是这个按钮。
        /// 只验证能点中，不触发 onClick。
        /// 传入 openPanel 时，面板之外被它挡住的按钮只记为 INFO：面板打开时盖住后面的按钮是正常的。
        /// </summary>
        static readonly Vector2[] SubPixelJitter = { Vector2.zero, new Vector2(0.37f, 0.21f), new Vector2(-0.29f, 0.41f) };

        public static List<string> CheckButtons(string state, Transform openPanel = null)
        {
            var lines = new List<string>();
            var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
            var raycaster = canvas != null ? canvas.GetComponent<GraphicRaycaster>() : null;
            if (canvas == null || raycaster == null || canvas.worldCamera == null || EventSystem.current == null)
            {
                lines.Add("FAIL E3c（" + state + "）UI 不可用：Canvas / GraphicRaycaster / worldCamera / EventSystem 缺失");
                return lines;
            }

            var plane = new Plane(canvas.transform.forward, canvas.transform.position);
            int total = 0, passed = 0;
            foreach (var button in canvas.GetComponentsInChildren<Button>(false).Where(b => b.isActiveAndEnabled && b.interactable && ShownByGroups(b)))
            {
                // 取 5 个点：中心附近 1 个、四个象限各 1 个，全部命中这个按钮才算通过。
                // 每个点最多试 3 次，后两次偏移不到半个像素：Unity 的 RectangleContainsScreenPoint 在极个别坐标上
                // 会因为浮点误差返回 false（2026-10-01 在任务 4 里实测：一个按钮上 9409 个取样点里有 1 个，
                // 偏 0.001 像素就恢复正常）。真正的遮挡物不可能只有半个像素大，所以这样不会漏掉遮挡。
                var rect = (RectTransform)button.transform;
                var samples = new[] { new Vector2(0.03f, 0.03f), new Vector2(-0.25f, -0.25f), new Vector2(-0.25f, 0.25f), new Vector2(0.25f, -0.25f), new Vector2(0.25f, 0.25f) };
                bool ok = true;
                string hit = "";
                GameObject top = null;
                foreach (var sample in samples)
                {
                    var local = rect.rect.center + Vector2.Scale(sample, rect.rect.size);
                    Vector2 screen = canvas.worldCamera.WorldToScreenPoint(plane.ClosestPointOnPlane(rect.TransformPoint(local)));
                    var pointer = new PointerEventData(EventSystem.current);
                    var hits = new List<RaycastResult>();
                    GameObject sampleTop = null, handler = null;
                    foreach (var jitter in SubPixelJitter)
                    {
                        pointer.position = screen + jitter;
                        hits.Clear();
                        raycaster.Raycast(pointer, hits);
                        sampleTop = hits.Count > 0 ? hits[0].gameObject : null;
                        handler = sampleTop != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(sampleTop) : null;
                        if (handler == button.gameObject) break;
                    }
                    if (handler == button.gameObject) continue;
                    if (ok)
                    {
                        // 记下第一个失败点的现场数据。
                        top = sampleTop;
                        var graphic = button.targetGraphic;
                        hit = "取样点=" + sample + " 命中=" + (sampleTop != null ? sampleTop.name : "无") + " 点击处理=" + (handler != null ? handler.name : "无")
                            + " 命中列表=[" + string.Join(",", hits.Take(4).Select(h => h.gameObject.name + "#" + h.depth)) + "]"
                            + " 按钮缩放=" + button.transform.lossyScale.x.ToString("0.00000") + " 屏幕点=" + pointer.position.ToString("0.0")
                            + (graphic != null ? " depth=" + graphic.depth + " ray=" + graphic.raycastTarget : " 无 targetGraphic");
                    }
                    ok = false;
                }
                if (!ok && openPanel != null && !button.transform.IsChildOf(openPanel) && top != null && top.transform.IsChildOf(openPanel))
                {
                    lines.Add("INFO E3c（" + state + "）" + button.name + " 被打开的面板挡住：" + hit);
                    continue;
                }
                total++;
                if (ok) passed++;
                lines.Add(TourLandmarkRules.Line(ok, "E3c（" + state + "）" + button.name, new[] { hit }));
            }
            lines.Add(TourLandmarkRules.Line(passed == total, "E3c（" + state + "）UI clickable " + passed + "/" + total));
            lines.Add(CheckButtonGaps(canvas, state));
            return lines;
        }

        /// <summary>
        /// 叮东对话问答（2026-10-25）：按钮所在的 CanvasGroup 是不是让它看得见、点得到（透明度 &gt; 0.01 且挡射线）。
        /// 收起的菜单（BottomNav 透明、射线穿过）、对话中隐藏的状态条里的按钮不算「当前显示的按钮」。
        /// </summary>
        internal static bool ShownByGroups(Component c)
        {
            for (var t = c.transform; t != null; t = t.parent)
            {
                var group = t.GetComponent<CanvasGroup>();
                if (group == null || !group.enabled) continue;
                if (group.alpha <= 0.01f || !group.blocksRaycasts) return false;
                if (group.ignoreParentGroups) break;
            }
            return true;
        }

        /// <summary>路线第 2.6 节：相邻按钮间距 ≥ 16。对当前显示的所有按钮两两比较（含禁用态的按钮）。</summary>
        static string CheckButtonGaps(Canvas canvas, string state)
        {
            const float MinGap = 16f;
            var buttons = canvas.GetComponentsInChildren<Button>(false).Where(b => b.isActiveAndEnabled && ShownByGroups(b)).ToList();
            var rects = new List<Rect>();
            var corners = new Vector3[4];
            foreach (var button in buttons)
            {
                ((RectTransform)button.transform).GetWorldCorners(corners);
                Vector2 min = canvas.transform.InverseTransformPoint(corners[0]);
                Vector2 max = canvas.transform.InverseTransformPoint(corners[2]);
                rects.Add(Rect.MinMaxRect(min.x, min.y, max.x, max.y));
            }
            var problems = new List<string>();
            for (int i = 0; i < rects.Count; i++)
                for (int j = i + 1; j < rects.Count; j++)
                {
                    float dx = Mathf.Max(rects[j].xMin - rects[i].xMax, rects[i].xMin - rects[j].xMax);
                    float dy = Mathf.Max(rects[j].yMin - rects[i].yMax, rects[i].yMin - rects[j].yMax);
                    float gap = Mathf.Max(dx, dy);
                    if (gap < MinGap - 0.1f) problems.Add(buttons[i].name + " / " + buttons[j].name + "=" + gap.ToString("0.#"));
                }
            return TourLandmarkRules.Line(problems.Count == 0, "E3c（" + state + "）按钮间距 ≥ " + MinGap + "（" + buttons.Count + " 个按钮）", problems);
        }

        static string Perf(string state)
        {
            // skinned 沿用任务 1 的口径（含未启用对象上的组件），activeSkinned 是当前真正在渲染的蒙皮网格。
            // 任务 7 加：skinnedObjects 是激活物体上的蒙皮网格（不管渲染器开关，Animator 照样要驱动它们），
            // animators 是激活且启用的 Animator 数（数字人副本的常驻开销）。
            var skinned = UnityEngine.Object.FindObjectsOfType<SkinnedMeshRenderer>(true);
            return "PASS E3d performance（" + state + "）batches=" + UnityStats.batches + " setPassCalls=" + UnityStats.setPassCalls
                + " triangles=" + UnityStats.triangles + " skinned=" + skinned.Count(s => s.enabled)
                + " activeSkinned=" + skinned.Count(s => s.enabled && s.gameObject.activeInHierarchy)
                + " skinnedObjects=" + skinned.Count(s => s.gameObject.activeInHierarchy)
                + " animators=" + UnityEngine.Object.FindObjectsOfType<Animator>().Count(a => a.isActiveAndEnabled)
                + " visibleTextureMB=" + VisibleTextureMemoryMB().ToString("0.0");
        }

        /// <summary>当前正在显示的渲染器和 UI 图形所引用的贴图占用的内存（编辑器口径，只用于任务之间相互比较）。</summary>
        static float VisibleTextureMemoryMB()
        {
            var textures = new HashSet<Texture>();
            foreach (var renderer in UnityEngine.Object.FindObjectsOfType<Renderer>())
            {
                if (!renderer.enabled) continue;
                foreach (var material in renderer.sharedMaterials) AddTextures(material, textures);
            }
            foreach (var graphic in UnityEngine.Object.FindObjectsOfType<Graphic>())
            {
                if (!graphic.enabled) continue;
                if (graphic.mainTexture != null) textures.Add(graphic.mainTexture);
                // TMP 的字体图集在材质上，mainTexture 里拿不到。
                AddTextures(graphic.materialForRendering, textures);
            }
            long bytes = 0;
            foreach (var texture in textures) bytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(texture);
            return bytes / 1048576f;
        }

        static void AddTextures(Material material, HashSet<Texture> textures)
        {
            if (material == null) return;
            foreach (int id in material.GetTexturePropertyNameIDs())
            {
                var texture = material.GetTexture(id);
                if (texture != null) textures.Add(texture);
            }
        }

        static void Finish()
        {
            Application.logMessageReceivedThreaded -= OnLog;
            EditorApplication.update -= Tick;
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            SessionState.EraseBool(PendingKey);
            SessionState.EraseInt(PhaseKey);
            SessionState.EraseString(SavedReportKey);
            SessionState.EraseString(ShotDirKey);
            routine = null;
            waiting = null;
            currentShotDir = null;
            restartRequested = false;
            TourProgress.SuppressPopups = false;
            SRTP.Tour.DingdongInteraction.SuppressForTests = false;

            int checks = Report.Count(l => l.StartsWith("PASS ") || l.StartsWith("FAIL "));
            int failed = Report.Count(l => l.StartsWith("FAIL "));
            Report.Add(failed == 0 ? "RESULT PASS checks=" + checks : "RESULT FAIL failed=" + failed + "/" + checks);
            Directory.CreateDirectory("Logs");
            File.WriteAllLines(ReportPath, Report, new UTF8Encoding(false));
            Debug.Log("[TourRegression] " + Report[Report.Count - 1] + " -> " + ReportPath);
            if (EditorApplication.isPlaying)
            {
                EditorApplication.playModeStateChanged += OnFinishedStateChanged;
                EditorApplication.ExitPlaymode();
            }
            else RestoreUserState();
        }
    }

    /// <summary>
    /// E4 截图：用 ARCamera 的视角渲染成 PNG（视场角临时设为 90°、灰色背景，截完恢复）。
    /// 只在 Play Mode 下工作。在 Edit Mode 下模拟识别会移动并缩放场景里的 ImageTarget，所以这里不提供。
    /// </summary>
    public static class TourScreenshot
    {
        public const string Root = "D:/SRTP_pico/DevScreenshots";

        [MenuItem("SRTP/编辑器回归/截图")]
        [MenuItem("SRTP/EditorRegression/Screenshot")]
        public static void CaptureMenu()
        {
            if (!EditorApplication.isPlaying)
            {
                Debug.Log("[TourScreenshot] 只能在 Play Mode 下截图：先进入 Play Mode，用「SRTP/识别模拟器」设置识别状态，再点本菜单。");
                return;
            }
            Capture(SessionDir("手动"), "当前画面");
        }

        public static string SessionDir(string taskFolder)
        {
            return Root + "/" + taskFolder + "/" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
        }

        public static string Capture(string dir, string name, float fieldOfView = 90f, int width = 1920, int height = 1080)
        {
            if (!Application.isPlaying) throw new InvalidOperationException("TourScreenshot 只能在 Play Mode 下使用");
            var camera = Camera.main;
            if (camera == null) throw new InvalidOperationException("找不到 MainCamera（ARCamera）");

            Directory.CreateDirectory(dir);
            string path = dir + "/" + name + ".png";
            float fovBefore = camera.fieldOfView;
            var flagsBefore = camera.clearFlags;
            var colorBefore = camera.backgroundColor;
            var targetBefore = camera.targetTexture;
            var activeBefore = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Texture2D texture = null;
            try
            {
                camera.fieldOfView = fieldOfView;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.gray;
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                texture = new Texture2D(width, height, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                // 先解除引用再释放，否则 Unity 会报 "Releasing render texture that is set as Camera.targetTexture"。
                camera.targetTexture = targetBefore;
                RenderTexture.active = activeBefore;
                camera.fieldOfView = fovBefore;
                camera.clearFlags = flagsBefore;
                camera.backgroundColor = colorBefore;
                RenderTexture.ReleaseTemporary(target);
                if (texture != null) UnityEngine.Object.Destroy(texture);
            }
            return path;
        }
    }
}
#endif
