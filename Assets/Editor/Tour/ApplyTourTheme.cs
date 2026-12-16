#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.UI;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 3：一键给现有按钮和面板套用"四牌楼"主题（开发日志"视觉规范"一节）。
    /// 只换皮：不改对象名、层级和序列化引用，不移动任何对象；尺寸只把低于规范下限的按钮补到下限。
    /// 可以重复执行（每次写入同样的值），整次操作是一个 Undo 步骤。
    /// </summary>
    public static class ApplyTourTheme
    {
        public const string Root = "Assets/Tour/UI";
        public const string ThemePath = Root + "/TourUITheme.asset";
        public const string TitleFontPath = Root + "/Fonts/TourTitleSerif SDF.asset";
        public const string TitleOutlineMaterialPath = Root + "/Fonts/TourTitleSerif SDF - Outline.mat";
        const string BodyFontPath = "Assets/TextMesh Pro/Fonts/Full.asset";
        const string SerifSourcePath = "Assets/ThirdParty/SourceHanSerifSC/SourceHanSerifSC-Bold.otf";
        const string SoundRoot = "Assets/ThirdParty/KenneyInterfaceSounds/Audio/";
        const string UndoName = "Apply Tour Theme";

        /// <summary>
        /// 标题字体收录的字符：ASCII、常用标点、地标名和各任务的标题用字。
        /// 不在这里的字符由后备字体 Full 显示（黑体），所以标题里出现新字时在这里补上再重新生成。
        /// </summary>
        /// <summary>正圆：圆角贴图的边是 24 像素（每单位 100 像素），圆角半径 = 24 / multiplier，取直径的一半。</summary>
        public static float RoundMultiplier(float diameter)
        {
            return diameter > 0f ? 48f / diameter : 1f;
        }

        public const string TitlePhrases =
            "，。！？：；、「」（）《》…—·" +
            "当前地点四牌楼大门大礼堂梅庵前工院东南大学校区校园导览助手知识问答挑战成功失败完成答对了题第" +
            "讲解影像进度帮助设置地图新手引导游览集章今昔对比正在寻找地标已识别请先对准回答正确错误查看结果" +
            "下一题上一页返回关闭开始结束播放暂停继续重播录音发送提问视频图册声音音量字幕历史建筑简介详情欢迎来到" +
            "中央体育馆图书馆六朝松南京工学院国立" +
            "未暂无该再使用和" +
            "沿革特色人物与故事今天的它返回类目看资料" + // B 组详情资料卡（2026-10-28）：类目名、资料卡标题、引导页「看详情资料」
            "用手柄点按钮对准功能一览游览完成推荐路线已点亮北" + // 任务 8
            "有什么想的思考服务器响应超时连不出没收效求个输入法" + // 任务 11：问答面板的状态标题
            "选择切换所在方" + // 地标手动选择（2026-10-15）
            "参观止" + // A/C 实验（2026-10-16）：开始页「开始参观」、新手引导「提问和停止」
            "卡" + // A/B/C（2026-10-17）：新手引导「推荐问题卡」
            "等得太久可" + // 上线前清理（2026-10-19）：问答失败标题「回答等得太久了」「问答暂时不可用」
            "互动校训印台滴水涌泉松风琴韵图纸成形" + // 地标互动展品（2026-10-19）：展台标题「互动 · 校训印台」等
            "菜单" + // 叮东对话问答（2026-10-25）：标题牌「完整介绍：菜单「详情」」、圆形「菜单」
            "想我呀哎刚才走神没听清网络钥匙像不对今天说多啦人还能回好现"; // 叮东对话问答：气泡里的标题（想问我什么呀？、哎呀，我刚才走神了、我的钥匙好像不对、我现在还不能回答问题 等）

        // 按钮分两类：主操作（金色）和次要操作（深蓝）。没有列在这里的按钮按次要操作处理。
        static readonly string[] PrimaryButtons = { "StartQuizButtion", "NextButton", "SendButton", "Button(play)", "CloseSuccessButton", "NarrationPlayButton",
            "OnboardingNextButton", "SummaryButton", "ConfirmResetButton", "SummaryConfirmButton", // 后四个：任务 8
            "MediaPlayButton", "ResumeNarrationButton", // 任务 10
            "QARetryButton", // 任务 11
            "QAServerSaveButton", // RAGFlow 接入：改地址的「保存」
            "StartSessionButton", "ConfirmEndTourButton", // A/C 实验：开始页「开始参观」、设置「结束参观」的确认
            "InviteAcceptButton" }; // A/C 实验：邀请卡「继续了解」
        static readonly string[] BackButtons = { "CloseButton", "Button(close)", "CloseSuccessButton", "QACloseButton", "NarrationCloseButton", "DetailCloseButton",
            "ProgressCloseButton", "SummaryCloseButton", "OnboardingSkipButton", "CancelResetButton", "SummaryCancelButton", // 后五个：任务 8
            "ResumeDismissButton", // 任务 10
            "SettingsCloseButton", // 任务 12
            "CancelEndTourButton", // A/C 实验
            "ExhibitCloseButton", // 地标互动展品（2026-10-19）
            "DetailBackButton" }; // B 组详情资料卡（2026-10-28）：资料卡的「返回类目」
        // B 组详情资料卡（2026-10-28）：类目按钮里有标题字体的类目名和小号提示，按钮底色照套，文字保持布局给的样式。
        static readonly string[] CardButtons = { "DetailCategory1", "DetailCategory2", "DetailCategory3", "DetailCategory4" };
        static readonly string[] LeftAlignedButtons = { "OptionAButton", "OptionBButton", "OptionCButton",
            "QATopic1", "QATopic2", "QATopic3" }; // A/C 实验：问答里的话题目录行
        // 任务 12：设置面板的「－」「＋」只有一个符号，用大一号的字（44）才醒目。
        // RAGFlow 接入：改地址的数字键（0～9、.、:）同样只有一个符号，也用 44。
        static readonly string[] SymbolButtons = new[] { "NarrationMinusButton", "NarrationPlusButton", "EffectsMinusButton", "EffectsPlusButton" }
            .Concat(ApplyQaPanel.KeyLabels.Select(ApplyQaPanel.KeyName))
            .Concat(ApplyResearchUI.KeyNames).ToArray(); // A/C 实验：开始页的数字键
        public const float SymbolLabelSize = 44f;
        // 任务 9：答题选项的文字 ≥ 36 号（路线任务 9）；右边留出 ✓ / ✗ 图标的位置。
        public const float OptionLabelSize = 36f;
        static readonly Vector4 OptionLabelMargin = new Vector4(28f, 0f, 76f, 0f);

        // 面板底图。Modal = 全屏模态层，要保留 raycastTarget 挡住下层的按钮；其余底图是装饰，关掉 raycastTarget。
        enum Skin { Glass, GlassModal, SolidModal, Card, Header, Hidden, Input }
        static readonly Dictionary<string, Skin> Panels = new Dictionary<string, Skin>
        {
            { "TopStatusBar", Skin.Glass },
            { "BottomNav", Skin.Glass },
            { "Question", Skin.Hidden },           // 任务 4 起是问答面板的根物体；叮东对话问答（2026-10-25）起不要底板（对话时只有气泡和叮东）
            { "TextCard", Skin.Card },
            { "AssistantHeader", Skin.Header },
            { "QuizChallengeRoot", Skin.GlassModal },
            { "QuizQuestionArea", Skin.Hidden },   // 与 QuizChallengeRoot 同样大小，底图重复
            { "SuccessPanel", Skin.Hidden },       // 同上
            { "ResultPanel", Skin.Hidden },        // 任务 9 起是选项右侧的结果卡片的容器，不再盖住题目和选项
            { "ExplanationCard", Skin.Card },
            { "PlayMediaPanel", Skin.Hidden },     // 与里面的按钮同样大小
            { "VideoPanel", Skin.GlassModal },
            { "GalleryInfoCard", Skin.Card },
            { "QuestionInput", Skin.Input },
            { "NarrationPanel", Skin.GlassModal }, // 任务 5 的讲解面板
            { "SubtitleCard", Skin.Card },
            { "LandmarkDetailPanel", Skin.GlassModal }, // 任务 6 的地标详情面板
            { "DetailCard", Skin.Card },
            // 任务 8：新手引导、进度、完成总结是模态面板；到访提示、寻找提示不挡射线
            { "OnboardingPanel", Skin.GlassModal },
            { "OnboardingArt", Skin.Card },
            { "ProgressPanel", Skin.GlassModal },
            { "ProgressCard1", Skin.Card }, { "ProgressCard2", Skin.Card }, { "ProgressCard3", Skin.Card }, { "ProgressCard4", Skin.Card },
            { "RouteRow1", Skin.Card }, { "RouteRow2", Skin.Card }, { "RouteRow3", Skin.Card }, { "RouteRow4", Skin.Card },
            { "TourSummaryPanel", Skin.GlassModal },
            { "SummaryStat1", Skin.Card }, { "SummaryStat2", Skin.Card }, { "SummaryStat3", Skin.Card },
            { "VisitToastCard", Skin.Glass },
            { "SearchHintCard", Skin.Glass },
            // 任务 12：设置面板（模态）和 6 行卡片
            { "SettingsPanel", Skin.GlassModal },
            { "SettingsRow1", Skin.Card }, { "SettingsRow2", Skin.Card }, { "SettingsRow3", Skin.Card },
            { "SettingsRow4", Skin.Card }, { "SettingsRow5", Skin.Card }, { "SettingsRow6", Skin.Card },
            // A/C 实验（2026-10-16）：开始页（启动时只有它，非模态）、编号框、设置面板的「结束参观」一行
            { ApplyResearchUI.StartPanelName, Skin.Glass },
            { ApplyResearchUI.CodeBoxName, Skin.Input },
            { ApplyResearchUI.StatusStripName, Skin.Card }, // 阶段 7：开始页底部状态条
            { ApplyResearchUI.EndTourRowName, Skin.Card },
            { ApplyResearchUI.InvitationCardName, Skin.Glass }, // 邀请卡、限制提示条（仅 C 组，非模态）
            { ApplyResearchUI.LimitBarName, Skin.Glass },
            { ApplyResearchUI.PracticePickerCardName, Skin.Glass }, // 任务 13：练习点选择卡（与地点选择卡同样式）
            { "ExhibitPanel", Skin.GlassModal }, // 地标互动展品（2026-10-19）：展台面板
        };

        // 用 SetActive 开关的模态面板：加上淡入。
        static readonly string[] AnimatedPanels = { "Question", "QuizChallengeRoot", "VideoPanel", "NarrationPanel", "LandmarkDetailPanel",
            "OnboardingPanel", "ProgressPanel", "TourSummaryPanel", // 后三个：任务 8
            "SettingsPanel", // 任务 12
            "ExhibitPanel" }; // 地标互动展品（2026-10-19）

        /// <summary>全屏模态面板：底图保留 raycastTarget，用来挡住下层的按钮。</summary>
        public static bool IsModalPanel(string name)
        {
            Skin skin;
            return Panels.TryGetValue(name, out skin) && (skin == Skin.GlassModal || skin == Skin.SolidModal);
        }

        public static IEnumerable<string> AnimatedPanelNames { get { return AnimatedPanels; } }

        [MenuItem("SRTP/UI 主题/套用四牌楼主题")]
        public static void ApplyMenu()
        {
            Debug.Log("[ApplyTourTheme]\n" + Apply());
        }

        [MenuItem("SRTP/UI 主题/准备主题资源（贴图、图标、字体、主题文件）")]
        public static void EnsureAssetsMenu()
        {
            var log = new StringBuilder();
            EnsureAssets(log);
            Debug.Log("[ApplyTourTheme]\n" + log);
        }

        /// <summary>给当前场景唯一的 Canvas 套用主题，返回改动摘要。场景只标记为已修改，不自动保存。</summary>
        public static string Apply()
        {
            var log = new StringBuilder();
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Play Mode 下不执行：改动不会保存。";
            var canvases = UnityEngine.Object.FindObjectsOfType<Canvas>(true);
            if (canvases.Length != 1) return "场景里的 Canvas 数量是 " + canvases.Length + "，应为 1，未执行。";
            var canvas = canvases[0];
            var theme = EnsureAssets(log);

            Undo.SetCurrentGroupName(UndoName);
            int group = Undo.GetCurrentGroup();

            var buttons = canvas.GetComponentsInChildren<Button>(true);
            foreach (var button in buttons) StyleButton(button, theme, buttons, log);
            foreach (var pair in Panels)
            {
                var target = FindUnder(canvas.transform, pair.Key);
                if (target == null) { log.AppendLine("WARN 找不到面板 " + pair.Key); continue; }
                StylePanel(target, pair.Value, theme);
            }
            StyleTexts(canvas, theme);
            int decorative = DisableDecorativeRaycasts(canvas);
            foreach (string name in AnimatedPanels)
            {
                var target = FindUnder(canvas.transform, name);
                if (target != null) EnsurePanelAnimator(target.gameObject, theme);
            }

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
            log.AppendLine("按钮 " + buttons.Length + " 个，面板 " + Panels.Count + " 个，关闭 raycastTarget 的装饰图形 " + decorative + " 个。");
            return log.ToString();
        }

        /// <summary>追问卡换一个（2026-10-28）：只给 root 下的按钮套主题（与 Apply 里的按钮规则相同，相邻按钮按整个 Canvas 算）。</summary>
        public static string StyleButtonsUnder(Transform root)
        {
            var log = new StringBuilder();
            var canvas = root != null ? root.GetComponentInParent<Canvas>(true) : null;
            if (canvas == null) return "没有 Canvas，未套主题。\n";
            var theme = EnsureAssets(log);
            var all = canvas.GetComponentsInChildren<Button>(true);
            var mine = root.GetComponentsInChildren<Button>(true);
            foreach (var button in mine) StyleButton(button, theme, all, log);
            log.AppendLine("套主题：" + root.name + " 下按钮 " + mine.Length + " 个。");
            return log.ToString();
        }

        // ---------------------------------------------------------------- 按钮

        /// <summary>叮东对话问答（2026-10-25）：正圆按钮（底部「菜单」和它的「✕」）。不按最小尺寸加宽，圆角取直径的一半，文字 RoundLabelSize。</summary>
        public static readonly string[] RoundButtons = { "MenuButton", "MenuClose" };
        public const float RoundLabelSize = 22f;
        /// <summary>叮东对话问答：回答气泡里的小按钮（翻页、停止 / 朗读、「再试一次」）。不按最小尺寸加宽，文字 CompactLabelSize。</summary>
        public static readonly string[] CompactButtons = { "QAPrevButton", "QANextButton", "QASpeechButton", "QARetryButton" };
        public const float CompactLabelSize = 24f;

        static void StyleButton(Button button, UITheme theme, Button[] all, StringBuilder log)
        {
            bool primary = PrimaryButtons.Contains(button.name);
            bool round = RoundButtons.Contains(button.name);
            bool compact = CompactButtons.Contains(button.name);
            var colors = primary ? theme.primaryButton : theme.secondaryButton;

            var rect = (RectTransform)button.transform;
            Vector2 size = rect.rect.size;
            Vector2 wanted = size;
            if (!round && !compact && wanted.y < theme.minButtonHeight) wanted.y = theme.minButtonHeight;
            if (!round && !compact && wanted.x < theme.minButtonWidth)
            {
                // 加宽只在不挤到同级按钮时做；挤得到的留给任务 4 的布局处理。
                if (GapToSiblings(rect, new Vector2(theme.minButtonWidth, wanted.y), all) >= theme.minButtonGap) wanted.x = theme.minButtonWidth;
                else log.AppendLine("INFO " + button.name + " 宽 " + size.x.ToString("0") + " 小于 " + theme.minButtonWidth + "，加宽会挤到相邻按钮，保持不变（留给任务 4）。");
            }
            if (wanted != size)
            {
                Undo.RecordObject(rect, UndoName);
                rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, wanted.x);
                rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, wanted.y);
                log.AppendLine("INFO " + button.name + " 尺寸 " + size.x.ToString("0") + "x" + size.y.ToString("0") + " → " + wanted.x.ToString("0") + "x" + wanted.y.ToString("0"));
            }

            var image = button.targetGraphic as Image;
            if (image == null) image = button.GetComponent<Image>();
            if (image != null)
            {
                Undo.RecordObject(image, UndoName);
                image.sprite = theme.roundSprite;
                image.type = Image.Type.Sliced;
                image.fillCenter = true;
                image.pixelsPerUnitMultiplier = round ? RoundMultiplier(Mathf.Min(size.x, size.y)) : 1f;
                image.color = Color.white; // 颜色由 Button 的四态 ColorTint 给出
                image.raycastTarget = true;
                image.enabled = true;
            }

            Undo.RecordObject(button, UndoName);
            button.transition = Selectable.Transition.ColorTint;
            if (image != null) button.targetGraphic = image;
            var block = button.colors;
            block.normalColor = colors.normal;
            block.highlightedColor = colors.hover;
            block.pressedColor = colors.pressed;
            block.selectedColor = colors.normal; // 点过之后保持"已选中"不应该看起来像悬停
            block.disabledColor = colors.disabled;
            block.colorMultiplier = 1f;
            block.fadeDuration = theme.buttonFadeDuration;
            button.colors = block;

            SetEffects(button.gameObject, false, true);

            foreach (var label in button.GetComponentsInChildren<TMP_Text>(true))
            {
                if (CardButtons.Contains(button.name)) break;
                Undo.RecordObject(label, UndoName);
                if (theme.bodyFont != null) label.font = theme.bodyFont;
                label.enableAutoSizing = false;
                bool left = LeftAlignedButtons.Contains(button.name);
                label.fontSize = left ? OptionLabelSize : round ? RoundLabelSize : compact ? CompactLabelSize : SymbolButtons.Contains(button.name) ? SymbolLabelSize : theme.buttonLabelSize;
                label.fontStyle = FontStyles.Bold;
                label.color = colors.label;
                label.raycastTarget = false;
                label.alignment = left ? TextAlignmentOptions.MidlineLeft : TextAlignmentOptions.Center;
                // 带图标的按钮（导航按钮、讲解面板的播放和重播）：文字框只占图标右边的一块，不再留边距。
                bool hasIcon = button.transform.Find("Icon") != null;
                label.margin = left ? OptionLabelMargin : hasIcon ? Vector4.zero : new Vector4(12f, 0f, 12f, 0f);
                label.enableWordWrapping = left;
                label.overflowMode = TextOverflowModes.Overflow;
            }

            var feedback = button.GetComponent<UIFeedback>();
            if (feedback == null) feedback = Undo.AddComponent<UIFeedback>(button.gameObject);
            Undo.RecordObject(feedback, UndoName);
            feedback.theme = theme;
            feedback.scaleOnHover = true;
            feedback.clickClipOverride = BackButtons.Contains(button.name) ? theme.backClip : null;
            feedback.enabled = true;

            // 缩放二选一：由 UIFeedback 负责，旧组件停用（不删除）。
            var legacy = button.GetComponent<ImmersiveUIButton>();
            if (legacy != null && legacy.enabled)
            {
                Undo.RecordObject(legacy, UndoName);
                legacy.enabled = false;
            }
        }

        /// <summary>把按钮改成 size 之后，与同一父物体下其他按钮之间的最小间距（重叠时为负）。</summary>
        static float GapToSiblings(RectTransform rect, Vector2 size, Button[] all)
        {
            float gap = float.MaxValue;
            Vector2 center = rect.localPosition + (Vector3)Vector2.Scale(size, new Vector2(0.5f, 0.5f) - rect.pivot);
            var mine = new Rect(center - size / 2f, size);
            foreach (var other in all)
            {
                var otherRect = (RectTransform)other.transform;
                if (otherRect == rect || otherRect.parent != rect.parent) continue;
                Vector2 otherSize = otherRect.rect.size;
                Vector2 otherCenter = otherRect.localPosition + (Vector3)Vector2.Scale(otherSize, new Vector2(0.5f, 0.5f) - otherRect.pivot);
                var theirs = new Rect(otherCenter - otherSize / 2f, otherSize);
                float dx = Mathf.Max(theirs.xMin - mine.xMax, mine.xMin - theirs.xMax);
                float dy = Mathf.Max(theirs.yMin - mine.yMax, mine.yMin - theirs.yMax);
                gap = Mathf.Min(gap, Mathf.Max(dx, dy));
            }
            return gap;
        }

        // ---------------------------------------------------------------- 面板

        static void StylePanel(Transform target, Skin skin, UITheme theme)
        {
            var image = target.GetComponent<Image>();
            if (image == null) return;
            Undo.RecordObject(image, UndoName);
            image.type = Image.Type.Sliced;
            image.fillCenter = true;
            image.pixelsPerUnitMultiplier = 1f;
            image.enabled = skin != Skin.Hidden;
            switch (skin)
            {
                case Skin.Glass:
                case Skin.GlassModal:
                    image.sprite = theme.panelSprite;
                    image.color = Color.white; // 颜色和金色细边已经画在贴图里
                    break;
                case Skin.SolidModal:
                    image.sprite = theme.panelSolidSprite;
                    image.color = Color.white;
                    break;
                case Skin.Card:
                    image.sprite = theme.roundSprite;
                    image.color = theme.cardColor;
                    break;
                case Skin.Header:
                    image.sprite = theme.headerSprite;
                    image.color = theme.accentColor;
                    break;
                case Skin.Input:
                    image.sprite = theme.roundSprite;
                    image.color = theme.inputColor;
                    break;
            }
            image.raycastTarget = skin == Skin.GlassModal || skin == Skin.SolidModal || skin == Skin.Input;
            SetEffects(target.gameObject, false, false);

            if (skin == Skin.Input)
            {
                var input = target.GetComponent<TMP_InputField>();
                if (input == null) return;
                Undo.RecordObject(input, UndoName);
                input.pointSize = theme.bodySize;
                input.caretColor = theme.inputTextColor;
                input.customCaretColor = true;
                input.selectionColor = new Color(theme.accentColor.r, theme.accentColor.g, theme.accentColor.b, 0.45f);
                SetText(input.textComponent, theme.bodyFont, theme.bodySize, theme.inputTextColor, FontStyles.Normal);
                SetText(input.placeholder as TMP_Text, theme.bodyFont, theme.bodySize, theme.placeholderColor, FontStyles.Normal);
            }
        }

        /// <summary>旧主题留下的 Outline / Shadow：描边一律停用（圆角贴图自带边），阴影只给按钮保留。</summary>
        static void SetEffects(GameObject go, bool outline, bool shadow)
        {
            foreach (var effect in go.GetComponents<Shadow>())
            {
                bool isOutline = effect is Outline;
                bool wanted = isOutline ? outline : shadow;
                Undo.RecordObject(effect, UndoName);
                effect.enabled = wanted;
                if (!isOutline && wanted)
                {
                    effect.effectColor = new Color(0f, 0f, 0f, 0.35f);
                    effect.effectDistance = new Vector2(0f, -4f);
                    effect.useGraphicAlpha = true;
                }
            }
        }

        static void EnsurePanelAnimator(GameObject panel, UITheme theme)
        {
            if (panel.GetComponent<CanvasGroup>() == null) Undo.AddComponent<CanvasGroup>(panel);
            var animator = panel.GetComponent<UIPanelAnimator>();
            if (animator == null) animator = Undo.AddComponent<UIPanelAnimator>(panel);
            Undo.RecordObject(animator, UndoName);
            animator.theme = theme;
            animator.fadeInOnEnable = true;
            animator.playSounds = false;
        }

        // ---------------------------------------------------------------- 文字

        static void StyleTexts(Canvas canvas, UITheme theme)
        {
            var titleFont = theme.titleFont != null ? theme.titleFont : theme.bodyFont;

            // 当前地点：任务 4 起放在顶部状态条里，有底板，用标题字体的默认材质（不带描边）。
            var location = FindText(canvas, "Location_Intro");
            if (location != null)
            {
                SetText(location, titleFont, 36f, theme.textColor, FontStyles.Normal);
                location.enableAutoSizing = true;
                location.fontSizeMin = theme.bodySize;
                location.fontSizeMax = 36f;
                if (theme.titleFont != null) location.fontSharedMaterial = theme.titleFont.material;
            }

            var header = FindUnder(canvas.transform, "AssistantHeader");
            var headerLabel = header != null ? header.GetComponentInChildren<TMP_Text>(true) : null;
            if (headerLabel != null) SetText(headerLabel, titleFont, theme.bodySize, theme.onAccentTextColor, FontStyles.Normal);

            // 任务 9：结算页的成绩一行（「四牌楼大门：答对 3 / 4 题」）改用正文字体，标题「挑战完成」另用宋体。
            var success = FindText(canvas, "SuccessText");
            if (success != null) SetText(success, theme.bodyFont, 36f, theme.textColor, FontStyles.Normal);

            var question = FindText(canvas, "QuestionText");
            if (question != null)
            {
                SetText(question, theme.bodyFont, theme.subtitleSize, theme.textColor, FontStyles.Bold);
                question.enableAutoSizing = true;
                question.fontSizeMin = theme.bodySize;
                question.fontSizeMax = theme.titleSize;
            }

            // 正文和状态文字：任务 4 调整布局后统一到 32 号。
            SetText(FindText(canvas, "ExplanationText"), theme.bodyFont, theme.bodySize, theme.textColor, FontStyles.Normal);
            SetText(FindText(canvas, "ProgressText"), theme.bodyFont, theme.bodySize, theme.accentColor, FontStyles.Bold);
            var status = FindText(canvas, "VoiceStatusText");
            if (status != null)
            {
                SetText(status, theme.bodyFont, theme.bodySize, theme.secondaryTextColor, FontStyles.Normal);
                status.enableWordWrapping = false;
                // 识别中的文字可能很长，只占一行。不用 Ellipsis：Full 里没有省略号，TMP 会为它另建一个后备字体的子网格。
                status.overflowMode = TextOverflowModes.Truncate;
            }
            // 回答的长度不确定，界面又不能滚动：默认 32 号，放不下时缩到 24 号（任务 11 再做翻页）。
            var answer = FindText(canvas, "AnswerText");
            if (answer != null)
            {
                SetText(answer, theme.bodyFont, theme.bodySize, theme.textColor, FontStyles.Normal);
                answer.enableAutoSizing = true;
                answer.fontSizeMin = 24f;
                answer.fontSizeMax = theme.bodySize;
            }
        }

        static void SetText(TMP_Text text, TMP_FontAsset font, float size, Color color, FontStyles style)
        {
            if (text == null) return;
            Undo.RecordObject(text, UndoName);
            if (font != null && text.font != font) text.font = font; // 换字体时 TMP 会同时换成该字体的默认材质
            text.enableAutoSizing = false;
            text.fontSize = size;
            text.color = color;
            text.fontStyle = style;
        }

        static void SetColor(TMP_Text text, Color color)
        {
            if (text == null) return;
            Undo.RecordObject(text, UndoName);
            text.color = color;
        }

        /// <summary>
        /// 装饰性的图形不接收射线。保留 raycastTarget 的只有：按钮和输入框的底图、全屏模态面板的底图。
        /// </summary>
        static int DisableDecorativeRaycasts(Canvas canvas)
        {
            var keep = new HashSet<Graphic>();
            foreach (var selectable in canvas.GetComponentsInChildren<Selectable>(true))
                if (selectable.targetGraphic != null) keep.Add(selectable.targetGraphic);
            foreach (var pair in Panels)
            {
                if (pair.Value != Skin.GlassModal && pair.Value != Skin.SolidModal) continue;
                var target = FindUnder(canvas.transform, pair.Key);
                var graphic = target != null ? target.GetComponent<Graphic>() : null;
                if (graphic != null) keep.Add(graphic);
            }

            int count = 0;
            foreach (var graphic in canvas.GetComponentsInChildren<Graphic>(true))
            {
                if (keep.Contains(graphic) || !graphic.raycastTarget) continue;
                Undo.RecordObject(graphic, UndoName);
                graphic.raycastTarget = false;
                count++;
            }
            return count;
        }

        static TMP_Text FindText(Canvas canvas, string name)
        {
            var target = FindUnder(canvas.transform, name);
            return target != null ? target.GetComponent<TMP_Text>() : null;
        }

        static Transform FindUnder(Transform root, string name)
        {
            return root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
        }

        // ---------------------------------------------------------------- 资源

        /// <summary>
        /// 设置贴图和图标的导入参数，生成标题字体，创建或补全主题文件。可以重复执行：
        /// 主题文件里已经填好的引用和数值不会被覆盖。
        /// </summary>
        public static UITheme EnsureAssets(StringBuilder log)
        {
            ImportSprite(Root + "/Sprites/tour_round_white.png", new Vector4(24, 24, 24, 24));
            ImportSprite(Root + "/Sprites/tour_round_ring.png", new Vector4(24, 24, 24, 24));
            ImportSprite(Root + "/Sprites/tour_header_top.png", new Vector4(32, 8, 32, 32)); // 左、下、右、上
            ImportSprite(Root + "/Sprites/tour_panel_glass.png", new Vector4(32, 32, 32, 32));
            ImportSprite(Root + "/Sprites/tour_panel_solid.png", new Vector4(32, 32, 32, 32));
            var iconPaths = Directory.Exists(Root + "/Icons")
                ? Directory.GetFiles(Root + "/Icons", "ic_*.png").Select(p => p.Replace('\\', '/')).OrderBy(p => p, StringComparer.Ordinal).ToArray()
                : new string[0];
            foreach (string path in iconPaths) ImportSprite(path, Vector4.zero);

            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ThemePath);
            if (theme == null)
            {
                theme = ScriptableObject.CreateInstance<UITheme>();
                AssetDatabase.CreateAsset(theme, ThemePath);
                log.AppendLine("创建主题文件 " + ThemePath);
            }

            if (theme.bodyFont == null) theme.bodyFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(BodyFontPath);
            var titleFont = EnsureTitleFont(theme.bodyFont, log);
            if (theme.titleFont == null) theme.titleFont = titleFont;
            if (theme.titleOutlineMaterial == null) theme.titleOutlineMaterial = EnsureTitleOutlineMaterial(titleFont, theme);

            if (theme.roundSprite == null) theme.roundSprite = LoadSprite("tour_round_white");
            if (theme.ringSprite == null) theme.ringSprite = LoadSprite("tour_round_ring");
            if (theme.headerSprite == null) theme.headerSprite = LoadSprite("tour_header_top");
            if (theme.panelSprite == null) theme.panelSprite = LoadSprite("tour_panel_glass");
            if (theme.panelSolidSprite == null) theme.panelSolidSprite = LoadSprite("tour_panel_solid");

            // 图标清单以目录里的文件为准；名字去掉前缀 ic_。
            theme.icons = iconPaths.Select(p => new UITheme.Icon
            {
                name = Path.GetFileNameWithoutExtension(p).Substring(3),
                sprite = AssetDatabase.LoadAssetAtPath<Sprite>(p),
            }).ToArray();

            if (theme.hoverClip == null) theme.hoverClip = LoadClip("tick_001");
            if (theme.clickClip == null) theme.clickClip = LoadClip("click_001");
            if (theme.backClip == null) theme.backClip = LoadClip("back_001");
            if (theme.successClip == null) theme.successClip = LoadClip("confirmation_001");
            if (theme.errorClip == null) theme.errorClip = LoadClip("error_004");
            if (theme.panelOpenClip == null) theme.panelOpenClip = LoadClip("open_001");
            if (theme.panelCloseClip == null) theme.panelCloseClip = LoadClip("close_001");
            // 任务 6：识别到地标的提示音。比答对用的 confirmation_001 更亮、更长（约 1.2→3.6 kHz 上行，0.47 s），两者听得出区别。
            if (theme.targetFoundClip == null) theme.targetFoundClip = LoadClip("confirmation_002");

            EditorUtility.SetDirty(theme);
            AssetDatabase.SaveAssets();

            var missing = new List<string>();
            if (theme.bodyFont == null) missing.Add("bodyFont");
            if (theme.titleFont == null) missing.Add("titleFont（没有思源宋体时标题用 Full）");
            if (theme.roundSprite == null || theme.panelSprite == null || theme.panelSolidSprite == null || theme.headerSprite == null) missing.Add("贴图");
            if (theme.hoverClip == null || theme.clickClip == null) missing.Add("音效");
            log.AppendLine("主题资源：图标 " + theme.icons.Length + " 个" + (missing.Count == 0 ? "，全部就绪。" : "；缺少：" + string.Join("、", missing)));
            return theme;
        }

        static Sprite LoadSprite(string name) { return AssetDatabase.LoadAssetAtPath<Sprite>(Root + "/Sprites/" + name + ".png"); }
        static AudioClip LoadClip(string name) { return AssetDatabase.LoadAssetAtPath<AudioClip>(SoundRoot + name + ".ogg"); }

        static void ImportSprite(string path, Vector4 border)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return;
            bool changed = false;
            if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; changed = true; }
            if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; changed = true; }
            if (importer.spriteBorder != border) { importer.spriteBorder = border; changed = true; }
            if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; changed = true; }
            if (!importer.mipmapEnabled) { importer.mipmapEnabled = true; changed = true; } // 世界空间的界面离得远，开 mipmap 减少闪烁
            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; changed = true; }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; changed = true; }
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            if (settings.spriteMeshType != SpriteMeshType.FullRect) { settings.spriteMeshType = SpriteMeshType.FullRect; importer.SetTextureSettings(settings); changed = true; }
            if (changed) importer.SaveAndReimport();
        }

        /// <summary>
        /// 标题字体：思源宋体 Bold 的静态子集，只含 TitlePhrases 和 ASCII，后备字体是 Full。
        /// 字体文件不存在时返回 null（标题改用 Full）。已有的字体资源字符齐全时不重建，保持 GUID 不变。
        /// </summary>
        static TMP_FontAsset EnsureTitleFont(TMP_FontAsset fallback, StringBuilder log)
        {
            var source = AssetDatabase.LoadAssetAtPath<Font>(SerifSourcePath);
            var asset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TitleFontPath);
            if (source == null)
            {
                if (asset == null) log.AppendLine("INFO 没有找到 " + SerifSourcePath + "，标题使用 Full。");
                return asset;
            }

            var characters = new StringBuilder();
            for (char c = ' '; c <= '~'; c++) characters.Append(c);
            characters.Append(TitlePhrases);
            string wanted = new string(characters.ToString().Distinct().ToArray());

            if (asset != null && asset.HasCharacters(wanted)) return asset;

            if (asset == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(TitleFontPath));
                asset = TMP_FontAsset.CreateFontAsset(source, 44, 5, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, false);
                AssetDatabase.CreateAsset(asset, TitleFontPath);
                asset.material.name = "TourTitleSerif SDF Material";
                asset.atlasTexture.name = "TourTitleSerif SDF Atlas";
                AssetDatabase.AddObjectToAsset(asset.material, asset);
                AssetDatabase.AddObjectToAsset(asset.atlasTexture, asset);
            }
            else
            {
                asset.atlasPopulationMode = AtlasPopulationMode.Dynamic; // 编辑器里会从保存的引用取回字体文件
            }

            string missing;
            asset.TryAddCharacters(wanted, out missing);
            // 改成静态：不再引用 24 MB 的字体文件，安装包里只带图集。
            asset.atlasPopulationMode = AtlasPopulationMode.Static;
            if (fallback != null) asset.fallbackFontAssetTable = new List<TMP_FontAsset> { fallback };
            EditorUtility.SetDirty(asset);
            EditorUtility.SetDirty(asset.material);
            EditorUtility.SetDirty(asset.atlasTexture);
            AssetDatabase.SaveAssets();
            log.AppendLine("生成标题字体 " + TitleFontPath + "：" + asset.characterTable.Count + " 个字符" + (string.IsNullOrEmpty(missing) ? "" : "，图集放不下：" + missing));
            return asset;
        }

        static Material EnsureTitleOutlineMaterial(TMP_FontAsset font, UITheme theme)
        {
            if (font == null) return null;
            var material = AssetDatabase.LoadAssetAtPath<Material>(TitleOutlineMaterialPath);
            if (material == null)
            {
                material = new Material(font.material) { name = "TourTitleSerif SDF - Outline" };
                AssetDatabase.CreateAsset(material, TitleOutlineMaterialPath);
            }
            material.shaderKeywords = font.material.shaderKeywords;
            ShaderUtilities.GetShaderPropertyIDs();
            material.EnableKeyword("OUTLINE_ON");
            material.SetColor(ShaderUtilities.ID_OutlineColor, new Color(theme.onAccentTextColor.r, theme.onAccentTextColor.g, theme.onAccentTextColor.b, 1f));
            material.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.25f);
            material.SetFloat(ShaderUtilities.ID_FaceDilate, 0.1f);
            ShaderUtilities.UpdateShaderRatios(material);
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
#endif
