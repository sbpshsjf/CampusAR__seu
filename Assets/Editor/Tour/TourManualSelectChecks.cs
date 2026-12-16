#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SRTP.Tour.Dev;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Vuforia;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 地标手动选择（2026-10-15）的回归检查。头显上不再用相机识别地标：用户在选择卡上点地标照片，
    /// LandmarkSelector 把该地标的代表目标（door8、qian11、hall11、mei11）摆到相机正前方 0.5 m、宽 0.283 m，
    /// 再像识别成功一样设为 TRACKED，原有的识别链路照常响应；清除时设为 NO_POSE。
    /// </summary>
    static class TourManualSelectChecks
    {
        const float Distance = 0.5f, Width = 0.283f;
        static readonly string[] Ids = { "seu_door_01", "seu_qian_01", "seu_dlt_01", "seu_mei_01" };
        static readonly string[] Anchors = { "door8", "qian11", "hall11", "mei11" };
        static readonly string[] Names = { "四牌楼大门", "前工院", "大礼堂", "梅庵" };
        const string PickerTitle = "选择你所在的地标";
        // 计划「设计」第 6 条的文案（用户 2026-10-15 确认用默认值）。
        const string SearchingText = "请在下方选择地标";
        const string SwitchLabel = "切换地标";
        const string NeedLocation = "请先选择地标";
        static readonly string[] OnboardingPage2 = { "选择地标", "在画面下方点一下地标照片，也可以看向建筑稍停自动识别", "选中后会出现金色框，并有提示音" }; // 地标识别回归（2026-10-22，用户选定）
        static readonly string[] OldWords = { "对准地标", "对准一个地标", "寻找地标" };

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("手动选择 选中、换选、清除", RunSelect);
            TourEditorRegression.RegisterRoutine("手动选择 停满 5 s 才集章", RunVisit);
            TourEditorRegression.RegisterRoutine("手动选择 选择卡", RunPicker);
            TourEditorRegression.RegisterRoutine("手动选择 切换地标", RunSwitch);
            TourEditorRegression.RegisterRoutine("手动选择 头显不再启动识别", RunStatic);
        }

        /// <summary>
        /// Edit Mode 也能跑的静态检查（run.py --static）：头显上不再启动识别。
        /// PicoRuntimeBridge 不再启动原生 Vuforia、相机采集和目标驱动，透视和手柄射线还在。
        /// </summary>
        static List<string> StaticChecks()
        {
            const string path = "Assets/Script/PicoRuntimeBridge.cs";
            var problems = new List<string>();
            string source = File.Exists(path) ? File.ReadAllText(path) : "";
            if (source.Length == 0) problems.Add("读不到 " + path);
            foreach (var word in new[] { "StartNative(", "StartCapture(", "PicoNativeTargetDriver", "CopyVuforiaDatabase" })
                if (source.Contains(word)) problems.Add("还有 " + word);
            foreach (var word in new[] { "EnableVideoSeeThrough", "new HandRay(" })
                if (source.Length > 0 && !source.Contains(word)) problems.Add("没有 " + word);
            return new List<string> { Line(problems.Count == 0, "PicoRuntimeBridge 不再启动原生 Vuforia、相机采集和目标驱动；透视和手柄射线还在", problems) };
        }

        static IEnumerator RunStatic(List<string> report)
        {
            report.AddRange(StaticChecks());
            yield break;
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "手动选择 " + title, problems);
        }

        /// <summary>每个例程开头：所有目标 NO_POSE，清除选择和反馈冷却（之后等 2 帧）。</summary>
        static void Reset(LandmarkSelector selector)
        {
            foreach (var o in TourTargetSimulator.EnabledObservers()) TourTargetSimulator.SetStatus(o, Status.NO_POSE, Distance, Width);
            selector.Clear();
            TargetFoundFeedback.ResetCooldowns();
        }

        static IEnumerator RunSelect(List<string> report)
        {
            var selector = LandmarkSelector.Instance;
            var context = AppContext.I;
            var presenter = AvatarPresenter.Instance;
            var narration = NarrationManager.Instance;
            var progress = TourProgress.Instance;
            var cam = Camera.main;
            var observers = TourTargetSimulator.EnabledObservers();
            Func<string, ObserverBehaviour> find = n => observers.FirstOrDefault(o => o.TargetName == n);
            var door = find("door8");
            var hall = find("hall11");
            if (selector == null || context == null || presenter == null || narration == null || progress == null || cam == null || door == null || hall == null)
            {
                report.Add(Line(false, "选中、换选、清除", new[] { "缺少 LandmarkSelector / AppContext / AvatarPresenter / NarrationManager / TourProgress / 主相机 / door8 / hall11" }));
                yield break;
            }

            // 选中会累计识别时间、播讲解（5 s / 10 s 会点亮地标）：先保存进度，结束时原样还原（D1 的做法）。
            bool suppressed = TourProgress.SuppressPopups;
            TourProgress.SuppressPopups = true;
            Reset(selector);
            yield return TourEditorRegression.Frames(2);
            string snapshot = JsonUtility.ToJson(progress.Data);
            int setLogs = 0; // 设置地点的次数（每次都会让数字人打招呼）
            Application.LogCallback countSets = (message, stack, type) =>
            {
                if (message != null && message.StartsWith("[AppContext] Set Current Location", StringComparison.Ordinal)) setLogs++;
            };
            Application.logMessageReceived += countSets;
            try
            {
                // 1. 选中四牌楼大门：代表目标 door8 摆到眼前并 TRACKED。
                var problems = new List<string>();
                int sound0 = TargetFoundFeedback.SoundCount;
                Vector3 expected = cam.transform.position + cam.transform.forward * Distance;
                if (!selector.Select("seu_door_01")) problems.Add("Select(seu_door_01) 返回 false");
                if (context.CurrentLocationId != "seu_door_01") problems.Add("地点是「" + context.CurrentLocationId + "」，应为 seu_door_01");
                if (OwnerName(context) != "door8") problems.Add("地点归属是 " + OwnerName(context) + "，应为 door8");
                if (door.TargetStatus.Status != Status.TRACKED) problems.Add("door8 状态 " + door.TargetStatus.Status + "，应为 TRACKED");
                float offset = Vector3.Distance(door.transform.position, expected);
                if (offset >= 0.01f) problems.Add("door8 离相机正前方 0.5 m 处 " + offset.ToString("0.000") + " m");
                var image = door as ImageTargetBehaviour;
                float width = image != null ? door.transform.localScale.x * image.GetSize().x : -1f;
                if (Mathf.Abs(width - Width) >= 0.001f) problems.Add("door8 宽 " + width.ToString("0.0000") + " m，应为 0.283 m");
                report.Add(Line(problems.Count == 0, "选中四牌楼大门：地点 seu_door_01，代表目标 door8 TRACKED，摆在相机正前方 0.5 m、宽 0.283 m", problems));

                // 2. 与识别到 door8 时一样：讲解、数字人、标题牌、提示音。
                yield return TourEditorRegression.Seconds(0.4);
                problems = new List<string>();
                if (narration.currentLandmarkName != "四牌楼大门") problems.Add("讲解地标是「" + narration.currentLandmarkName + "」");
                if (presenter.Current != door) problems.Add("数字人在 " + Name(presenter.Current));
                var card = door.GetComponentInChildren<LandmarkTitleCard>(true);
                if (card == null || !card.Visible) problems.Add("door8 的标题牌" + (card == null ? "不存在" : "没有显示"));
                if (TargetFoundFeedback.SoundCount != sound0 + 1) problems.Add("提示音 " + (TargetFoundFeedback.SoundCount - sound0) + " 次，应为 1 次");
                report.Add(Line(problems.Count == 0, "选中后与识别到目标时一样：讲解是四牌楼大门，数字人和标题牌在 door8，提示音一次", problems));

                // 3. 连点同一张照片：什么都不做（不重复提示音、反馈和打招呼）。
                problems = new List<string>();
                int sound1 = TargetFoundFeedback.SoundCount, play1 = TargetFoundFeedback.PlayCount, sets1 = setLogs;
                bool again1 = selector.Select("seu_door_01");
                yield return TourEditorRegression.Frames(1);
                bool again2 = selector.Select("seu_door_01");
                yield return TourEditorRegression.Frames(2);
                if (!again1 || !again2) problems.Add("再选同一个地标返回 false");
                if (TargetFoundFeedback.SoundCount != sound1 || TargetFoundFeedback.PlayCount != play1)
                    problems.Add("提示音 +" + (TargetFoundFeedback.SoundCount - sound1) + "、反馈 +" + (TargetFoundFeedback.PlayCount - play1) + "，应都不变");
                if (setLogs != sets1) problems.Add("又设置了 " + (setLogs - sets1) + " 次地点（数字人会再打招呼）");
                if (OwnerName(context) != "door8" || context.CurrentLocationId != "seu_door_01") problems.Add("归属变成 " + OwnerName(context) + " / " + context.CurrentLocationId);
                report.Add(Line(problems.Count == 0, "连点同一张照片两次：提示音、反馈、打招呼都不重复，归属不变", problems));

                // 4. 选中后一直不动：地点不会像识别丢失那样被清空。
                yield return TourEditorRegression.Seconds(4);
                problems = new List<string>();
                if (context.CurrentLocationId != "seu_door_01") problems.Add("4 s 后地点是「" + context.CurrentLocationId + "」");
                if (door.TargetStatus.Status != Status.TRACKED) problems.Add("4 s 后 door8 状态 " + door.TargetStatus.Status);
                report.Add(Line(problems.Count == 0, "选中 4 s 后地点仍是四牌楼大门，door8 仍 TRACKED", problems));

                // 5. 讲解播放中换选大礼堂：旧讲解停止，只有 hall11 TRACKED。
                problems = new List<string>();
                NarrationPlayback.PlayOrResume();
                yield return TourEditorRegression.Frames(2);
                if (NarrationPlayback.State != NarrationState.Playing) problems.Add("四牌楼大门的讲解没有开始播放：" + NarrationPlayback.State);
                bool switched = selector.Select("seu_dlt_01");
                yield return TourEditorRegression.Seconds(0.4);
                if (!switched) problems.Add("Select(seu_dlt_01) 返回 false");
                if (context.CurrentLocationId != "seu_dlt_01") problems.Add("地点是「" + context.CurrentLocationId + "」");
                if (hall.TargetStatus.Status != Status.TRACKED) problems.Add("hall11 状态 " + hall.TargetStatus.Status);
                if (door.TargetStatus.Status != Status.NO_POSE) problems.Add("door8 状态 " + door.TargetStatus.Status);
                var tracked = observers.Where(o => o != null && o.TargetStatus.Status == Status.TRACKED).Select(o => o.TargetName).ToList();
                if (tracked.Count != 1) problems.Add("TRACKED 的目标 " + tracked.Count + " 个：" + string.Join("、", tracked.ToArray()));
                if (narration.currentLandmarkName != "大礼堂") problems.Add("讲解地标是「" + narration.currentLandmarkName + "」");
                var hallBinder = hall.GetComponent<VuforiaTargetNarrationBinder>();
                var hallClip = hallBinder != null && hallBinder.data != null ? hallBinder.data.narrationClip : null;
                if (NarrationPlayback.State == NarrationState.Playing && narration.currentClip != hallClip)
                    problems.Add("还在播 " + (narration.currentClip != null ? narration.currentClip.name : "null"));
                var source = narration.audioSource;
                if (source != null && source.isPlaying && source.clip != hallClip)
                    problems.Add("声源还在播 " + (source.clip != null ? source.clip.name : "null"));
                report.Add(Line(problems.Count == 0, "讲解播放中换选大礼堂：地点 seu_dlt_01，只有 hall11 TRACKED（door8 NO_POSE），四牌楼大门的讲解停止", problems));

                // 6. 清除：地点清空，hall11 NO_POSE，讲解停止。
                selector.Clear();
                yield return TourEditorRegression.Frames(2);
                problems = new List<string>();
                if (context.CurrentLocationId != "") problems.Add("地点是「" + context.CurrentLocationId + "」");
                if (hall.TargetStatus.Status != Status.NO_POSE) problems.Add("hall11 状态 " + hall.TargetStatus.Status);
                if (NarrationPlayback.State == NarrationState.Playing) problems.Add("讲解还在播放");
                if (selector.SelectedLocationId != "") problems.Add("SelectedLocationId 是「" + selector.SelectedLocationId + "」");
                if (selector.CurrentAnchor != null) problems.Add("CurrentAnchor 是 " + selector.CurrentAnchor.TargetName);
                report.Add(Line(problems.Count == 0, "清除：地点为空、hall11 NO_POSE、讲解停止，选择器回到未选择", problems));

                // 7. 不存在的地标：返回 false，不改状态。
                problems = new List<string>();
                if (selector.Select("no_such_place")) problems.Add("Select(no_such_place) 返回 true");
                yield return TourEditorRegression.Frames(1);
                if (context.CurrentLocationId != "") problems.Add("地点变成「" + context.CurrentLocationId + "」");
                report.Add(Line(problems.Count == 0, "选择不存在的地标返回 false，地点仍为空", problems));

                // 8. 代表目标：路线配置里缩略图同名的目标。
                problems = new List<string>();
                for (int i = 0; i < Ids.Length; i++)
                {
                    var anchor = selector.AnchorOf(Ids[i]);
                    if (anchor == null || anchor.TargetName != Anchors[i]) problems.Add(Ids[i] + " → " + Name(anchor) + "，应为 " + Anchors[i]);
                }
                report.Add(Line(problems.Count == 0, "4 个地标的代表目标依次是 door8、qian11、hall11、mei11", problems));
            }
            finally
            {
                Application.logMessageReceived -= countSets;
                selector.Clear();
                File.WriteAllText(TourProgress.FilePath, snapshot);
                progress.Load();
                TourProgress.SuppressPopups = suppressed;
                TargetFoundFeedback.ResetCooldowns();
            }
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(JsonUtility.ToJson(progress.Data) == snapshot && TourProgress.SuppressPopups == suppressed, "选中、换选、清除检查结束后还原游览进度"));
        }

        static IEnumerator RunVisit(List<string> report)
        {
            var selector = LandmarkSelector.Instance;
            var progress = TourProgress.Instance;
            if (selector == null || progress == null)
            {
                report.Add(Line(false, "停满 5 s 才集章", new[] { "缺少 LandmarkSelector / TourProgress" }));
                yield break;
            }
            bool suppressed = TourProgress.SuppressPopups;
            Reset(selector);
            yield return TourEditorRegression.Frames(2);
            // 存档保存与还原同 TourRagflowChecks.Run。
            string snapshot = JsonUtility.ToJson(progress.Data);
            TourProgress.SuppressPopups = true;
            progress.ResetProgress();
            try
            {
                var problems = new List<string>();
                selector.Select("seu_mei_01");
                yield return TourEditorRegression.Seconds(2.5);
                selector.Clear();
                yield return TourEditorRegression.Frames(2);
                var mei = progress.Get("seu_mei_01");
                if (mei == null) problems.Add("进度里没有 seu_mei_01");
                else if (mei.visited) problems.Add("选中 2.5 s 就清除，却已集章（识别累计 " + mei.trackedSeconds.ToString("0.0") + " s）");
                selector.Select("seu_mei_01");
                yield return TourEditorRegression.Seconds(5.5);
                mei = progress.Get("seu_mei_01");
                if (mei != null && !mei.visited) problems.Add("再选中停 5.5 s 仍未集章（识别累计 " + mei.trackedSeconds.ToString("0.0") + " s）");
                report.Add(Line(problems.Count == 0, "梅庵选中 2.5 s 就清除不集章；再选中停满 5 s 集章", problems));
            }
            finally
            {
                selector.Clear();
                File.WriteAllText(TourProgress.FilePath, snapshot);
                progress.Load();
                TourProgress.SuppressPopups = suppressed;
                TargetFoundFeedback.ResetCooldowns();
            }
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(JsonUtility.ToJson(progress.Data) == snapshot && TourProgress.SuppressPopups == suppressed, "停满 5 s 才集章检查结束后还原游览进度"));
        }

        static IEnumerator RunPicker(List<string> report)
        {
            var selector = LandmarkSelector.Instance;
            var context = AppContext.I;
            var manager = PanelManager.Instance;
            var progress = TourProgress.Instance;
            var hint = UnityEngine.Object.FindObjectOfType<SearchHint>(true);
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ApplyTourTheme.ThemePath);
            if (selector == null || context == null || manager == null || progress == null || progress.route == null || hint == null || theme == null)
            {
                report.Add(Line(false, "选择卡", new[] { "缺少 LandmarkSelector / AppContext / PanelManager / TourProgress（或路线）/ SearchHint / 主题" }));
                yield break;
            }
            var route = progress.route;
            bool suppressed = TourProgress.SuppressPopups;
            Reset(selector);
            manager.CloseCurrent();
            yield return TourEditorRegression.Frames(2);
            string snapshot = JsonUtility.ToJson(progress.Data);
            TourProgress.SuppressPopups = false; // 选择卡在压下弹窗时不出现
            try
            {
                // 1. 没有地标时立即出现：4 格按钮，名字、代表目标、标题。
                var problems = new List<string>();
                double start = EditorApplication.timeSinceStartup;
                while (!hint.IsShowing && EditorApplication.timeSinceStartup - start < 0.5) yield return TourEditorRegression.Frames(1);
                if (!hint.IsShowing) problems.Add("没有地标、没有面板时 0.5 s 内没有出现");
                var buttons = hint.pickButtons ?? new Button[0];
                if (buttons.Length != Names.Length) problems.Add("按钮 " + buttons.Length + " 个，应为 4 个");
                for (int i = 0; i < buttons.Length && i < Names.Length; i++)
                {
                    var label = buttons[i] != null ? buttons[i].GetComponentInChildren<TMP_Text>(true) : null;
                    if (label == null || label.text != Names[i]) problems.Add("第 " + (i + 1) + " 格按钮文字「" + (label != null ? label.text : "无") + "」，应为 " + Names[i]);
                }
                var targets = hint.CurrentTargets ?? new string[0];
                if (!targets.SequenceEqual(Anchors)) problems.Add("代表目标 " + string.Join("、", targets) + "，应为 " + string.Join("、", Anchors));
                var titleTransform = hint.card != null ? hint.card.transform.Find("Title") : null;
                var title = titleTransform != null ? titleTransform.GetComponent<TMP_Text>() : null;
                if (title == null || title.text != PickerTitle) problems.Add("标题「" + (title != null ? title.text : "无") + "」，应为「" + PickerTitle + "」");
                report.Add(Line(problems.Count == 0, "没有地标时立即出现选择卡：4 格按钮依次是 " + string.Join("、", Names) + "，固定显示 " + string.Join("、", Anchors) + "，标题「" + PickerTitle + "」", problems));
                yield return TourEditorRegression.Seconds(hint.fadeSeconds + 0.2); // 等淡入结束再截图、测射线
                TourEditorRegression.PanelShot("89_选择地标");
                report.AddRange(TourEditorRegression.CheckButtons("选择卡"));

                // 2. 点第 2 格：选中前工院，选择卡随即隐藏。
                problems = new List<string>();
                if (buttons.Length > 1 && buttons[1] != null) buttons[1].onClick.Invoke();
                yield return TourEditorRegression.Frames(2);
                if (context.CurrentLocationId != "seu_qian_01") problems.Add("地点是「" + context.CurrentLocationId + "」");
                if (Name(selector.CurrentAnchor) != "qian11") problems.Add("代表目标是 " + Name(selector.CurrentAnchor));
                if (hint.IsShowing) problems.Add("2 帧后选择卡还在");
                report.Add(Line(problems.Count == 0, "点第 2 格：地点 seu_qian_01、代表目标 qian11，选择卡 2 帧内隐藏", problems));

                // 3. 有地标时不出现；清除后重新出现。
                problems = new List<string>();
                yield return TourEditorRegression.Seconds(1);
                if (hint.IsShowing) problems.Add("有地标时 1 s 后出现了");
                selector.Clear();
                start = EditorApplication.timeSinceStartup;
                while (!hint.IsShowing && EditorApplication.timeSinceStartup - start < 0.5) yield return TourEditorRegression.Frames(1);
                if (!hint.IsShowing) problems.Add("清除后 0.5 s 内没有重新出现");
                report.Add(Line(problems.Count == 0, "有地标时等 1 s 也不出现；清除后 0.5 s 内重新出现", problems));

                // 4. 面板（新手引导也是面板）打开时不出现，关掉后重新出现。
                problems = new List<string>();
                if (!manager.Open(PanelManager.HelpId)) problems.Add("新手引导打不开");
                yield return TourEditorRegression.Frames(2);
                if (hint.IsShowing) problems.Add("新手引导打开时选择卡还在");
                manager.CloseCurrent();
                start = EditorApplication.timeSinceStartup;
                while (!hint.IsShowing && EditorApplication.timeSinceStartup - start < 0.5) yield return TourEditorRegression.Frames(1);
                if (!hint.IsShowing) problems.Add("关掉新手引导后 0.5 s 内没有重新出现");
                report.Add(Line(problems.Count == 0, "新手引导打开时 2 帧内隐藏，关掉后 0.5 s 内重新出现", problems));

                // 5. 按钮规格和接线。
                problems = new List<string>();
                for (int i = 0; i < buttons.Length && i < route.Count; i++)
                {
                    var button = buttons[i];
                    if (button == null) { problems.Add("第 " + (i + 1) + " 格没有按钮"); continue; }
                    float height = ((RectTransform)button.transform).rect.height;
                    if (height < theme.minButtonHeight - 0.01f) problems.Add(button.name + " 高 " + height.ToString("0.#"));
                    var labels = button.GetComponentsInChildren<TMP_Text>(true);
                    if (labels.Length == 0) problems.Add(button.name + " 没有文字");
                    foreach (var label in labels)
                        if (label.fontSize < 32f - 0.01f) problems.Add(button.name + " 文字 " + label.fontSize.ToString("0.#") + " 号");
                    var feedback = button.GetComponent<UIFeedback>();
                    if (feedback == null || !feedback.enabled) problems.Add(button.name + " 没有启用的 UIFeedback");
                    string id = route.stops[i].locationId;
                    var calls = new SerializedObject(button).FindProperty("m_OnClick.m_PersistentCalls.m_Calls");
                    int count = button.onClick.GetPersistentEventCount();
                    var call = calls != null && calls.arraySize == 1 ? calls.GetArrayElementAtIndex(0) : null;
                    string argument = call != null ? call.FindPropertyRelative("m_Arguments.m_StringArgument").stringValue : null;
                    bool wired = count == 1 && button.onClick.GetPersistentTarget(0) == selector && button.onClick.GetPersistentMethodName(0) == "SelectById"
                        && call != null && call.FindPropertyRelative("m_Mode").intValue == (int)UnityEngine.Events.PersistentListenerMode.String && argument == id;
                    if (!wired) problems.Add(button.name + " 点击接线：" + count + " 个，" + (count > 0 ? button.onClick.GetPersistentMethodName(0) + "(" + argument + ")" : "无") + "，应为 LandmarkSelector.SelectById(" + id + ")");
                }
                report.Add(Line(problems.Count == 0, "4 格按钮高 ≥ " + theme.minButtonHeight + "、文字 ≥ 32 号、有启用的 UIFeedback，点击接到 LandmarkSelector.SelectById（参数为该地标）", problems));
            }
            finally
            {
                selector.Clear();
                manager.CloseCurrent();
                File.WriteAllText(TourProgress.FilePath, snapshot);
                progress.Load();
                TourProgress.SuppressPopups = suppressed;
                TargetFoundFeedback.ResetCooldowns();
            }
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(JsonUtility.ToJson(progress.Data) == snapshot && TourProgress.SuppressPopups == suppressed, "选择卡检查结束后还原游览进度和弹窗开关"));
        }

        static IEnumerator RunSwitch(List<string> report)
        {
            var selector = LandmarkSelector.Instance;
            var context = AppContext.I;
            var manager = PanelManager.Instance;
            var progress = TourProgress.Instance;
            var hint = UnityEngine.Object.FindObjectOfType<SearchHint>(true);
            var bar = UnityEngine.Object.FindObjectOfType<TourStatusBar>(true);
            var onboarding = UnityEngine.Object.FindObjectOfType<OnboardingPanel>(true);
            var detail = UnityEngine.Object.FindObjectOfType<LandmarkDetailPanel>(true);
            var door = TourTargetSimulator.EnabledObservers().FirstOrDefault(o => o.TargetName == "door8");
            var quizEntry = manager != null ? manager.entries.FirstOrDefault(e => e.id == PanelManager.QuizId) : null;
            var quizNav = quizEntry != null ? quizEntry.navButton : null;
            if (selector == null || context == null || manager == null || progress == null || hint == null || bar == null || onboarding == null || detail == null || door == null || quizNav == null)
            {
                report.Add(Line(false, "切换地标", new[] { "缺少 LandmarkSelector / AppContext / PanelManager / TourProgress / SearchHint / TourStatusBar / 新手引导 / 地标详情 / door8 / 「挑战」导航按钮" }));
                yield break;
            }
            bool suppressed = TourProgress.SuppressPopups;
            Reset(selector);
            manager.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.4); // 等面板关闭动画放完
            string snapshot = JsonUtility.ToJson(progress.Data);
            TourProgress.SuppressPopups = false; // 第 3 项要看选择卡重新出现
            try
            {
                // 1. 没有地标：状态条右边是提示文字，没有「切换地标」；「挑战」禁用；点「详情」提示先选择地标。
                var problems = new List<string>();
                bool textShown = bar.statusText != null && bar.statusText.gameObject.activeInHierarchy;
                bool buttonShown = bar.switchButton != null && bar.switchButton.gameObject.activeInHierarchy;
                if (!textShown || bar.statusText.text != SearchingText) problems.Add("状态文字「" + (bar.statusText != null ? bar.statusText.text : "无") + "」" + (textShown ? "" : "（隐藏）") + "，应显示「" + SearchingText + "」");
                if (buttonShown) problems.Add("没有地标时显示了「切换地标」按钮");
                if (quizNav.interactable) problems.Add("没有地标时「挑战」可以点");
                manager.OnNavClicked(PanelManager.DetailId);
                yield return TourEditorRegression.Frames(2);
                if (manager.CurrentId != "") problems.Add("没有地标时点「详情」打开了 " + manager.CurrentId);
                if (manager.CurrentHint != NeedLocation) problems.Add("点「详情」的提示「" + manager.CurrentHint + "」，应为「" + NeedLocation + "」");
                report.Add(Line(problems.Count == 0, "没有地标：状态条显示「" + SearchingText + "」、没有「切换地标」，「挑战」禁用，点「详情」提示「" + NeedLocation + "」", problems));

                // 2. 选中四牌楼大门：右边换成「切换地标」按钮，「挑战」可用。
                problems = new List<string>();
                selector.Select("seu_door_01");
                yield return TourEditorRegression.Seconds(0.4);
                textShown = bar.statusText != null && bar.statusText.gameObject.activeInHierarchy;
                buttonShown = bar.switchButton != null && bar.switchButton.gameObject.activeInHierarchy;
                var switchLabel = bar.switchButton != null ? bar.switchButton.GetComponentInChildren<TMP_Text>(true) : null;
                if (!buttonShown) problems.Add("没有显示「切换地标」按钮");
                else if (switchLabel == null || switchLabel.text != SwitchLabel) problems.Add("按钮文字「" + (switchLabel != null ? switchLabel.text : "无") + "」");
                if (textShown) problems.Add("有地标时状态文字还在：「" + bar.statusText.text + "」");
                bool quizAvailable = manager.IsAvailable(PanelManager.QuizId);
                if (quizNav.interactable != quizAvailable) problems.Add("「挑战」interactable=" + quizNav.interactable + "，IsAvailable=" + quizAvailable);
                if (!quizAvailable) problems.Add("四牌楼大门的「挑战」不可用");
                report.Add(Line(problems.Count == 0, "选中四牌楼大门：状态条显示「" + SwitchLabel + "」按钮、隐藏状态文字，「挑战」可用", problems));

                // 3. 点「切换地标」：地点清空，door8 NO_POSE，选择卡重新出现。
                problems = new List<string>();
                if (bar.switchButton != null) bar.switchButton.onClick.Invoke();
                yield return TourEditorRegression.Frames(1);
                if (context.CurrentLocationId != "") problems.Add("地点仍是「" + context.CurrentLocationId + "」");
                if (door.TargetStatus.Status != Status.NO_POSE) problems.Add("door8 状态 " + door.TargetStatus.Status);
                double start = EditorApplication.timeSinceStartup;
                while (!hint.IsShowing && EditorApplication.timeSinceStartup - start < 0.5) yield return TourEditorRegression.Frames(1);
                if (!hint.IsShowing) problems.Add("0.5 s 内选择卡没有出现");
                int calls = bar.switchButton != null ? bar.switchButton.onClick.GetPersistentEventCount() : 0;
                if (calls != 1 || bar.switchButton.onClick.GetPersistentTarget(0) != selector || bar.switchButton.onClick.GetPersistentMethodName(0) != "SwitchLandmark")
                    problems.Add("「切换地标」接线：" + calls + " 个" + (calls > 0 ? "，" + bar.switchButton.onClick.GetPersistentMethodName(0) : "") + "，应为 LandmarkSelector.SwitchLandmark");
                report.Add(Line(problems.Count == 0, "点「切换地标」：地点清空、door8 NO_POSE，选择卡 0.5 s 内出现（按钮接 LandmarkSelector.SwitchLandmark）", problems));

                // 3b. 讲解面板开着、讲解在播时点「切换地标」（默认设置下讲解只在讲解面板里播）：面板关闭、讲解停止、选择卡出现；
                //     接着点第 3 格（大礼堂）只有大礼堂的讲解。头显验收（v21b）时面板一直开着、选择卡不出现。
                problems = new List<string>();
                selector.Select("seu_door_01");
                yield return TourEditorRegression.Seconds(0.4);
                manager.Open(PanelManager.NarrationId);
                yield return TourEditorRegression.Seconds(0.6);
                if (manager.CurrentId != PanelManager.NarrationId || NarrationPlayback.State != NarrationState.Playing)
                    problems.Add("准备：面板「" + manager.CurrentId + "」、讲解 " + NarrationPlayback.State + "（应是讲解面板开着、在播）");
                if (bar.switchButton != null) bar.switchButton.onClick.Invoke();
                start = EditorApplication.timeSinceStartup;
                while ((!hint.IsShowing || manager.CurrentId != "") && EditorApplication.timeSinceStartup - start < 0.6) yield return TourEditorRegression.Frames(1);
                if (manager.CurrentId != "") problems.Add("点「切换地标」后面板「" + manager.CurrentId + "」还开着");
                if (NarrationPlayback.State == NarrationState.Playing) problems.Add("讲解还在播");
                if (context.CurrentLocationId != "") problems.Add("地点仍是「" + context.CurrentLocationId + "」");
                if (!hint.IsShowing) problems.Add("0.6 s 内选择卡没有出现");
                if (hint.pickButtons.Length > 2 && hint.pickButtons[2] != null) hint.pickButtons[2].onClick.Invoke();
                yield return TourEditorRegression.Seconds(0.4);
                var hallAnchor = selector.AnchorOf("seu_dlt_01");
                var hallBinder = hallAnchor != null ? hallAnchor.GetComponent<VuforiaTargetNarrationBinder>() : null;
                var hallClip = hallBinder != null && hallBinder.data != null ? hallBinder.data.narrationClip : null;
                var source = NarrationManager.Instance != null ? NarrationManager.Instance.audioSource : null;
                if (context.CurrentLocationId != "seu_dlt_01") problems.Add("再点第 3 格后地点是「" + context.CurrentLocationId + "」");
                if (source != null && source.isPlaying && source.clip != hallClip) problems.Add("声源还在播 " + (source.clip != null ? source.clip.name : "null"));
                report.Add(Line(problems.Count == 0, "讲解面板开着、讲解在播时点「切换地标」：面板关闭、讲解停止，选择卡 0.6 s 内出现；再点大礼堂只有大礼堂的讲解", problems));

                // 3c. 影像面板开着、视频在播时点「切换地标」：面板关闭、视频停止、选择卡出现。
                problems = new List<string>();
                string videoId = Ids.FirstOrDefault(id =>
                {
                    var anchor = selector.AnchorOf(id);
                    var binder = anchor != null ? anchor.GetComponent<VuforiaTargetNarrationBinder>() : null;
                    return binder != null && binder.data != null && binder.data.videoClip != null;
                });
                var media = UnityEngine.Object.FindObjectOfType<MediaPanel>(true);
                if (videoId == null || media == null) problems.Add(videoId == null ? "4 个代表目标都没有视频" : "没有 MediaPanel");
                else
                {
                    selector.Select(videoId);
                    yield return TourEditorRegression.Seconds(0.4);
                    manager.Open(PanelManager.MediaId);
                    start = EditorApplication.timeSinceStartup;
                    while ((media.Player == null || !media.Player.isPlaying) && EditorApplication.timeSinceStartup - start < 4.0) yield return TourEditorRegression.Frames(1);
                    if (manager.CurrentId != PanelManager.MediaId || media.Player == null || !media.Player.isPlaying)
                        problems.Add("准备：面板「" + manager.CurrentId + "」、视频" + (media.Player != null && media.Player.isPlaying ? "在播" : "没有播") + "（" + videoId + "）");
                    if (bar.switchButton != null) bar.switchButton.onClick.Invoke();
                    start = EditorApplication.timeSinceStartup;
                    while ((!hint.IsShowing || manager.CurrentId != "") && EditorApplication.timeSinceStartup - start < 0.6) yield return TourEditorRegression.Frames(1);
                    if (manager.CurrentId != "") problems.Add("点「切换地标」后面板「" + manager.CurrentId + "」还开着");
                    if (UnityEngine.Object.FindObjectsOfType<UnityEngine.Video.VideoPlayer>().Any(p => p.isPlaying)) problems.Add("视频还在播");
                    if (context.CurrentLocationId != "") problems.Add("地点仍是「" + context.CurrentLocationId + "」");
                    if (!hint.IsShowing) problems.Add("0.6 s 内选择卡没有出现");
                }
                report.Add(Line(problems.Count == 0, "影像面板开着、视频在播时点「切换地标」：面板关闭、视频停止，选择卡 0.6 s 内出现", problems));

                // 3d. 切换后马上再选同一个地标（例如误点了「切换地标」）：金色框和提示音照常出现。
                //     识别反馈的 10 s 冷却是给识别抖动用的；手动选择每次都是明确的操作，新手引导第 2 页也说选中后有金色框和提示音。
                problems = new List<string>();
                selector.Select("seu_door_01");
                yield return TourEditorRegression.Frames(2);
                int soundsBefore = TargetFoundFeedback.SoundCount, playsBefore = TargetFoundFeedback.PlayCount;
                if (bar.switchButton != null) bar.switchButton.onClick.Invoke();
                yield return TourEditorRegression.Frames(2);
                if (hint.pickButtons.Length > 0 && hint.pickButtons[0] != null) hint.pickButtons[0].onClick.Invoke();
                yield return TourEditorRegression.Frames(2);
                if (context.CurrentLocationId != "seu_door_01") problems.Add("再点第 1 格后地点是「" + context.CurrentLocationId + "」");
                if (TargetFoundFeedback.PlayCount != playsBefore + 1 || TargetFoundFeedback.SoundCount != soundsBefore + 1)
                    problems.Add("反馈 +" + (TargetFoundFeedback.PlayCount - playsBefore) + "、提示音 +" + (TargetFoundFeedback.SoundCount - soundsBefore) + "，应各 +1");
                report.Add(Line(problems.Count == 0, "「切换地标」后马上再选同一个地标：金色框和提示音照常出现（不受识别冷却影响）", problems));

                // 4. 新手引导第 2 页是新文案。
                problems = new List<string>();
                var designed = ApplyTourProgress.OnboardingPages.Length > 1 ? ApplyTourProgress.OnboardingPages[1] : new string[0];
                if (!designed.SequenceEqual(OnboardingPage2)) problems.Add("ApplyTourProgress.OnboardingPages[1] = " + string.Join(" / ", designed));
                var page = onboarding.pages != null && onboarding.pages.Length > 1 ? onboarding.pages[1] : null;
                if (page == null || page.title != OnboardingPage2[0] || page.line1 != OnboardingPage2[1] || page.line2 != OnboardingPage2[2])
                    problems.Add("场景里第 2 页 = " + (page != null ? page.title + " / " + page.line1 + " / " + page.line2 : "无"));
                report.Add(Line(problems.Count == 0, "新手引导第 2 页：" + string.Join(" / ", OnboardingPage2), problems));

                // 5. 界面上不再有识别时代的「对准地标」「寻找地标」（「把手柄射线对准按钮」「用手柄射线对准答案」说的是射线，不在其列）。
                problems = new List<string>();
                var texts = UnityEngine.Object.FindObjectsOfType<TMP_Text>(true).Select(t => new KeyValuePair<string, string>(TourLandmarkRules.PathOf(t.transform), t.text)).ToList();
                texts.Add(new KeyValuePair<string, string>("PanelManager.needLocationHint", manager.needLocationHint));
                texts.Add(new KeyValuePair<string, string>("LandmarkDetailPanel.emptyText", detail.emptyText));
                texts.Add(new KeyValuePair<string, string>("TourStatusBar.searchingText", bar.searchingText));
                foreach (var fixedText in QAPanelView.FixedTexts()) texts.Add(new KeyValuePair<string, string>("QAPanelView.FixedTexts", fixedText));
                foreach (var pair in texts)
                    foreach (var word in OldWords)
                        if (!string.IsNullOrEmpty(pair.Value) && pair.Value.Contains(word)) problems.Add(pair.Key + "「" + pair.Value + "」含「" + word + "」");
                if (manager.needLocationHint != NeedLocation) problems.Add("PanelManager.needLocationHint「" + manager.needLocationHint + "」");
                if (detail.emptyText != NeedLocation) problems.Add("LandmarkDetailPanel.emptyText「" + detail.emptyText + "」");
                report.Add(Line(problems.Count == 0, "场景文字（含未激活的）、提示和问答固定文案都不含「对准地标」「对准一个地标」「寻找地标」；需要地标时提示「" + NeedLocation + "」", problems));
            }
            finally
            {
                selector.Clear();
                manager.CloseCurrent();
                File.WriteAllText(TourProgress.FilePath, snapshot);
                progress.Load();
                TourProgress.SuppressPopups = suppressed;
                TargetFoundFeedback.ResetCooldowns();
            }
            yield return TourEditorRegression.Frames(2);
            report.Add(Line(JsonUtility.ToJson(progress.Data) == snapshot && TourProgress.SuppressPopups == suppressed, "切换地标检查结束后还原游览进度和弹窗开关"));
        }

        static string OwnerName(AppContext context)
        {
            var owner = context.CurrentOwner;
            if (owner == null) return "（无）";
            var observer = owner.GetComponent<ObserverBehaviour>();
            return observer != null ? observer.TargetName : owner.name;
        }

        static string Name(ObserverBehaviour observer)
        {
            return observer != null ? observer.TargetName : "（无）";
        }
    }
}
#endif
