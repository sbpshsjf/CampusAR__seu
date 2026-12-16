#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 4：主界面布局——顶部状态条 + 底部导航栏 + 中央按需面板。任务 5 在这里加了讲解面板。
    /// 复用现有对象（移动、改父物体），不删除、不重建，所以既有脚本上的序列化引用都保留。
    /// 可以重复执行：新对象按名字"有则复用、无则创建"，位置和尺寸每次写入同样的值。
    /// 布局数值的单位是 Canvas 单位（1 单位 = 1 mm，Canvas 在头前 2 m）。
    /// </summary>
    public static class ApplyTourLayout
    {
        internal const string UndoName = "Apply Tour Layout";

        // 整体分区（Canvas 中心为原点）。
        public static readonly Vector2 StatusBarPosition = new Vector2(0f, 500f);
        public static readonly Vector2 StatusBarSize = new Vector2(900f, 76f);
        public static readonly Vector2 PanelAreaPosition = new Vector2(0f, -100f);
        public static readonly Vector2 PanelAreaSize = new Vector2(1100f, 640f);
        public static readonly Vector2 HintPosition = new Vector2(0f, -606f);
        public static readonly Vector2 NavBarPosition = new Vector2(0f, -700f);
        // 任务 6 加了第 7 个按钮「详情」（用户 2026-10-03 确认）：按钮缩到规范下限 160 宽、间距 16 不变，
        // 导航栏随按钮数加宽到 7 × 160 + 6 × 16 + 2 × 17 = 1250（2 m 处左右各约 17°），不再受"面板宽度 ≤ 1100"限制。
        public static readonly Vector2 NavButtonSize = new Vector2(160f, 76f);
        const float NavGap = 16f;
        const float NavPadding = 17f;
        public static Vector2 NavBarSize
        {
            get { return new Vector2(NavItems.Length * NavButtonSize.x + (NavItems.Length - 1) * NavGap + 2f * NavPadding, 108f); }
        }

        // 面板内部：右上角的关闭按钮，中心距右边 104、距上边 56。
        internal static readonly Vector2 CloseSize = new Vector2(160f, 64f);
        internal static readonly Vector2 ClosePosition = new Vector2(446f, 264f);

        // 讲解面板的字幕字号：一行约 27 个汉字，3 行放得下 71 字的最长句；放不下时自动缩到正文字号 32。
        const float NarrationSubtitleSize = 36f;

        sealed class Nav
        {
            public string Id, Name, Label, Icon;
            public PanelManager.Availability Availability;
            public Nav(string id, string name, string label, string icon, PanelManager.Availability availability)
            { Id = id; Name = name; Label = label; Icon = icon; Availability = availability; }
        }

        static readonly Nav[] NavItems =
        {
            new Nav(PanelManager.NarrationId, "NavNarration", "讲解", "record_voice_over", PanelManager.Availability.NeedsNarration),
            new Nav(PanelManager.DetailId, "NavDetail", "详情", "menu_book", PanelManager.Availability.NeedsLocation),
            new Nav(PanelManager.QaId, "NavQA", "问答", "question_answer", PanelManager.Availability.Always),
            // 任务 D2 之后（2026-10-10，用户要求）：没有识别到地标时「挑战」与讲解、详情、影像一样禁用（以前亮着、点了只出提示）。
            new Nav(PanelManager.QuizId, "NavQuiz", "挑战", "emoji_events", PanelManager.Availability.NeedsLocation),
            // 任务 10：「影像」里有今昔图册，四个地标都有内容；识别到地标就可用（之前是"有视频才可用"）。
            new Nav(PanelManager.MediaId, "NavMedia", "影像", "movie", PanelManager.Availability.NeedsLocation),
            // 地标互动展品（2026-10-19，用户选定第 8 个按钮）：导航栏宽 8 × 160 + 7 × 16 + 2 × 17 = 1426（2 m 处左右各约 19.6°）。
            new Nav(PanelManager.ExhibitId, "NavExhibit", "互动", "touch_app", PanelManager.Availability.NeedsLocation),
            // 任务 8：「进度」打开进度面板（含地图页）。
            new Nav(PanelManager.ProgressId, "NavProgress", "进度", "flag", PanelManager.Availability.Always),
            // 任务 12：原来的「帮助」换成「设置」（用户 2026-10-07 选定）；新手引导改从设置面板的「新手引导」打开。
            new Nav(PanelManager.SettingsId, "NavSettings", "设置", "settings", PanelManager.Availability.Always),
        };

        [MenuItem("SRTP/UI 主题/套用主界面布局（顶部状态条 + 底部导航 + 面板）")]
        public static void ApplyMenu()
        {
            Debug.Log("[ApplyTourLayout]\n" + Apply());
        }

        /// <summary>套用布局，然后套用主题。场景只标记为已修改，不自动保存。</summary>
        public static string Apply()
        {
            var log = new StringBuilder();
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Play Mode 下不执行：改动不会保存。";
            var canvases = UnityEngine.Object.FindObjectsOfType<Canvas>(true);
            if (canvases.Length != 1) return "场景里的 Canvas 数量是 " + canvases.Length + "，应为 1，未执行。";
            var canvas = canvases[0].transform;
            var theme = ApplyTourTheme.EnsureAssets(log);

            var required = new[] { "Location_Intro", "Question", "TextCard", "VoiceStatusText", "VoiceButton", "VoiceManager", "SendButton", "QuestionInput",
                "PlayMediaPanel", "Button(play)", "VideoPanel", "Button(close)", "RawImage", "StartQuizButtion", "QuizChallengeRoot", "QuizQuestionArea",
                "QuestionText", "ProgressText", "OptionAButton", "OptionBButton", "OptionCButton", "ResultPanel", "ResultIcon", "ExplanationCard",
                "ExplanationText", "NextButton", "CloseButton", "SuccessPanel", "SuccessText", "CloseSuccessButton" };
            var missing = required.Where(n => Find(canvas, n) == null).ToList();
            if (missing.Count > 0) return "找不到现有对象：" + string.Join("、", missing) + "，未执行。";

            Undo.SetCurrentGroupName(UndoName);
            int group = Undo.GetCurrentGroup();

            // ---------------- 顶部状态条
            var statusBar = Ensure(canvas, "TopStatusBar", typeof(Image));
            Place(statusBar, StatusBarPosition, StatusBarSize);
            var statusIcon = Ensure(statusBar, "StatusIcon", typeof(Image));
            Place(statusIcon, new Vector2(-410f, 0f), new Vector2(44f, 44f));
            SetIcon(statusIcon, theme, "place", theme.accentColor);
            var location = Find(canvas, "Location_Intro");
            Reparent(location, statusBar);
            Place(location, new Vector2(-190f, 0f), new Vector2(380f, 56f));
            Align(location, TextAlignmentOptions.MidlineLeft);
            var placeholder = Ensure(statusBar, "LocationPlaceholder", typeof(TextMeshProUGUI));
            Place(placeholder, new Vector2(-190f, 0f), new Vector2(380f, 56f));
            SetLabel(placeholder, theme.titleFont != null ? theme.titleFont : theme.bodyFont, "当前地点：未识别", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var statusText = Ensure(statusBar, "StatusText", typeof(TextMeshProUGUI));
            Place(statusText, new Vector2(215f, 0f), new Vector2(420f, 56f));
            SetLabel(statusText, theme.titleFont != null ? theme.titleFont : theme.bodyFont, "请在下方选择地标", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.MidlineRight, FontStyles.Normal);
            // 地标手动选择（2026-10-15）：有地标时右边换成「切换地标」按钮（点击在建好 LandmarkSelector 之后接线）。
            var switchButton = ApplyTourProgress.TextButton(statusBar, "SwitchLandmarkButton", new Vector2(330f, 0f), new Vector2(220f, 64f), "切换地标", theme);
            SetActive(switchButton.gameObject, false);
            var bar = statusBar.GetComponent<TourStatusBar>();
            if (bar == null) bar = Undo.AddComponent<TourStatusBar>(statusBar.gameObject);
            Undo.RecordObject(bar, UndoName);
            bar.theme = theme;
            bar.statusText = statusText.GetComponent<TMP_Text>();
            bar.statusIcon = statusIcon.GetComponent<Image>();
            bar.locationPlaceholder = placeholder.gameObject;
            bar.switchButton = switchButton;
            bar.searchingText = "请在下方选择地标"; // 场景里的序列化值不会跟着脚本默认值变

            // ---------------- 中央面板区
            var area = Ensure(canvas, "PanelArea");
            Place(area, PanelAreaPosition, PanelAreaSize);
            var question = Find(canvas, "Question");
            var quizRoot = Find(canvas, "QuizChallengeRoot");
            var videoPanel = Find(canvas, "VideoPanel");
            foreach (var panel in new[] { question, quizRoot, videoPanel })
            {
                Reparent(panel, area);
                Stretch(panel);
            }
            if (question.GetComponent<Image>() == null) Undo.AddComponent<Image>(question.gameObject);

            // 语音识别组件要一直启用（启动时申请麦克风权限、录音回调），不能跟着问答面板一起停用。
            Reparent(Find(canvas, "VoiceManager"), canvas);

            LayoutQa(question, theme);
            // 任务 11：问答面板的状态显示（思考中、失败 + 重试、回答分页、服务器信息）和语音不可用时的输入行。
            ApplyQaPanel.Build(question, theme, log);
            // 任务 10：影像面板（视频 + 今昔对比图册）和「继续讲解」提示条。
            ApplyMediaPanel.Build(canvas, videoPanel, theme, log);

            // ---------------- 讲解面板（任务 5）：新对象，同样铺满中央面板区
            var narrationPanel = Ensure(area, "NarrationPanel", typeof(Image));
            Stretch(narrationPanel);
            var narrationPlayer = LayoutNarration(narrationPanel, theme);
            // 任务 12：设置里关掉字幕时，字幕卡片里显示「字幕已关闭」。
            ApplySettingsPanel.BuildSubtitleOff(narrationPanel, narrationPlayer, theme);

            // 字幕和"识别后自动讲解"要在面板关着的时候也运行，放在一个常驻的根物体上。
            EnsureRoot(canvas.gameObject.scene, "TourNarration", typeof(SubtitleTrack), typeof(NarrationAutoPlay));

            // ---------------- 地标详情面板（任务 6）：新对象，同样铺满中央面板区
            var detailPanel = Ensure(area, "LandmarkDetailPanel", typeof(Image));
            Stretch(detailPanel);
            var detail = LayoutDetail(detailPanel, theme);

            // ---------------- 地标互动展品（2026-10-19）：展台面板（1100×880，比面板区高）和舞台
            var exhibitPanel = SRTP.Tour.Editor.Exhibits.ApplyExhibitPanel.Build(area, canvas, theme, log);

            // ---------------- 旧入口：由导航栏取代，移到停用的容器里保留（PanelManager 仍然调用它们的 onClick）
            var legacy = Ensure(canvas, "LegacyEntries");
            Stretch(legacy);
            Reparent(Find(canvas, "StartQuizButtion"), legacy);
            Reparent(Find(canvas, "PlayMediaPanel"), legacy);
            SetActive(legacy.gameObject, false);

            // ---------------- 提示文字
            var hint = Ensure(canvas, "HintText", typeof(TextMeshProUGUI));
            Place(hint, HintPosition, new Vector2(1100f, 44f));
            SetLabel(hint, theme.bodyFont, "请先选择地标", theme.bodySize, theme.accentColor, TextAlignmentOptions.Center, FontStyles.Normal);

            // ---------------- 底部导航栏
            var navBar = Ensure(canvas, "BottomNav", typeof(Image));
            Place(navBar, NavBarPosition, NavBarSize);
            var manager = navBar.GetComponent<PanelManager>();
            if (manager == null) manager = Undo.AddComponent<PanelManager>(navBar.gameObject);

            // 任务 12：导航栏上原来的「帮助」按钮改名为「设置」继续用（不删除对象），下面按新的名字、图标和文字重新套用。
            var oldHelp = navBar.Cast<Transform>().FirstOrDefault(t => t.name == "NavHelp");
            if (oldHelp != null && navBar.Cast<Transform>().All(t => t.name != "NavSettings"))
            {
                Undo.RecordObject(oldHelp.gameObject, UndoName);
                oldHelp.name = "NavSettings";
            }

            var entries = new List<PanelManager.Entry>();
            float total = NavItems.Length * NavButtonSize.x + (NavItems.Length - 1) * NavGap;
            for (int i = 0; i < NavItems.Length; i++)
            {
                var item = NavItems[i];
                var button = Ensure(navBar, item.Name, typeof(Image), typeof(Button));
                Place(button, new Vector2(-total / 2f + NavButtonSize.x / 2f + i * (NavButtonSize.x + NavGap), 0f), NavButtonSize);
                var icon = Ensure(button, "Icon", typeof(Image));
                Place(icon, new Vector2(-48f, 0f), new Vector2(40f, 40f));
                SetIcon(icon, theme, item.Icon, theme.secondaryButton.label);
                var label = Ensure(button, "Label", typeof(TextMeshProUGUI));
                Place(label, new Vector2(22f, 0f), new Vector2(96f, 64f));
                SetLabel(label, theme.bodyFont, item.Label, theme.buttonLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);

                var component = button.GetComponent<Button>();
                Undo.RecordObject(component, UndoName);
                component.targetGraphic = button.GetComponent<Image>();
                var navigation = component.navigation;
                navigation.mode = Navigation.Mode.None;
                component.navigation = navigation;
                SetClick(component, manager.OnNavClicked, item.Id);

                entries.Add(new PanelManager.Entry
                {
                    id = item.Id,
                    navButton = component,
                    icon = icon.GetComponent<Image>(),
                    label = label.GetComponent<TMP_Text>(),
                    availability = item.Availability,
                });
            }

            // 面板和开关：只引用既有按钮，由 PanelManager 调用它们的 onClick。
            var narration = entries.First(e => e.id == PanelManager.NarrationId);
            narration.panel = narrationPanel.gameObject;
            entries.First(e => e.id == PanelManager.DetailId).panel = detailPanel.gameObject;
            var exhibit = entries.First(e => e.id == PanelManager.ExhibitId);
            exhibit.panel = exhibitPanel.gameObject;
            var qa = entries.First(e => e.id == PanelManager.QaId);
            qa.panel = question.gameObject;
            var quiz = entries.First(e => e.id == PanelManager.QuizId);
            quiz.panel = quizRoot.gameObject;
            quiz.openButton = Find(canvas, "StartQuizButtion").GetComponent<Button>();
            quiz.closeButton = Find(canvas, "CloseButton").GetComponent<Button>();
            var media = entries.First(e => e.id == PanelManager.MediaId);
            media.panel = videoPanel.gameObject;
            // 任务 10：由 PanelManager 直接显示面板（淡入 + 缩放），MediaPanel 决定进视频页还是图册页；
            // 不再经过旧的「播放影像」按钮（没有视频的地标它会拒绝打开）。关闭仍然调用既有的 Button(close) → PlayMediaEntry.CloseVideo。
            media.openButton = null;
            media.closeButton = Find(canvas, "Button(close)").GetComponent<Button>();

            // ---------------- 任务 8：新手引导、进度（含地图）、完成总结，以及到访提示、寻找提示
            var progressUi = ApplyTourProgress.Build(canvas, area, theme, manager, log);
            entries.First(e => e.id == PanelManager.ProgressId).panel = progressUi.Progress;
            // 任务 12：新手引导不在导航栏上了（从设置面板打开），和完成总结一样只参与面板互斥。
            entries.Add(new PanelManager.Entry { id = PanelManager.HelpId, availability = PanelManager.Availability.Always, panel = progressUi.Onboarding });
            // 完成总结不在导航栏上，只参与面板互斥。
            entries.Add(new PanelManager.Entry { id = PanelManager.SummaryId, availability = PanelManager.Availability.Always, panel = progressUi.Summary });
            SetClick(switchButton, progressUi.Selector.SwitchLandmark); // 地标手动选择：「切换地标」关掉打开着的面板、清除当前地标，选择卡随后出现

            // ---------------- 任务 12：设置面板和声音（TourAudio）
            var settings = ApplySettingsPanel.Build(area, theme, log);
            entries.First(e => e.id == PanelManager.SettingsId).panel = settings.gameObject;
            ApplySettingsPanel.EnsureAudio(canvas.gameObject.scene, theme, log);

            // ---------------- 任务 9：答题界面（选项 700×90、结果卡片、进度点、结算星级和印章）与题库
            ApplyQuizChallenge.Build(canvas, quizRoot, theme, manager, log);

            Undo.RecordObject(manager, UndoName);
            manager.theme = theme;
            manager.entries = entries.ToArray();
            manager.hintText = hint.GetComponent<TMP_Text>();
            manager.needLocationHint = "请先选择地标"; // 地标手动选择：场景里的序列化值不会跟着脚本默认值变
            manager.mediaEntry = UnityEngine.Object.FindObjectsOfType<PlayMediaEntry>(true).FirstOrDefault();

            var qaClose = Find(question, "QACloseButton").GetComponent<Button>();
            SetClick(qaClose, manager.CloseCurrent);
            SetClick(Find(narrationPanel, "NarrationCloseButton").GetComponent<Button>(), manager.CloseCurrent);
            SetClick(narrationPlayer.playButton, narrationPlayer.OnPlayClicked);
            SetClick(narrationPlayer.replayButton, narrationPlayer.OnReplayClicked);
            WireDetail(detail, detailPanel, manager); // 关闭、翻页；B 组详情资料卡起还有类目和「返回类目」
            SetClick(exhibitPanel.closeButton, manager.CloseCurrent); // 地标互动展品：和「详情」一样由 PanelManager 关（淡出），原因记 user_close

            // ---------------- 层级顺序和初始状态
            statusBar.SetSiblingIndex(0);
            area.SetSiblingIndex(1);
            hint.SetAsLastSibling();
            navBar.SetAsLastSibling();
            SetActive(question.gameObject, false);
            SetActive(narrationPanel.gameObject, false);
            SetActive(detailPanel.gameObject, false);

            log.Append(ApplyTourTheme.Apply());
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);

            // 新增文字的缺字检查（路线第 2.6 节）。
            foreach (var text in canvas.GetComponentsInChildren<TMP_Text>(true))
                if (text.font != null && !string.IsNullOrEmpty(text.text) && !text.font.HasCharacters(text.text))
                    log.AppendLine("WARN 缺字：" + text.name + " = " + text.text + "（字体 " + text.font.name + "）");
            log.AppendLine("布局完成：导航按钮 " + NavItems.Length + " 个。");
            return log.ToString();
        }

        // ---------------------------------------------------------------- 各面板内部

        static void LayoutQa(Transform question, UITheme theme)
        {
            // 回答卡片：贴着面板上边，给右上角的关闭按钮让出位置。
            var card = (RectTransform)Find(question, "TextCard");
            Undo.RecordObject(card, UndoName);
            card.anchorMin = card.anchorMax = new Vector2(0.5f, 1f);
            card.pivot = new Vector2(0.5f, 1f);
            card.sizeDelta = new Vector2(868f, 436f);
            card.anchoredPosition = new Vector2(-92f, -24f);
            var autoSize = card.GetComponent<TMPBackgroundAutoSize>();
            if (autoSize != null)
            {
                // 面板大小固定，卡片不再随文字伸缩；组件留着，只负责让文字贴合卡片内边距。
                Undo.RecordObject(autoSize, UndoName);
                autoSize.minHeight = autoSize.maxHeight = 436f;
                autoSize.paddingLeft = autoSize.paddingRight = 36f;
                autoSize.paddingTop = 74f;
                autoSize.paddingBottom = 28f;
            }

            Place(Find(question, "VoiceStatusText"), new Vector2(0f, -178f), new Vector2(1052f, 44f));
            Align(Find(question, "VoiceStatusText"), TextAlignmentOptions.MidlineLeft);
            Place(Find(question, "QuestionInput"), new Vector2(-216f, -264f), new Vector2(620f, 64f));
            Place(Find(question, "VoiceButton"), new Vector2(210f, -264f), new Vector2(200f, 64f));
            Place(Find(question, "SendButton"), new Vector2(426f, -264f), new Vector2(200f, 64f));

            var close = Ensure(question, "QACloseButton", typeof(Image), typeof(Button));
            Place(close, ClosePosition, CloseSize);
            var label = Ensure(close, "Text (TMP)", typeof(TextMeshProUGUI));
            Stretch(label);
            SetLabel(label, theme.bodyFont, "关闭", theme.buttonLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            var button = close.GetComponent<Button>();
            Undo.RecordObject(button, UndoName);
            button.targetGraphic = close.GetComponent<Image>();
        }

        /// <summary>
        /// 讲解面板：标题行（图标 + 地标名 + 关闭）、字幕卡片、进度条 + "已播 / 总时长"、播放和重播按钮。
        /// 进度条是两张不接收射线的 Image，只显示、不能拖动。
        /// </summary>
        static NarrationPlayerUI LayoutNarration(Transform panel, UITheme theme)
        {
            var titleFont = theme.titleFont != null ? theme.titleFont : theme.bodyFont;

            // 标题行
            var icon = Ensure(panel, "NarrationIcon", typeof(Image));
            Place(icon, new Vector2(-494f, 264f), new Vector2(52f, 52f));
            SetIcon(icon, theme, "record_voice_over", theme.accentColor);
            var title = Ensure(panel, "NarrationTitle", typeof(TextMeshProUGUI));
            Place(title, new Vector2(-55f, 264f), new Vector2(790f, 72f));
            SetLabel(title, titleFont, "讲解", theme.titleSize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var close = Ensure(panel, "NarrationCloseButton", typeof(Image), typeof(Button));
            Place(close, ClosePosition, CloseSize);
            var closeLabel = Ensure(close, "Text (TMP)", typeof(TextMeshProUGUI));
            Stretch(closeLabel);
            SetLabel(closeLabel, theme.bodyFont, "关闭", theme.buttonLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            SetTarget(close);

            // 字幕卡片：36 号字最多 3 行；句子太长时自动缩到 32 号。
            var card = Ensure(panel, "SubtitleCard", typeof(Image));
            Place(card, new Vector2(0f, 90f), new Vector2(1052f, 244f));
            var subtitle = Ensure(card, "SubtitleText", typeof(TextMeshProUGUI));
            Stretch(subtitle);
            var subtitleRect = (RectTransform)subtitle;
            subtitleRect.offsetMin = new Vector2(32f, 24f);
            subtitleRect.offsetMax = new Vector2(-32f, -24f);
            SetLabel(subtitle, theme.bodyFont, "点击「播放」收听讲解", NarrationSubtitleSize, theme.secondaryTextColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var subtitleText = subtitle.GetComponent<TMP_Text>();
            subtitleText.enableWordWrapping = true;
            subtitleText.enableAutoSizing = true;
            subtitleText.fontSizeMin = theme.bodySize;
            subtitleText.fontSizeMax = NarrationSubtitleSize;

            // 进度条 + 时间
            var track = Ensure(panel, "ProgressTrack", typeof(Image));
            Place(track, new Vector2(-116f, -74f), new Vector2(820f, 16f));
            SetBar(track, theme, theme.cardColor);
            var fill = Ensure(track, "ProgressFill", typeof(Image));
            var fillRect = (RectTransform)fill;
            Undo.RecordObject(fillRect, UndoName);
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = new Vector2(0f, 1f); // 运行时由 NarrationPlayerUI 把 anchorMax.x 设成进度
            fillRect.pivot = new Vector2(0f, 0.5f);
            fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
            fillRect.anchoredPosition3D = Vector3.zero;
            fillRect.localRotation = Quaternion.identity;
            fillRect.localScale = Vector3.one;
            SetBar(fill, theme, theme.accentColor);
            var time = Ensure(panel, "NarrationTime", typeof(TextMeshProUGUI));
            Place(time, new Vector2(418f, -74f), new Vector2(216f, 44f));
            SetLabel(time, theme.bodyFont, "0:00 / 0:00", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.MidlineRight, FontStyles.Normal);

            // 按钮：播放 / 暂停 / 继续（主按钮）、重播。图标在左、文字在右，与导航按钮相同；
            // 图标 44 + 间隔 16 + 两个字 64，整体在按钮里居中。
            var play = Ensure(panel, "NarrationPlayButton", typeof(Image), typeof(Button));
            Place(play, new Vector2(-132f, -200f), new Vector2(280f, 80f));
            var playIcon = Ensure(play, "Icon", typeof(Image));
            Place(playIcon, new Vector2(-40f, 0f), new Vector2(44f, 44f));
            SetIcon(playIcon, theme, "play_arrow", theme.primaryButton.label);
            var playLabel = Ensure(play, "Label", typeof(TextMeshProUGUI));
            Place(playLabel, new Vector2(30f, 0f), new Vector2(120f, 64f));
            SetLabel(playLabel, theme.bodyFont, "播放", theme.buttonLabelSize, theme.primaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            SetTarget(play);

            var replay = Ensure(panel, "NarrationReplayButton", typeof(Image), typeof(Button));
            Place(replay, new Vector2(152f, -200f), new Vector2(240f, 80f));
            var replayIcon = Ensure(replay, "Icon", typeof(Image));
            Place(replayIcon, new Vector2(-40f, 0f), new Vector2(44f, 44f));
            SetIcon(replayIcon, theme, "replay", theme.secondaryButton.label);
            var replayLabel = Ensure(replay, "Label", typeof(TextMeshProUGUI));
            Place(replayLabel, new Vector2(30f, 0f), new Vector2(120f, 64f));
            SetLabel(replayLabel, theme.bodyFont, "重播", theme.buttonLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            SetTarget(replay);

            var player = panel.GetComponent<NarrationPlayerUI>();
            if (player == null) player = Undo.AddComponent<NarrationPlayerUI>(panel.gameObject);
            Undo.RecordObject(player, UndoName);
            player.theme = theme;
            player.titleText = title.GetComponent<TMP_Text>();
            player.subtitleText = subtitleText;
            player.timeText = time.GetComponent<TMP_Text>();
            player.progressFill = fillRect;
            player.playButton = play.GetComponent<Button>();
            player.playIcon = playIcon.GetComponent<Image>();
            player.playLabel = playLabel.GetComponent<TMP_Text>();
            player.replayButton = replay.GetComponent<Button>();
            player.replayIcon = replayIcon.GetComponent<Image>();
            player.replayLabel = replayLabel.GetComponent<TMP_Text>();
            return player;
        }

        /// <summary>
        /// 地标详情面板（任务 6）：标题行（图标 + 地标名 + 关闭）、金色年代行、正文卡片、「上一页 / 页码 / 下一页」。
        /// B 组详情资料卡（2026-10-28）：另有类目页（DetailCategories：提示行 + 4 个类目按钮）和资料卡的「返回类目」（DetailBackButton）。
        /// 正文 36 号，正文区 988×292，一页最多 6 行（约 160 字）；分页由 LandmarkDetailPanel 按实际排版计算。
        /// </summary>
        static LandmarkDetailPanel LayoutDetail(Transform panel, UITheme theme)
        {
            var titleFont = theme.titleFont != null ? theme.titleFont : theme.bodyFont;

            // 标题行：与讲解面板相同的位置
            var icon = Ensure(panel, "DetailIcon", typeof(Image));
            Place(icon, new Vector2(-494f, 264f), new Vector2(52f, 52f));
            SetIcon(icon, theme, "menu_book", theme.accentColor);
            var title = Ensure(panel, "DetailTitle", typeof(TextMeshProUGUI));
            Place(title, new Vector2(-55f, 264f), new Vector2(790f, 72f));
            SetLabel(title, titleFont, "地标详情", theme.titleSize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var close = Ensure(panel, "DetailCloseButton", typeof(Image), typeof(Button));
            Place(close, ClosePosition, CloseSize);
            var closeLabel = Ensure(close, "Text (TMP)", typeof(TextMeshProUGUI));
            Stretch(closeLabel);
            SetLabel(closeLabel, theme.bodyFont, "关闭", theme.buttonLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            SetTarget(close);

            // 年代：金色，左边与正文对齐
            var era = Ensure(panel, "DetailEra", typeof(TextMeshProUGUI));
            Place(era, new Vector2(0f, 196f), new Vector2(988f, 44f));
            SetLabel(era, theme.bodyFont, "", theme.bodySize, theme.accentColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);

            // 正文卡片
            var card = Ensure(panel, "DetailCard", typeof(Image));
            Place(card, new Vector2(0f, -6f), new Vector2(1052f, 340f));
            var body = Ensure(card, "DetailBody", typeof(TextMeshProUGUI));
            Stretch(body);
            var bodyRect = (RectTransform)body;
            bodyRect.offsetMin = new Vector2(32f, 24f);
            bodyRect.offsetMax = new Vector2(-32f, -24f);
            SetLabel(body, theme.bodyFont, "", NarrationSubtitleSize, theme.textColor, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            var bodyText = body.GetComponent<TMP_Text>();
            bodyText.enableWordWrapping = true;

            // 翻页：图标 44 + 间隔 + 三个字 96，整体在按钮里居中
            var prev = Ensure(panel, "DetailPrevButton", typeof(Image), typeof(Button));
            Place(prev, new Vector2(-300f, -250f), new Vector2(240f, 72f));
            var prevIcon = Ensure(prev, "Icon", typeof(Image));
            Place(prevIcon, new Vector2(-60f, 0f), new Vector2(44f, 44f));
            SetIcon(prevIcon, theme, "chevron_left", theme.secondaryButton.label);
            var prevLabel = Ensure(prev, "Label", typeof(TextMeshProUGUI));
            Place(prevLabel, new Vector2(18f, 0f), new Vector2(112f, 64f));
            SetLabel(prevLabel, theme.bodyFont, "上一页", theme.buttonLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            SetTarget(prev);

            var page = Ensure(panel, "DetailPageText", typeof(TextMeshProUGUI));
            Place(page, new Vector2(0f, -250f), new Vector2(200f, 44f));
            SetLabel(page, theme.bodyFont, "1 / 1", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.Center, FontStyles.Normal);

            var next = Ensure(panel, "DetailNextButton", typeof(Image), typeof(Button));
            Place(next, new Vector2(300f, -250f), new Vector2(240f, 72f));
            var nextLabel = Ensure(next, "Label", typeof(TextMeshProUGUI));
            Place(nextLabel, new Vector2(-18f, 0f), new Vector2(112f, 64f));
            SetLabel(nextLabel, theme.bodyFont, "下一页", theme.buttonLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            var nextIcon = Ensure(next, "Icon", typeof(Image));
            Place(nextIcon, new Vector2(60f, 0f), new Vector2(44f, 44f));
            SetIcon(nextIcon, theme, "chevron_right", theme.secondaryButton.label);
            SetTarget(next);

            // 类目页（B 组详情资料卡 2026-10-28）：提示行 + 2×2 类目按钮，占原来正文区和翻页的位置；文字由 LandmarkDetailPanel 按资料卡填
            var categoriesRoot = Ensure(panel, "DetailCategories");
            Place(categoriesRoot, Vector2.zero, new Vector2(1052f, 640f));
            var prompt = Ensure(categoriesRoot, "DetailPrompt", typeof(TextMeshProUGUI));
            Place(prompt, new Vector2(0f, 140f), new Vector2(988f, 40f));
            SetLabel(prompt, theme.bodyFont, LandmarkDetailPanel.PromptLine, theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var categoryButtons = new Button[CategoryPositions.Length];
            var categoryTitles = new TMP_Text[CategoryPositions.Length];
            var categoryHints = new TMP_Text[CategoryPositions.Length];
            var categoryIcons = new Image[CategoryPositions.Length];
            for (int i = 0; i < CategoryPositions.Length; i++)
            {
                var button = Ensure(categoriesRoot, "DetailCategory" + (i + 1), typeof(Image), typeof(Button));
                Place(button, CategoryPositions[i], CategoryButtonSize);
                var iconBg = Ensure(button, "IconBg", typeof(Image));
                Place(iconBg, new Vector2(-190f, 0f), new Vector2(96f, 96f));
                SetBar(iconBg, theme, theme.primaryButton.normal);
                var categoryIcon = Ensure(button, "Icon", typeof(Image));
                Place(categoryIcon, new Vector2(-190f, 0f), new Vector2(56f, 56f));
                SetIcon(categoryIcon, theme, CategoryIconNames[i], theme.primaryButton.label); // 金色底块上的深色图标（与主操作按钮同配色）
                var categoryTitle = Ensure(button, "Title", typeof(TextMeshProUGUI));
                Place(categoryTitle, new Vector2(35f, 44f), new Vector2(322f, 52f)); // 图标底块右边（-126）到箭头左边（196）
                SetLabel(categoryTitle, titleFont, CategoryTitleTexts[i], CategoryTitleSize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                var categoryHint = Ensure(button, "Hint", typeof(TextMeshProUGUI));
                Place(categoryHint, new Vector2(35f, -30f), new Vector2(322f, 96f)); // 两行 32 号约 86 高
                // 提示用按钮文字的下限字号（任务 3：按钮里的字 ≥ buttonLabelSize），长的折成两行
                SetLabel(categoryHint, theme.bodyFont, "", theme.buttonLabelSize, theme.secondaryTextColor, TextAlignmentOptions.TopLeft, FontStyles.Normal);
                var hintTmp = categoryHint.GetComponent<TMP_Text>();
                Undo.RecordObject(hintTmp, UndoName);
                hintTmp.enableWordWrapping = true;
                var arrow = Ensure(button, "Arrow", typeof(Image));
                Place(arrow, new Vector2(220f, 0f), new Vector2(40f, 40f));
                SetIcon(arrow, theme, "chevron_right", theme.secondaryTextColor);
                SetTarget(button);
                categoryButtons[i] = button.GetComponent<Button>();
                categoryTitles[i] = categoryTitle.GetComponent<TMP_Text>();
                categoryHints[i] = categoryHint.GetComponent<TMP_Text>();
                categoryIcons[i] = categoryIcon.GetComponent<Image>();
            }

            // 资料卡的「返回类目」：放在年代行左侧（资料卡视图不显示年代），正文区大小不变
            var back = Ensure(panel, "DetailBackButton", typeof(Image), typeof(Button));
            Place(back, new Vector2(-408f, 196f), new Vector2(220f, 64f));
            var backIcon = Ensure(back, "Icon", typeof(Image));
            Place(backIcon, new Vector2(-74f, 0f), new Vector2(36f, 36f));
            SetIcon(backIcon, theme, "arrow_back", theme.secondaryButton.label);
            var backLabel = Ensure(back, "Label", typeof(TextMeshProUGUI));
            Place(backLabel, new Vector2(18f, 0f), new Vector2(150f, 64f));
            SetLabel(backLabel, theme.bodyFont, LandmarkDetailPanel.BackLabel, theme.buttonLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            SetTarget(back);

            var component = panel.GetComponent<LandmarkDetailPanel>();
            if (component == null) component = Undo.AddComponent<LandmarkDetailPanel>(panel.gameObject);
            Undo.RecordObject(component, UndoName);
            component.catalog = ApplyLandmarkContent.EnsureCatalog();
            component.emptyText = "请先选择地标"; // 地标手动选择：场景里的序列化值不会跟着脚本默认值变
            component.titleText = title.GetComponent<TMP_Text>();
            component.eraText = era.GetComponent<TMP_Text>();
            component.bodyText = bodyText;
            component.pageText = page.GetComponent<TMP_Text>();
            component.prevButton = prev.GetComponent<Button>();
            component.nextButton = next.GetComponent<Button>();
            component.theme = theme;
            component.categoryRoot = categoriesRoot.gameObject;
            component.promptText = prompt.GetComponent<TMP_Text>();
            component.categoryButtons = categoryButtons;
            component.categoryTitles = categoryTitles;
            component.categoryHints = categoryHints;
            component.categoryIcons = categoryIcons;
            component.backButton = back.GetComponent<Button>();
            component.bodyCard = card.gameObject;
            return component;
        }

        // 类目页（B 组详情资料卡 2026-10-28）：按钮中心（面板本地坐标）、尺寸、默认文字和图标（运行时按 landmark_details.json 填）
        static readonly Vector2[] CategoryPositions = { new Vector2(-268f, 30f), new Vector2(268f, 30f), new Vector2(-268f, -180f), new Vector2(268f, -180f) };
        static readonly Vector2 CategoryButtonSize = new Vector2(516f, 180f);
        static readonly string[] CategoryTitleTexts = { "历史沿革", "建筑特色", "人物与故事", "今天的它" };
        static readonly string[] CategoryIconNames = { "history", "account_balance", "people", "place" };
        const float CategoryTitleSize = 40f;

        /// <summary>详情面板的点击：关闭走 PanelManager.CloseCurrent，翻页、类目、返回接 LandmarkDetailPanel。</summary>
        static void WireDetail(LandmarkDetailPanel detail, Transform detailPanel, PanelManager manager)
        {
            SetClick(Find(detailPanel, "DetailCloseButton").GetComponent<Button>(), manager.CloseCurrent);
            SetClick(detail.prevButton, detail.OnPrevClicked);
            SetClick(detail.nextButton, detail.OnNextClicked);
            SetClick(detail.backButton, detail.OnBackClicked);
            for (int i = 0; i < detail.categoryButtons.Length; i++)
            {
                Undo.RecordObject(detail.categoryButtons[i], UndoName);
                ClearClicks(detail.categoryButtons[i]);
                UnityEventTools.AddIntPersistentListener(detail.categoryButtons[i].onClick, detail.OnCategoryClicked, i);
            }
        }

        [MenuItem("SRTP/内容/只重建详情面板")]
        public static void ApplyDetailPanelMenu()
        {
            Debug.Log("[ApplyTourLayout]\n" + ApplyDetailPanel());
        }

        /// <summary>
        /// B 组详情资料卡（2026-10-28）：只重建地标详情面板（布局、接线、面板里按钮的主题），不动其他界面。可以重复执行；场景只标记为已修改。
        /// </summary>
        public static string ApplyDetailPanel()
        {
            var log = new StringBuilder();
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Play Mode 下不执行：改动不会保存。";
            var canvases = UnityEngine.Object.FindObjectsOfType<Canvas>(true);
            if (canvases.Length != 1) return "场景里的 Canvas 数量是 " + canvases.Length + "，应为 1，未执行。";
            var canvas = canvases[0].transform;
            var detailPanel = Find(canvas, "LandmarkDetailPanel");
            var navBar = Find(canvas, "BottomNav");
            var manager = navBar != null ? navBar.GetComponent<PanelManager>() : null;
            if (detailPanel == null || manager == null) return "找不到 LandmarkDetailPanel 或 BottomNav（PanelManager），未执行。";
            var theme = ApplyTourTheme.EnsureAssets(log);

            Undo.SetCurrentGroupName(UndoName);
            int group = Undo.GetCurrentGroup();
            var detail = LayoutDetail(detailPanel, theme);
            WireDetail(detail, detailPanel, manager);
            log.Append(ApplyTourTheme.StyleButtonsUnder(detailPanel));
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(detailPanel.gameObject.scene);
            log.AppendLine("详情面板：类目 " + detail.categoryButtons.Length + " 个，返回按钮 " + (detail.backButton != null ? "有" : "无") + "。");
            return log.ToString();
        }

        // ---------------------------------------------------------------- 工具函数

        internal static Transform Find(Transform root, string name)
        {
            return root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
        }

        /// <summary>父物体下按名字找直接子物体，没有就创建。UI 物体一律在 UI 层、缩放 1、不旋转、z = 0。</summary>
        internal static RectTransform Ensure(Transform parent, string name, params Type[] components)
        {
            var existing = parent.Cast<Transform>().FirstOrDefault(t => t.name == name);
            GameObject go;
            if (existing != null) go = existing.gameObject;
            else
            {
                go = new GameObject(name, typeof(RectTransform));
                Undo.RegisterCreatedObjectUndo(go, UndoName);
                go.layer = parent.gameObject.layer;
                go.transform.SetParent(parent, false);
            }
            foreach (var type in components)
                if (go.GetComponent(type) == null) Undo.AddComponent(go, type);
            return (RectTransform)go.transform;
        }

        /// <summary>场景根下按名字找物体，没有就创建（非 UI 物体，位置在原点），并补齐组件。</summary>
        internal static GameObject EnsureRoot(UnityEngine.SceneManagement.Scene scene, string name, params Type[] components)
        {
            var go = scene.GetRootGameObjects().FirstOrDefault(g => g.name == name);
            if (go == null)
            {
                go = new GameObject(name);
                Undo.RegisterCreatedObjectUndo(go, UndoName);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
            }
            foreach (var type in components)
                if (go.GetComponent(type) == null) Undo.AddComponent(go, type);
            return go;
        }

        internal static void Reparent(Transform child, Transform parent)
        {
            if (child.parent != parent) Undo.SetTransformParent(child, parent, UndoName);
        }

        /// <summary>以父物体中心为原点摆放：位置、尺寸，平贴在 Canvas 上。</summary>
        internal static void Place(Transform target, Vector2 position, Vector2 size)
        {
            var rect = (RectTransform)target;
            Undo.RecordObject(rect, UndoName);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition3D = new Vector3(position.x, position.y, 0f);
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
        }

        internal static void Stretch(Transform target)
        {
            var rect = (RectTransform)target;
            Undo.RecordObject(rect, UndoName);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            rect.anchoredPosition3D = Vector3.zero;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
        }

        internal static void Align(Transform target, TextAlignmentOptions alignment)
        {
            var text = target.GetComponent<TMP_Text>();
            if (text == null) return;
            Undo.RecordObject(text, UndoName);
            text.alignment = alignment;
        }

        internal static void SetLabel(Transform target, TMP_FontAsset font, string content, float size, Color color, TextAlignmentOptions alignment, FontStyles style)
        {
            var text = target.GetComponent<TMP_Text>();
            Undo.RecordObject(text, UndoName);
            if (font != null) text.font = font;
            text.text = content;
            text.enableAutoSizing = false;
            text.fontSize = size;
            text.color = color;
            text.alignment = alignment;
            text.fontStyle = style;
            text.enableWordWrapping = false;
            text.overflowMode = TextOverflowModes.Overflow;
            text.raycastTarget = false;
        }

        internal static void SetIcon(Transform target, UITheme theme, string iconName, Color color)
        {
            var image = target.GetComponent<Image>();
            Undo.RecordObject(image, UndoName);
            image.sprite = theme.FindIcon(iconName);
            image.type = Image.Type.Simple;
            image.preserveAspect = true;
            image.color = color;
            image.raycastTarget = false;
        }

        /// <summary>进度条用的圆角色块：不接收射线。</summary>
        internal static void SetBar(Transform target, UITheme theme, Color color)
        {
            var image = target.GetComponent<Image>();
            Undo.RecordObject(image, UndoName);
            image.sprite = theme.roundSprite;
            image.type = Image.Type.Sliced;
            image.fillCenter = true;
            image.color = color;
            image.raycastTarget = false;
        }

        /// <summary>按钮的 targetGraphic 指向自己的底图，并关掉键盘导航（手柄射线用不到）。</summary>
        internal static void SetTarget(Transform target)
        {
            var button = target.GetComponent<Button>();
            Undo.RecordObject(button, UndoName);
            button.targetGraphic = target.GetComponent<Image>();
            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
        }

        internal static void SetActive(GameObject go, bool active)
        {
            if (go.activeSelf == active) return;
            Undo.RecordObject(go, UndoName);
            go.SetActive(active);
        }

        /// <summary>把按钮的序列化点击事件设成唯一的一个调用。只用在本工具创建的按钮上。</summary>
        internal static void SetClick(Button button, UnityAction<string> action, string argument)
        {
            Undo.RecordObject(button, UndoName);
            ClearClicks(button);
            UnityEventTools.AddStringPersistentListener(button.onClick, action, argument);
        }

        internal static void SetClick(Button button, UnityAction action)
        {
            Undo.RecordObject(button, UndoName);
            ClearClicks(button);
            UnityEventTools.AddPersistentListener(button.onClick, action);
        }

        internal static void ClearClicks(Button button)
        {
            for (int i = button.onClick.GetPersistentEventCount() - 1; i >= 0; i--)
                UnityEventTools.RemovePersistentListener(button.onClick, i);
        }
    }
}
#endif
