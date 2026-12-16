#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SRTP.Tour.Research;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using static SRTP.Tour.Editor.ApplyTourLayout;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// A/C 实验系统（2026-10-16）的界面：把开始页、设置面板的「结束参观」、新手引导第 3 页等写进唯一的 Canvas，
    /// 并建场景根物体 TourResearch（ResearchFlow）。可以重复执行（已有的对象只更新位置、文字和接线）。
    /// 只在 Edit Mode 下执行，场景只标记为已修改，不自动保存。布局见 DevScreenshots/AC实验/草图/。
    /// </summary>
    public static class ApplyResearchUI
    {
        public const string StartPanelName = "ResearchStartPanel";
        public const string CodeBoxName = "ResearchCodeBox";
        public const string StatusStripName = "StartStatusStrip";
        public const string EndTourRowName = "SettingsRowEndTour";
        public const string TourArtName = "ArtTourControls";
        public static readonly Vector2 StartPanelPosition = new Vector2(0f, -110f);
        public static readonly Vector2 StartPanelSize = new Vector2(1100f, 1040f); // 任务 9：底部多一行导出命令；阶段 7：编号核对结果 + 底部状态条；A/B/C：三个条件 + 同意行 + 练习按钮
        /// <summary>开始页底部的说明（上线前清理 2026-10-19：去掉导出命令，导出步骤见交付文档 5.4）。</summary>
        public const string StartFooterText = "结束参观：在「设置」里点「结束参观」，要再确认一次";

        static readonly float[] KeyX = { -456f, -280f, -104f };
        static readonly float[] KeyY = { 240f, 160f, 80f, 0f };
        static readonly string[,] KeyLayout = { { "1", "2", "3" }, { "4", "5", "6" }, { "7", "8", "9" }, { "清空", "0", "退格" } };

        /// <summary>数字键的物体名（主题工具按这些名字用 44 号字）。</summary>
        public static IEnumerable<string> KeyNames
        {
            get { for (int d = 0; d <= 9; d++) yield return "ResearchKey" + d; }
        }

        // 新手引导第 3 页（用户 2026-10-16 确认的文案）
        // A/B/C 新手引导（任务 14，方案 §10、草图 ⑨；文案待用户确认）
        public const string TourPageTitle = "提问和停止";
        public const string TourPageLine1 = "在「问答」里可以直接提问，也可以用语音输入";
        public const string TourPageLine2 = "到站可选「停止讲解」，「不用了」会继续播放";
        public const string NarrationPageTitle = "讲解和停止";
        public const string NarrationPageLine1 = "到了地点会先播放讲解，「讲解」里可以暂停、继续和重播";
        public const string NarrationPageLine2 = "到站可选「停止讲解」，「不用了」会继续播放";
        public const string CardPageTitle = "推荐问题卡";
        public const string CardPageLine1 = "听完讲解或回答后，可能出现一张推荐问题的卡片";
        public const string CardPageLine2 = "点「问这个」就提问；不想要可以跳过、关闭或设为安静";
        public const string NavPageLineA = "点「菜单」：讲解、详情、挑战、影像、互动、进度、设置"; // 2026-10-19 加「互动」
        public const string NarrationArtName = "ArtNarrationStop", CardArtName = "ArtRecommendCard", NavArtAName = "ArtNavA";
        // B 组详情资料卡（2026-10-28，设计 §3.2）：B、C、普通导览新手引导的最后一页
        public const string DetailPageTitle = "看详情资料";
        public const string DetailPageLine1 = "点「菜单」里的「详情」，先选一个类目";
        public const string DetailPageLine2 = "看完一类，点「返回类目」再换一类"; // 4 个类目名在示意图上（原稿一行放不下）
        public const string DetailArtName = "ArtDetailCards";
        static readonly string[,] DetailTiles = { { "history", "历史沿革" }, { "account_balance", "建筑特色" }, { "people", "人物与故事" }, { "place", "今天的它" } };
        static readonly string[,] NavTilesA =
        {
            { "record_voice_over", "讲解" }, { "menu_book", "详情" }, { "emoji_events", "挑战" }, { "movie", "影像" }, { "touch_app", "互动" }, { "flag", "进度" }, { "settings", "设置" },
        };

        /// <summary>追问卡换一个（2026-10-28）：只重建推荐问题卡（BuildInvitationUI，可重复运行），不动开始页和其他研究界面。</summary>
        [MenuItem("SRTP/A-C 实验/只重建推荐问题卡")]
        public static void ApplyInvitationCardMenu()
        {
            Debug.Log("[ApplyResearchUI]\n" + ApplyInvitationCard());
        }

        public static string ApplyInvitationCard()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Play Mode 下不执行：改动不会保存。";
            var canvases = Object.FindObjectsOfType<Canvas>(true);
            if (canvases.Length != 1) return "场景里的 Canvas 数量是 " + canvases.Length + "，应为 1，未执行。";
            var log = new StringBuilder();
            var theme = ApplyTourTheme.EnsureAssets(log);
            Undo.SetCurrentGroupName(UndoName);
            int group = Undo.GetCurrentGroup();
            BuildInvitationUI(canvases[0].transform, theme, log);
            // 套用研究界面时最后会跑整套主题；这里只给重建的两块（推荐问题卡、限制提示条）的按钮套主题，不动对话和菜单的布局
            foreach (var name in new[] { "InvitationCard", "InvitationLimit" })
            {
                var t = canvases[0].transform.Find(name);
                if (t != null) log.Append(ApplyTourTheme.StyleButtonsUnder(t));
            }
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(canvases[0].gameObject.scene);
            return log.ToString();
        }

        /// <summary>B 组详情资料卡（2026-10-28）：只重建新手引导的按组页（BuildOnboardingPage，可重复运行），不动开始页和其他研究界面。</summary>
        [MenuItem("SRTP/A-C 实验/只重建新手引导的按组页")]
        public static void ApplyOnboardingPagesMenu()
        {
            Debug.Log("[ApplyResearchUI]\n" + ApplyOnboardingPages());
        }

        public static string ApplyOnboardingPages()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Play Mode 下不执行：改动不会保存。";
            var canvases = Object.FindObjectsOfType<Canvas>(true);
            if (canvases.Length != 1) return "场景里的 Canvas 数量是 " + canvases.Length + "，应为 1，未执行。";
            var log = new StringBuilder();
            var theme = ApplyTourTheme.EnsureAssets(log);
            Undo.SetCurrentGroupName(UndoName);
            int group = Undo.GetCurrentGroup();
            BuildOnboardingPage(canvases[0].transform, theme, log);
            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(canvases[0].gameObject.scene);
            return log.ToString();
        }

        [MenuItem("SRTP/A-C 实验/套用研究界面")]
        public static void ApplyMenu()
        {
            Debug.Log("[ApplyResearchUI]\n" + Apply());
        }

        public static string Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Play Mode 下不执行：改动不会保存。";
            var canvases = Object.FindObjectsOfType<Canvas>(true);
            if (canvases.Length != 1) return "场景里的 Canvas 数量是 " + canvases.Length + "，应为 1，未执行。";
            var canvas = canvases[0].transform;
            var log = new StringBuilder();
            var theme = ApplyTourTheme.EnsureAssets(log);
            var titleFont = theme.titleFont != null ? theme.titleFont : theme.bodyFont;

            Undo.SetCurrentGroupName(UndoName);
            int group = Undo.GetCurrentGroup();

            var root = EnsureRoot(canvas.gameObject.scene, "TourResearch", typeof(ResearchFlow), typeof(RegionController), typeof(NarrationTracker), typeof(SharedQaService), typeof(NarrationPauseCoordinator), typeof(AssistantSnapshot), typeof(FollowupClient), typeof(ActivityLogger));
            var snapshot = root.GetComponent<AssistantSnapshot>();
            Undo.RecordObject(snapshot, UndoName);
            snapshot.controller = Object.FindObjectsOfType<QAPanelController>(true).FirstOrDefault();
            var shared = root.GetComponent<SharedQaService>();
            Undo.RecordObject(shared, UndoName);
            shared.controller = Object.FindObjectsOfType<QAPanelController>(true).FirstOrDefault();
            shared.speech = Object.FindObjectsOfType<QAAnswerSpeech>(true).FirstOrDefault();
            var followup = root.GetComponent<FollowupClient>(); // A/B/C：C 组的 AI 追问客户端
            Undo.RecordObject(followup, UndoName);
            followup.controller = shared.controller;
            var flow = root.GetComponent<ResearchFlow>();
            BuildInvitationUI(canvas, theme, log); // 放在开始页之前建：开始页始终是 Canvas 的最后一个子物体
            var start = BuildStartPanel(canvas, theme, titleFont);
            Undo.RecordObject(flow, UndoName);
            flow.startPanel = start;
            flow.hideWhileStartPage = new[] { "TopStatusBar", "BottomNav", "HintText" }
                .Select(n => Find(canvas, n)).Where(t => t != null).Select(t => t.gameObject).ToArray();
            if (flow.hideWhileStartPage.Length != 3) log.AppendLine("WARN 开始页要隐藏的状态条 / 导航栏 / 提示栏没找全：" + flow.hideWhileStartPage.Length);
            flow.resumePrompt = Object.FindObjectsOfType<NarrationResumePrompt>(true).FirstOrDefault();
            if (flow.resumePrompt == null) log.AppendLine("WARN 找不到 NarrationResumePrompt。");
            var coordinator = root.GetComponent<NarrationPauseCoordinator>();
            Undo.RecordObject(coordinator, UndoName);
            coordinator.resumePrompt = flow.resumePrompt;
            var qaView = Object.FindObjectsOfType<QAPanelView>(true).FirstOrDefault();
            coordinator.voiceInput = qaView != null ? qaView.voiceInput : null;
            if (coordinator.voiceInput == null) log.AppendLine("WARN 找不到问答面板的语音输入（QALocalVoiceInput）。");

            BuildStatusBarButtons(canvas, theme, flow, log);
            RemoveQaTopics(log);
            BuildEndTourRow(canvas, theme, log);
            BuildOnboardingPage(canvas, theme, log);
            BuildPractice(canvas, theme, root.GetComponent<RegionController>(), log);
            KeepCanvasOrder(canvas, log);

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
            log.AppendLine(ApplyTourTheme.Apply());
            CheckGlyphs(canvas, theme, log);
            log.AppendLine("A/C 研究界面：TourResearch（会话、区域、讲解跟踪）、开始页、状态条「停止」「离开当前地点」、设置面板「结束参观」、新手引导第 3 页、邀请卡和限制提示条（仅 C 组）。");
            return log.ToString();
        }

        /// <summary>
        /// 地标互动展品（2026-10-19）：Canvas 直接子物体按这个先后排（决定绘制先后），开始页始终最后。
        /// ApplyTourLayout 会把 HintText、BottomNav 挪到最后，这里挪回研究界面的几个对象之前；只在顺序不对时才挪（SetSiblingIndex 不幂等）。
        /// </summary>
        public static readonly string[] CanvasOrder = { "HintText", "BottomNav", "InvitationCard", "InvitationLimit", "PracticePicker", StartPanelName };

        static void KeepCanvasOrder(Transform canvas, StringBuilder log)
        {
            Transform previous = null;
            foreach (var name in CanvasOrder)
            {
                var child = Find(canvas, name);
                if (child == null || child.parent != canvas) continue;
                if (previous != null && child.GetSiblingIndex() < previous.GetSiblingIndex())
                {
                    Undo.SetTransformParent(child, canvas, UndoName);
                    child.SetSiblingIndex(previous.GetSiblingIndex()); // 从前面挪到 previous 的位置：previous 前移一位，child 落在它后面
                    log.AppendLine("Canvas 顺序：把 " + name + " 挪到 " + previous.name + " 之后");
                }
                previous = child;
            }
            var startPanel = Find(canvas, StartPanelName);
            if (startPanel != null && startPanel.parent == canvas && startPanel.GetSiblingIndex() != canvas.childCount - 1) startPanel.SetAsLastSibling();
        }

        // ---------------------------------------------------------------- 开始页（草图 ①）

        static ResearchStartPanel BuildStartPanel(Transform canvas, UITheme theme, TMP_FontAsset titleFont)
        {
            var panel = Ensure(canvas, StartPanelName, typeof(Image));
            Place(panel, StartPanelPosition, StartPanelSize);
            var icon = Ensure(panel, "StartIcon", typeof(Image));
            Place(icon, new Vector2(-494f, 452f), new Vector2(52f, 52f));
            SetIcon(icon, theme, "lock", theme.accentColor);
            var title = Ensure(panel, "StartTitle", typeof(TextMeshProUGUI));
            Place(title, new Vector2(-328f, 452f), new Vector2(260f, 72f));
            SetLabel(title, titleFont, "开始参观", theme.titleSize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var subtitle = Ensure(panel, "StartSubtitle", typeof(TextMeshProUGUI));
            Place(subtitle, new Vector2(-58f, 448f), new Vector2(260f, 56f));
            SetLabel(subtitle, theme.bodyFont, "研究人员操作", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);

            // 左：参与者编号 + 数字键盘
            var codeLabel = Ensure(panel, "CodeLabel", typeof(TextMeshProUGUI));
            Place(codeLabel, new Vector2(-280f, 384f), new Vector2(512f, 44f));
            SetLabel(codeLabel, theme.bodyFont, "参与者编号", theme.bodySize, theme.accentColor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            var box = Ensure(panel, CodeBoxName, typeof(Image));
            Place(box, new Vector2(-280f, 324f), new Vector2(512f, 72f));
            var codeText = Ensure(box, "CodeText", typeof(TextMeshProUGUI));
            Stretch(codeText);
            SetLabel(codeText, theme.bodyFont, "P", 40f, theme.inputTextColor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            var codeTmp = codeText.GetComponent<TextMeshProUGUI>();
            Undo.RecordObject(codeTmp, UndoName);
            codeTmp.characterSpacing = 24f;
            codeTmp.margin = new Vector4(24f, 0f, 24f, 0f);

            var component = panel.GetComponent<ResearchStartPanel>();
            if (component == null) component = Undo.AddComponent<ResearchStartPanel>(panel.gameObject);
            var keys = new Button[10];
            Button backspace = null, clear = null;
            for (int r = 0; r < 4; r++)
                for (int c = 0; c < 3; c++)
                {
                    string label = KeyLayout[r, c];
                    var position = new Vector2(KeyX[c], KeyY[r]);
                    if (label == "清空")
                    {
                        clear = ApplyTourProgress.TextButton(panel, "ResearchKeyClear", position, new Vector2(160f, 64f), label, theme);
                        SetClick(clear, component.OnClear);
                    }
                    else if (label == "退格")
                    {
                        backspace = ApplyTourProgress.TextButton(panel, "ResearchKeyBackspace", position, new Vector2(160f, 64f), label, theme);
                        SetClick(backspace, component.OnBackspace);
                    }
                    else
                    {
                        int digit = int.Parse(label);
                        keys[digit] = ApplyTourProgress.TextButton(panel, "ResearchKey" + digit, position, new Vector2(160f, 64f), label, theme);
                        SetClick(keys[digit], component.OnKey, label);
                    }
                }

            // 右：条件 A / B / C（按分组表自动选，按钮只显示、不接点击）、额外内容保存、编号核对结果、开始、（练习，任务 13）、普通导览（草图 ①）
            var conditionLabel = Ensure(panel, "ConditionLabel", typeof(TextMeshProUGUI));
            Place(conditionLabel, new Vector2(290f, 384f), new Vector2(460f, 44f));
            SetLabel(conditionLabel, theme.bodyFont, "实验条件（按分组表自动选）", theme.bodySize, theme.accentColor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            var a = ApplyTourProgress.TextButton(panel, "ConditionAButton", new Vector2(108f, 324f), new Vector2(160f, 72f), "条件 A", theme);
            var bButton = ApplyTourProgress.TextButton(panel, "ConditionBButton", new Vector2(284f, 324f), new Vector2(160f, 72f), "条件 B", theme);
            var cButton = ApplyTourProgress.TextButton(panel, "ConditionCButton", new Vector2(460f, 324f), new Vector2(160f, 72f), "条件 C", theme);
            foreach (var shown in new[] { a, bButton, cButton })
            {
                Undo.RecordObject(shown, UndoName);
                ClearClicks(shown);
                shown.interactable = false;
            }
            var consentLabel = Ensure(panel, "ConsentLabel", typeof(TextMeshProUGUI));
            Place(consentLabel, new Vector2(290f, 258f), new Vector2(460f, 44f));
            SetLabel(consentLabel, theme.bodyFont, "额外内容保存（按知情同意书）", theme.bodySize, theme.accentColor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            var consentNo = ApplyTourProgress.TextButton(panel, "ConsentNoButton", new Vector2(172f, 202f), new Vector2(220f, 64f), "不同意", theme);
            SetClick(consentNo, component.OnConsentClicked, "0");
            var consentYes = ApplyTourProgress.TextButton(panel, "ConsentYesButton", new Vector2(408f, 202f), new Vector2(220f, 64f), "同意", theme);
            SetClick(consentYes, component.OnConsentClicked, "1");
            var check = Ensure(panel, "StartCheckText", typeof(TextMeshProUGUI));
            Place(check, new Vector2(290f, 112f), new Vector2(460f, 110f));
            SetLabel(check, theme.bodyFont, "输入编号后按分组表自动选条件", 26f, theme.secondaryTextColor, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            var checkTmp = check.GetComponent<TextMeshProUGUI>();
            Undo.RecordObject(checkTmp, UndoName);
            checkTmp.enableWordWrapping = true;
            var startButton = ApplyTourProgress.TextButton(panel, "StartSessionButton", new Vector2(290f, 6f), new Vector2(460f, 80f), "开始参观", theme);
            SetClick(startButton, component.OnStartClicked);
            // 任务 13：「开始练习」在「开始参观」和「普通导览」之间（练习点与四站无关，日志写到 research/practice/）
            var practiceButton = IconTextButton(panel, "StartPracticeButton", new Vector2(290f, -86f), new Vector2(460f, 64f), "school", "开始练习（不计入数据）", theme);
            SetClick(practiceButton, component.OnPracticeClicked);
            var demo = ApplyTourProgress.TextButton(panel, "DemoButton", new Vector2(290f, -170f), new Vector2(460f, 64f), "普通导览（演示，不记录）", theme);
            SetClick(demo, component.OnDemoClicked);

            // 下：整行状态条——问答服务器 +「重新检查」、话题内容、记录（阶段 7）
            var strip = Ensure(panel, StatusStripName, typeof(Image));
            Place(strip, new Vector2(0f, -320f), new Vector2(1052f, 196f));
            if (strip.GetSiblingIndex() != 0) strip.SetSiblingIndex(0); // 画在开始页其他内容的下面
            var server = Ensure(panel, "ServerStatusText", typeof(TextMeshProUGUI));
            Place(server, new Vector2(-106f, -262f), new Vector2(800f, 48f));
            SetLabel(server, theme.bodyFont, "问答服务器：检查中", 26f, theme.secondaryTextColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var serverTmp = server.GetComponent<TextMeshProUGUI>();
            Undo.RecordObject(serverTmp, UndoName);
            serverTmp.enableWordWrapping = false;
            serverTmp.richText = true;
            var recheck = ApplyTourProgress.TextButton(panel, "StartRecheckButton", new Vector2(416f, -262f), new Vector2(180f, 64f), "重新检查", theme);
            SetClick(recheck, component.OnRecheckClicked);
            var status = Ensure(panel, "StartStatusText", typeof(TextMeshProUGUI));
            Place(status, new Vector2(0f, -358f), new Vector2(1012f, 112f));
            SetLabel(status, theme.bodyFont, "追问助手：检查中", 26f, theme.accentColor, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            var statusTmp = status.GetComponent<TextMeshProUGUI>();
            Undo.RecordObject(statusTmp, UndoName);
            statusTmp.enableWordWrapping = true;
            var footer = Ensure(panel, "StartFooter", typeof(TextMeshProUGUI));
            Place(footer, new Vector2(0f, -466f), new Vector2(1052f, 64f));
            SetLabel(footer, theme.bodyFont, StartFooterText, 24f, theme.secondaryTextColor, TextAlignmentOptions.Center, FontStyles.Normal);

            Undo.RecordObject(component, UndoName);
            component.theme = theme;
            component.codeText = codeTmp;
            component.statusText = statusTmp;
            component.keyButtons = keys;
            component.backspaceButton = backspace;
            component.clearButton = clear;
            component.conditionAButton = a;
            component.conditionBButton = bButton;
            component.conditionCButton = cButton;
            component.consentNoButton = consentNo;
            component.consentYesButton = consentYes;
            component.startButton = startButton;
            component.practiceButton = practiceButton;
            component.demoButton = demo;
            component.checkText = checkTmp;
            component.serverText = serverTmp;
            component.recheckButton = recheck;
            component.controller = Object.FindObjectsOfType<QAPanelController>(true).FirstOrDefault();
            if (panel.GetSiblingIndex() != canvas.childCount - 1) panel.SetAsLastSibling(); // 画在最上层
            SetActive(panel.gameObject, false); // 由 ResearchFlow 在启动时打开
            return component;
        }

        // ---------------------------------------------------------------- 推荐问题卡、限制提示条（A/B/C 草图 ④⑤⑥⑦，仅 C 组）

        public const string InvitationCardName = "InvitationCardPanel";
        public const string LimitBarName = "InvitationLimitBar";
        public static readonly Vector2 InvitationCardPosition = InvitationCard.MainPosition;
        public static readonly Vector2 InvitationCardSize = InvitationCard.MainSize;
        public static readonly Vector2 LimitBarPosition = new Vector2(0f, -380f);

        static void BuildInvitationUI(Transform canvas, UITheme theme, StringBuilder log)
        {
            // 根物体常开（挂 InvitationCard），在画布中心；卡片底板 frame 由它按内容和位置摆（主界面 / 问答面板下方）。
            var root = Ensure(canvas, "InvitationCard");
            Place(root, Vector2.zero, InvitationCardSize);
            var component = root.GetComponent<InvitationCard>();
            if (component == null) component = Undo.AddComponent<InvitationCard>(root.gameObject);
            var card = Ensure(root, InvitationCardName, typeof(Image), typeof(CanvasGroup));
            Place(card, InvitationCardPosition, InvitationCardSize);
            var group = card.GetComponent<CanvasGroup>();
            Undo.RecordObject(group, UndoName);
            group.interactable = true;
            group.blocksRaycasts = true;
            group.alpha = 1f;
            // 旧卡片（A/C 时期）的「换个角度」删掉
            var angle = card.Find("InviteAngleButton");
            if (angle != null)
            {
                Undo.DestroyObjectImmediate(angle.gameObject);
                log.AppendLine("删掉旧卡片的 InviteAngleButton");
            }
            var icon = Ensure(card, "InviteIcon", typeof(Image));
            Place(icon, new Vector2(-478f, 82f), new Vector2(44f, 44f));
            SetIcon(icon, theme, "explore", theme.accentColor);
            var tag = Ensure(card, "InviteTag", typeof(Image));
            Place(tag, new Vector2(-440f, 82f), new Vector2(120f, 44f));
            var tagImage = tag.GetComponent<Image>();
            Undo.RecordObject(tagImage, UndoName);
            tagImage.sprite = theme.roundSprite; // 金底深字的小标签（草图 ⑤⑥⑦）
            tagImage.type = Image.Type.Sliced;
            tagImage.color = theme.accentColor;
            tagImage.raycastTarget = false;
            var tagLabel = Ensure(tag, "TagText", typeof(TextMeshProUGUI));
            Stretch(tagLabel);
            SetLabel(tagLabel, theme.bodyFont, InvitationCard.FollowupTag, 26f, theme.primaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            var text = Ensure(card, "InviteText", typeof(TextMeshProUGUI));
            Place(text, new Vector2(30f, 82f), new Vector2(920f, 52f));
            SetLabel(text, theme.bodyFont, "想从哪方面了解「大礼堂」？", 36f, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            var textTmp = text.GetComponent<TextMeshProUGUI>();
            Undo.RecordObject(textTmp, UndoName);
            // 追问问句最长 40 字：36 放不下时自动缩到 24，最多两行（InvitationCard.Layout 给 80 高）
            textTmp.enableWordWrapping = true;
            textTmp.enableAutoSizing = true;
            textTmp.fontSizeMin = 24f;
            textTmp.fontSizeMax = 36f;
            textTmp.lineSpacing = -8f;
            textTmp.overflowMode = TextOverflowModes.Ellipsis;
            textTmp.raycastTarget = false; // 两行高的文字框下沿挨着按钮行，不能挡点击
            // 类别按钮 3 个（起始卡第 1 步），文字运行时换成类别名
            var categories = new Button[3];
            for (int i = 0; i < categories.Length; i++)
            {
                categories[i] = ApplyTourProgress.TextButton(card, "InviteCategoryButton" + i, new Vector2((i - 1) * 260f, 8f), new Vector2(240f, 72f), "类别", theme);
                SetClick(categories[i], component.OnCategoryClicked, i.ToString());
            }
            var accept = IconTextButton(card, "InviteAcceptButton", new Vector2(-330f, 8f), new Vector2(240f, 72f), "play_arrow", "问这个", theme);
            // 跳过 / 关闭 / 换一类也带图标（草图 ⑤⑥⑦）；文字运行时会变，InvitationCard 换字时重新居中
            var back = IconTextButton(card, "InviteBackButton", new Vector2(-90f, -22f), new Vector2(240f, 72f), "arrow_back", "换一类", theme);
            var skip = IconTextButton(card, "InviteSkipButton", new Vector2(-354f, -76f), new Vector2(160f, 64f), "skip_next", InvitationCard.SkipStarterLabel, theme);
            var close = IconTextButton(card, "InviteCloseButton", new Vector2(182f, 8f), new Vector2(240f, 72f), "close", InvitationCard.DeclineLabel, theme);
            // 追问卡换一个（2026-10-28）：「换一个」+ 按钮里的「还能换 N 次」+ 思考中的三个金点；位置由 InvitationCard.Layout 按排版摆
            var swap = IconTextButton(card, "InviteSwapButton", new Vector2(-74f, 8f), new Vector2(240f, 72f), "refresh", InvitationCard.SwapLabel, theme);
            // 次数文字放在卡片下、排在按钮后面（盖在按钮右侧）：挂在按钮下会被主题当成按钮文字改成 32 号
            var oldCount = swap.transform.Find("InviteSwapCount");
            if (oldCount != null) Undo.DestroyObjectImmediate(oldCount.gameObject);
            var swapCount = Ensure(card, "InviteSwapCount", typeof(TextMeshProUGUI));
            Place(swapCount, new Vector2(140f, -128f), new Vector2(120f, 40f));
            SetLabel(swapCount, theme.bodyFont, string.Format(InvitationCard.SwapsLeftFormat, 2), 22f, theme.secondaryTextColor, TextAlignmentOptions.MidlineRight, FontStyles.Normal);
            swapCount.GetComponent<TextMeshProUGUI>().raycastTarget = false;
            var dots = Ensure(card, "InviteThinkingDots");
            Place(dots, new Vector2(0f, 180f), new Vector2(140f, 32f));
            for (int i = 0; i < 3; i++)
            {
                var dot = Ensure(dots, "Dot" + i, typeof(Image));
                Place(dot, new Vector2((i - 1) * 40f, 0f), new Vector2(22f - i * 3f, 22f - i * 3f));
                var dotImage = dot.GetComponent<Image>();
                Undo.RecordObject(dotImage, UndoName);
                dotImage.sprite = theme.roundSprite;
                dotImage.type = Image.Type.Sliced; // 圆角取直径的一半：小尺寸下才是圆点，不是方块
                dotImage.pixelsPerUnitMultiplier = ApplyTourTheme.RoundMultiplier(22f - i * 3f);
                dotImage.color = new Color(theme.accentColor.r, theme.accentColor.g, theme.accentColor.b, 1f - i * 0.3f);
                dotImage.raycastTarget = false;
            }
            SetActive(dots.gameObject, false);
            var pause = IconTextButton(card, "InvitePauseSiteButton", new Vector2(-330f, -76f), new Vector2(280f, 64f), "pause", "暂停本站邀请", theme);
            var quiet = IconTextButton(card, "InviteQuietButton", new Vector2(-64f, -76f), new Vector2(220f, 64f), "volume_off", "全程安静", theme);
            var note = Ensure(card, "InviteNote", typeof(TextMeshProUGUI));
            Place(note, new Vector2(286f, -76f), new Vector2(448f, 52f));
            SetLabel(note, theme.bodyFont, InvitationCard.RestoredNote, 26f, theme.secondaryTextColor, TextAlignmentOptions.Center, FontStyles.Normal); // 追问卡换一个：只在恢复上一题时显示
            SetClick(accept, component.OnAcceptClicked);
            SetClick(back, component.OnBackClicked);
            SetClick(skip, component.OnSkipClicked);
            SetClick(close, component.OnCloseClicked);
            SetClick(pause, component.OnPauseSiteClicked);
            SetClick(quiet, component.OnQuietClicked);
            SetClick(swap, component.OnSwapClicked);
            Undo.RecordObject(component, UndoName);
            component.card = card.gameObject;
            component.group = group;
            component.frame = card;
            component.tagRoot = tag.gameObject;
            component.tagText = tagLabel.GetComponent<TextMeshProUGUI>();
            component.headText = textTmp;
            component.headIcon = icon.GetComponent<Image>();
            component.categoryButtons = categories;
            component.acceptButton = accept;
            component.backButton = back;
            component.skipButton = skip;
            component.closeButton = close;
            component.pauseSiteButton = pause;
            component.quietButton = quiet;
            component.swapButton = swap;
            component.swapCountText = swapCount.GetComponent<TextMeshProUGUI>();
            component.thinkingDots = dots.gameObject;
            component.noteText = note.GetComponent<TextMeshProUGUI>();
            SetActive(card.gameObject, false);

            // 限制提示条：根物体常开（挂 InvitationControls），提示条子物体按限制显示；一行 760×64、两行 1000×120。
            var limit = Ensure(canvas, "InvitationLimit");
            Place(limit, LimitBarPosition, InvitationControls.TwoRowSize);
            var controls = limit.GetComponent<InvitationControls>();
            if (controls == null) controls = Undo.AddComponent<InvitationControls>(limit.gameObject);
            var bar = Ensure(limit, LimitBarName, typeof(Image));
            Place(bar, Vector2.zero, InvitationControls.OneRowSize);
            var siteRow = LimitRow(bar, theme, "LimitSiteRow", "pause", "本站邀请已暂停", "ResumeSiteButton", "恢复本站邀请", controls.OnResumeSiteClicked);
            var quietRow = LimitRow(bar, theme, "LimitQuietRow", "volume_off", "全程安静：不再自动邀请", "UnquietButton", "取消安静", controls.OnUnquietClicked);
            Undo.RecordObject(controls, UndoName);
            controls.bar = bar;
            controls.siteRow = siteRow;
            controls.quietRow = quietRow;
            controls.resumeSiteButton = siteRow.Find("ResumeSiteButton").GetComponent<Button>();
            controls.unquietButton = quietRow.Find("UnquietButton").GetComponent<Button>();
            SetActive(bar.gameObject, false);
            log.AppendLine("推荐问题卡（主界面 " + InvitationCardPosition + "，" + InvitationCardSize + "；问答面板下方 " + InvitationCard.PanelPosition + "）和限制提示条（" + LimitBarPosition + "）。");
        }

        /// <summary>提示条的一行：左边图标和文字靠左，右边按钮靠右（一行 / 两行宽度不同，子物体按左右边对齐）。</summary>
        static RectTransform LimitRow(Transform bar, UITheme theme, string name, string iconName, string content, string buttonName, string buttonText, UnityEngine.Events.UnityAction click)
        {
            var row = Ensure(bar, name);
            Place(row, Vector2.zero, new Vector2(InvitationControls.OneRowSize.x - 16f, 56f));
            var icon = Ensure(row, "Icon", typeof(Image));
            PlaceEdge(icon, 0f, 16f, new Vector2(40f, 40f));
            SetIcon(icon, theme, iconName, theme.accentColor);
            var text = Ensure(row, "Text", typeof(TextMeshProUGUI));
            PlaceEdge(text, 0f, 68f, new Vector2(420f, 56f));
            SetLabel(text, theme.bodyFont, content, theme.bodySize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var button = ApplyTourProgress.TextButton(row, buttonName, Vector2.zero, new Vector2(240f, 56f), buttonText, theme);
            PlaceEdge(button.transform, 1f, -4f, new Vector2(240f, 56f));
            SetClick(button, click);
            SetActive(row.gameObject, false);
            return row;
        }

        /// <summary>贴着父物体左边（edge = 0）或右边（edge = 1）摆放，offset 是离那条边的距离（右边取负）。</summary>
        static void PlaceEdge(Transform target, float edge, float offset, Vector2 size)
        {
            var rect = (RectTransform)target;
            Undo.RecordObject(rect, UndoName);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(edge, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition3D = new Vector3(offset, 0f, 0f);
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
        }

        /// <summary>图标 + 文字的按钮（与 ApplyMediaPanel 的「继续讲解」同样做法：图标 40 / 44，与文字隔 12，整体居中；子物体叫 Icon / Label）。</summary>
        static Button IconTextButton(Transform parent, string name, Vector2 position, Vector2 size, string iconName, string text, UITheme theme)
        {
            var button = Ensure(parent, name, typeof(Image), typeof(Button));
            Place(button, position, size);
            float iconSize = size.y <= 64f ? 40f : 44f;
            float labelWidth = text.Length * theme.buttonLabelSize;
            float content = iconSize + 12f + labelWidth;
            var icon = Ensure(button, "Icon", typeof(Image));
            Place(icon, new Vector2(-content / 2f + iconSize / 2f, 0f), new Vector2(iconSize, iconSize));
            SetIcon(icon, theme, iconName, theme.secondaryButton.label);
            var label = Ensure(button, "Label", typeof(TextMeshProUGUI));
            Place(label, new Vector2(content / 2f - labelWidth / 2f, 0f), new Vector2(labelWidth + 8f, size.y));
            SetLabel(label, theme.bodyFont, text, theme.buttonLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            SetTarget(button);
            return button.GetComponent<Button>();
        }

        // ---------------------------------------------------------------- 状态条「停止」「离开当前地点」（草图 ②⑤，两组相同）

        static void BuildStatusBarButtons(Transform canvas, UITheme theme, ResearchFlow flow, StringBuilder log)
        {
            var statusBar = Find(canvas, "TopStatusBar");
            var bar = statusBar != null ? statusBar.GetComponent<TourStatusBar>() : null;
            if (bar == null) { log.AppendLine("WARN 找不到 TopStatusBar / TourStatusBar，没有加「停止」「离开当前地点」。"); return; }
            var stop = ApplyTourProgress.TextButton(statusBar, "StopButton", new Vector2(106f, 0f), new Vector2(160f, 64f), "停止", theme);
            var leave = ApplyTourProgress.TextButton(statusBar, "LeaveButton", new Vector2(322f, 0f), new Vector2(240f, 64f), "离开当前地点", theme);
            SetClick(stop, flow.OnStopClicked);
            SetClick(leave, flow.OnLeaveClicked);
            SetActive(stop.gameObject, false);
            SetActive(leave.gameObject, false);
            Undo.RecordObject(bar, UndoName);
            bar.stopButton = stop;
            bar.leaveButton = leave;
        }

        // ---------------------------------------------------------------- A/B/C 练习（任务 13，方案 §5、草图 ⑧）

        public const string PracticePickerCardName = "PracticePickerCard";
        public const string PracticeAudioPath = "Assets/Tour/Research/practice_narration.wav";

        /// <summary>练习点选择卡（与地点选择卡同位置，一张 224×150 的卡）、状态条的当前地点文字、练习讲解音频（导入设置照四站讲解）。</summary>
        static void BuildPractice(Transform canvas, UITheme theme, RegionController region, StringBuilder log)
        {
            var root = Ensure(canvas, "PracticePicker");
            Place(root, new Vector2(0f, -470f), new Vector2(1000f, 210f));
            var picker = root.GetComponent<PracticePicker>();
            if (picker == null) picker = Undo.AddComponent<PracticePicker>(root.gameObject);
            var card = Ensure(root, PracticePickerCardName, typeof(Image), typeof(CanvasGroup));
            Stretch(card);
            var group = card.GetComponent<CanvasGroup>();
            Undo.RecordObject(group, UndoName);
            group.interactable = true;
            group.blocksRaycasts = true;
            group.alpha = 1f;
            var title = Ensure(card, "Title", typeof(TextMeshProUGUI));
            Place(title, new Vector2(0f, 74f), new Vector2(960f, 44f));
            SetLabel(title, theme.bodyFont, "练习：点下面的卡片进入练习点", theme.bodySize, theme.accentColor, TextAlignmentOptions.Center, FontStyles.Normal);
            var button = Ensure(card, "PracticePickButton", typeof(Image), typeof(Button));
            Place(button, new Vector2(0f, -27f), new Vector2(224f, 150f));
            SetTarget(button);
            var icon = Ensure(button, "Icon", typeof(Image));
            Place(icon, new Vector2(0f, 17f), new Vector2(72f, 72f));
            SetIcon(icon, theme, "school", theme.accentColor);
            var name = Ensure(button, "Name", typeof(TextMeshProUGUI));
            Place(name, new Vector2(0f, -55f), new Vector2(224f, 40f));
            SetLabel(name, theme.bodyFont, "练习点", theme.bodySize, theme.textColor, TextAlignmentOptions.Center, FontStyles.Normal);
            var pick = button.GetComponent<Button>();
            SetClick(pick, picker.OnPickClicked);
            Undo.RecordObject(picker, UndoName);
            picker.card = card.gameObject;
            picker.group = group;
            picker.pickButton = pick;
            SetActive(card.gameObject, false);

            var bar = Object.FindObjectsOfType<TourStatusBar>(true).FirstOrDefault();
            var location = Object.FindObjectsOfType<DebugLocationUI>(true).FirstOrDefault();
            if (bar != null)
            {
                Undo.RecordObject(bar, UndoName);
                bar.locationText = location != null ? location.textUI : null;
            }
            if (bar == null || location == null || location.textUI == null) log.AppendLine("WARN 找不到状态条或当前地点文字（DebugLocationUI），练习时状态条不会写「练习中」。");

            // 练习讲解：导入设置照四站讲解（CompressedInMemory、Vorbis、质量 1、不预载）
            var importer = AssetImporter.GetAtPath(PracticeAudioPath) as AudioImporter;
            if (importer != null)
            {
                var settings = importer.defaultSampleSettings;
                if (settings.loadType != AudioClipLoadType.CompressedInMemory || settings.compressionFormat != AudioCompressionFormat.Vorbis || settings.quality != 1f || settings.preloadAudioData || importer.loadInBackground)
                {
                    settings.loadType = AudioClipLoadType.CompressedInMemory;
                    settings.compressionFormat = AudioCompressionFormat.Vorbis;
                    settings.quality = 1f;
                    settings.preloadAudioData = false;
                    importer.defaultSampleSettings = settings;
                    importer.loadInBackground = false;
                    importer.SaveAndReimport();
                    log.AppendLine("练习讲解音频的导入设置改成与四站讲解相同。");
                }
            }
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(PracticeAudioPath);
            if (region != null)
            {
                Undo.RecordObject(region, UndoName);
                region.practiceNarration = clip;
            }
            if (clip == null) log.AppendLine("WARN 没有练习讲解音频 " + PracticeAudioPath + "（用 ResearchTools/make_practice_audio.py 合成）。");
            log.AppendLine("练习：开始页「开始练习」、练习点选择卡、练习讲解 " + (clip != null ? clip.length.ToString("0.0") + " s" : "缺失") + "。");
        }

        // ---------------------------------------------------------------- A/B/C（2026-10-17，方案 Q2）：删掉问答面板的话题按钮和目录视图

        static void RemoveQaTopics(StringBuilder log)
        {
            var view = Object.FindObjectsOfType<QAPanelView>(true).FirstOrDefault();
            if (view == null) return;
            foreach (string name in new[] { "QATopicsButton", "QACatalog" })
            {
                var t = view.transform.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == name);
                if (t == null) continue;
                Undo.DestroyObjectImmediate(t.gameObject);
                log.AppendLine("删掉 " + name + "（话题目录，B、C 组都不要）");
            }
        }

        // ---------------------------------------------------------------- 设置面板「结束参观」（草图 ⑨）

        static void BuildEndTourRow(Transform canvas, UITheme theme, StringBuilder log)
        {
            var settings = Object.FindObjectsOfType<SettingsPanel>(true).FirstOrDefault();
            if (settings == null) { log.AppendLine("WARN 找不到 SettingsPanel，没有加「结束参观」。"); return; }
            var panel = settings.transform;
            var autoRow = Find(panel, "SettingsRow5");
            var row = Ensure(panel, EndTourRowName, typeof(Image));
            Place(row, new Vector2(0f, ApplySettingsPanel.RowY[4]), ApplySettingsPanel.RowSize);
            var icon = Ensure(row, "Icon", typeof(Image));
            Place(icon, new Vector2(-470f, 0f), new Vector2(40f, 40f));
            SetIcon(icon, theme, "flag", theme.accentColor);
            var label = Ensure(row, "Label", typeof(TextMeshProUGUI));
            Place(label, new Vector2(-298f, 0f), new Vector2(280f, 60f));
            SetLabel(label, theme.bodyFont, "参观", 36f, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var end = ApplyTourProgress.TextButton(row, "EndTourButton", new Vector2(-24f, 0f), new Vector2(240f, 64f), "结束参观", theme);
            var note = Ensure(row, "EndTourNote", typeof(TextMeshProUGUI));
            Place(note, new Vector2(312f, 0f), new Vector2(400f, 60f));
            SetLabel(note, theme.bodyFont, "结束后回到开始页，记录都会保存", 26f, theme.secondaryTextColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var confirm = Ensure(row, "EndTourConfirm");
            Stretch(confirm);
            var ask = Ensure(confirm, "ConfirmText", typeof(TextMeshProUGUI));
            Place(ask, new Vector2(-10f, 0f), new Vector2(300f, 60f));
            SetLabel(ask, theme.bodyFont, "确定结束本次参观？", theme.bodySize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            var yes = ApplyTourProgress.TextButton(confirm, "ConfirmEndTourButton", new Vector2(230f, 0f), new Vector2(160f, 64f), "结束", theme);
            var no = ApplyTourProgress.TextButton(confirm, "CancelEndTourButton", new Vector2(406f, 0f), new Vector2(160f, 64f), "取消", theme);

            var component = row.GetComponent<EndTourRow>();
            if (component == null) component = Undo.AddComponent<EndTourRow>(row.gameObject);
            Undo.RecordObject(component, UndoName);
            component.endButton = end;
            component.note = note.gameObject;
            component.confirmGroup = confirm.gameObject;
            component.confirmButton = yes;
            component.cancelButton = no;
            component.rowLabel = label.GetComponent<TextMeshProUGUI>(); // 任务 13：练习时换成「练习」「结束练习」「确定结束练习？」
            component.endLabel = end.GetComponentInChildren<TextMeshProUGUI>(true);
            component.confirmText = ask.GetComponent<TextMeshProUGUI>();
            SetClick(end, component.OnEndClicked);
            SetClick(yes, component.OnConfirm);
            SetClick(no, component.OnCancel);
            SetActive(confirm.gameObject, false);
            SetActive(row.gameObject, false);

            Undo.RecordObject(settings, UndoName);
            settings.autoNarrateRow = autoRow != null ? autoRow.gameObject : null;
            settings.endTourRow = row.gameObject;
            if (autoRow == null) log.AppendLine("WARN 设置面板里找不到 SettingsRow5（识别后自动讲解）。");
        }

        // ---------------------------------------------------------------- 新手引导（A/B/C 按组，任务 14，方案 §10、草图 ⑨）

        static void BuildOnboardingPage(Transform canvas, UITheme theme, StringBuilder log)
        {
            var onboarding = Object.FindObjectsOfType<OnboardingPanel>(true).FirstOrDefault();
            var art = onboarding != null ? Find(onboarding.transform, "OnboardingArt") : null;
            if (onboarding == null || art == null || onboarding.pages == null || onboarding.pages.Length != 3)
            {
                log.AppendLine("WARN 新手引导不是预期的 3 页结构，没有加按组的页。");
                return;
            }
            Color panelGray = new Color32(0x36, 0x3B, 0x46, 255);

            // B / C：「提问和停止」——迷你状态条 + 迷你问答（输入框、语音输入、发送；A/C 时期的「看看话题」删掉）
            var qaRoot = Ensure(art, TourArtName);
            Place(qaRoot, Vector2.zero, new Vector2(720f, 300f));
            MiniStatusBar(qaRoot, theme, panelGray);
            var qa = Ensure(qaRoot, "MiniQa", typeof(Image));
            Place(qa, new Vector2(0f, -50f), new Vector2(640f, 150f));
            SetBar(qa, theme, panelGray);
            var qaLabel = Ensure(qa, "Label", typeof(TextMeshProUGUI));
            Place(qaLabel, new Vector2(-250f, 40f), new Vector2(120f, 40f));
            SetLabel(qaLabel, theme.bodyFont, "问答", 28f, theme.accentColor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            var topics = qa.Find("MiniTopics");
            if (topics != null) { Undo.DestroyObjectImmediate(topics.gameObject); log.AppendLine("新手引导：删掉「看看话题」示意按钮"); }
            var input = Ensure(qa, "MiniInput", typeof(Image));
            Place(input, new Vector2(-120f, -20f), new Vector2(360f, 52f));
            SetBar(input, theme, theme.inputColor);
            var inputText = Ensure(input, "Label", typeof(TextMeshProUGUI));
            Stretch(inputText);
            SetLabel(inputText, theme.bodyFont, "点这里手动输入", 24f, theme.placeholderColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var inputTmp = inputText.GetComponent<TextMeshProUGUI>();
            Undo.RecordObject(inputTmp, UndoName);
            inputTmp.margin = new Vector4(16f, 0f, 0f, 0f);
            inputTmp.raycastTarget = false;
            MiniButton(qa, "MiniVoice", new Vector2(132f, -20f), new Vector2(124f, 52f), "语音输入", theme);
            MiniButton(qa, "MiniSend", new Vector2(260f, -20f), new Vector2(100f, 52f), "发送", theme);

            // A：「讲解和停止」——迷你状态条 + 迷你讲解面板（暂停、继续、重播）
            var narrationRoot = Ensure(art, NarrationArtName);
            Place(narrationRoot, Vector2.zero, new Vector2(720f, 300f));
            MiniStatusBar(narrationRoot, theme, panelGray);
            var narration = Ensure(narrationRoot, "MiniNarration", typeof(Image));
            Place(narration, new Vector2(0f, -50f), new Vector2(640f, 150f));
            SetBar(narration, theme, panelGray);
            var narrationLabel = Ensure(narration, "Label", typeof(TextMeshProUGUI));
            Place(narrationLabel, new Vector2(-250f, 40f), new Vector2(120f, 40f));
            SetLabel(narrationLabel, theme.bodyFont, "讲解", 28f, theme.accentColor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            MiniButton(narration, "MiniPause", new Vector2(-150f, -20f), new Vector2(120f, 52f), "暂停", theme);
            MiniButton(narration, "MiniResume", new Vector2(-14f, -20f), new Vector2(120f, 52f), "继续", theme);
            MiniButton(narration, "MiniReplay", new Vector2(122f, -20f), new Vector2(120f, 52f), "重播", theme);

            // C：「推荐问题卡」——一张迷你追问卡（草图 ⑨）
            var cardRoot = Ensure(art, CardArtName);
            Place(cardRoot, Vector2.zero, new Vector2(720f, 300f));
            var back = Ensure(cardRoot, "Backdrop", typeof(Image));
            Place(back, Vector2.zero, new Vector2(640f, 240f));
            SetBar(back, theme, theme.cardColor);
            var card = Ensure(cardRoot, "MiniCard", typeof(Image));
            Place(card, new Vector2(0f, 10f), new Vector2(560f, 150f));
            SetBar(card, theme, panelGray);
            var tag = Ensure(card, "Tag", typeof(Image));
            Place(tag, new Vector2(-216f, 38f), new Vector2(96f, 40f));
            SetBar(tag, theme, theme.accentColor);
            var tagText = Ensure(tag, "Label", typeof(TextMeshProUGUI));
            Stretch(tagText);
            SetLabel(tagText, theme.bodyFont, InvitationCard.FollowupTag, 24f, theme.primaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            tagText.GetComponent<TextMeshProUGUI>().raycastTarget = false;
            var question = Ensure(card, "Question", typeof(TextMeshProUGUI));
            Place(question, new Vector2(54f, 38f), new Vector2(420f, 44f));
            SetLabel(question, theme.bodyFont, "大礼堂为什么用铜做穹顶？", 28f, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            question.GetComponent<TextMeshProUGUI>().raycastTarget = false;
            MiniButton(card, "MiniAsk", new Vector2(-186f, -30f), new Vector2(120f, 48f), "问这个", theme);
            SetBar(Find(card, "MiniAsk"), theme, theme.accentColor);
            var askLabel = Find(Find(card, "MiniAsk"), "Label").GetComponent<TextMeshProUGUI>();
            Undo.RecordObject(askLabel, UndoName);
            askLabel.color = theme.primaryButton.label;
            MiniButton(card, "MiniSkip", new Vector2(-54f, -30f), new Vector2(112f, 48f), "跳过", theme);
            MiniButton(card, "MiniClose", new Vector2(72f, -30f), new Vector2(112f, 48f), "关闭", theme);
            MiniButton(card, "MiniQuiet", new Vector2(206f, -30f), new Vector2(124f, 48f), "全程安静", theme);

            // A：功能一览不提问答（6 格导航）
            var navRoot = Ensure(art, NavArtAName);
            Place(navRoot, Vector2.zero, new Vector2(720f, 300f));
            for (int i = 0; i < NavTilesA.GetLength(0); i++)
            {
                var tile = Ensure(navRoot, "Tile" + (i + 1), typeof(Image));
                Place(tile, new Vector2(-(NavTilesA.GetLength(0) - 1) * 51f + i * 102f, 0f), new Vector2(92f, 120f)); // 按格数居中
                SetBar(tile, theme, theme.secondaryButton.normal);
                var tileIcon = Ensure(tile, "Icon", typeof(Image));
                Place(tileIcon, new Vector2(0f, 22f), new Vector2(48f, 48f));
                SetIcon(tileIcon, theme, NavTilesA[i, 0], theme.textColor);
                var tileLabel = Ensure(tile, "Label", typeof(TextMeshProUGUI));
                Place(tileLabel, new Vector2(0f, -32f), new Vector2(92f, 44f));
                SetLabel(tileLabel, theme.bodyFont, NavTilesA[i, 1], theme.bodySize, theme.textColor, TextAlignmentOptions.Center, FontStyles.Bold);
            }

            // 「看详情资料」（B 组详情资料卡 2026-10-28）：2×2 类目小格（图标 + 类目名），B、C、普通导览的最后一页
            var detailRoot = Ensure(art, DetailArtName);
            Place(detailRoot, Vector2.zero, new Vector2(720f, 300f));
            for (int i = 0; i < DetailTiles.GetLength(0); i++)
            {
                var tile = Ensure(detailRoot, "Tile" + (i + 1), typeof(Image));
                Place(tile, new Vector2(i % 2 == 0 ? -125f : 125f, i < 2 ? 46f : -46f), new Vector2(232f, 76f));
                SetBar(tile, theme, theme.secondaryButton.normal);
                var tileIcon = Ensure(tile, "Icon", typeof(Image));
                Place(tileIcon, new Vector2(-84f, 0f), new Vector2(44f, 44f));
                SetIcon(tileIcon, theme, DetailTiles[i, 0], theme.accentColor);
                var tileLabel = Ensure(tile, "Label", typeof(TextMeshProUGUI));
                Place(tileLabel, new Vector2(24f, 0f), new Vector2(168f, 60f));
                SetLabel(tileLabel, theme.bodyFont, DetailTiles[i, 1], 30f, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            }

            var p = onboarding.pages;
            var navA = new OnboardingPanel.Page { title = p[2].title, line1 = NavPageLineA, line2 = p[2].line2, illustration = navRoot.gameObject };
            var narrationPage = new OnboardingPanel.Page { title = NarrationPageTitle, line1 = NarrationPageLine1, line2 = NarrationPageLine2, illustration = narrationRoot.gameObject };
            var qaPage = new OnboardingPanel.Page { title = TourPageTitle, line1 = TourPageLine1, line2 = TourPageLine2, illustration = qaRoot.gameObject };
            var cardPage = new OnboardingPanel.Page { title = CardPageTitle, line1 = CardPageLine1, line2 = CardPageLine2, illustration = cardRoot.gameObject };
            var detailPage = new OnboardingPanel.Page { title = DetailPageTitle, line1 = DetailPageLine1, line2 = DetailPageLine2, illustration = detailRoot.gameObject };
            Undo.RecordObject(onboarding, UndoName);
            onboarding.tourPagesA = new[] { p[0], p[1], navA, narrationPage };
            onboarding.tourPagesB = new[] { p[0], p[1], navA, narrationPage, detailPage }; // B 组详情资料卡（2026-10-28）：B 没有问答
            onboarding.tourPagesC = new[] { p[0], p[1], p[2], qaPage, cardPage, detailPage };
            onboarding.tourPagesDemo = new[] { p[0], p[1], p[2], qaPage, detailPage };
            foreach (var r in new[] { qaRoot, narrationRoot, cardRoot, navRoot, detailRoot }) SetActive(r.gameObject, false);
            log.AppendLine("新手引导：A 4 页（功能一览不提问答 +「讲解和停止」）、B 5 页（A 的 4 页 +「看详情资料」）、C 6 页（+「提问和停止」「推荐问题卡」「看详情资料」）、普通导览 5 页。");
        }

        /// <summary>新手引导示意图里的迷你状态条（当前地点 + 停止 + 离开当前地点）。</summary>
        static void MiniStatusBar(Transform root, UITheme theme, Color panelGray)
        {
            var bar = Ensure(root, "MiniStatusBar", typeof(Image));
            Place(bar, new Vector2(0f, 80f), new Vector2(640f, 60f));
            SetBar(bar, theme, panelGray);
            var place = Ensure(bar, "Place", typeof(TextMeshProUGUI));
            Place(place, new Vector2(-170f, 0f), new Vector2(280f, 44f));
            SetLabel(place, theme.bodyFont, "当前地点：梅庵", 28f, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var oldStop = bar.Find("MiniStop");
            if (oldStop != null) SetActive(oldStop.gameObject, false);
            MiniButton(bar, "MiniLeave", new Vector2(236f, 0f), new Vector2(150f, 44f), "离开当前地点", theme);
        }

        static void MiniButton(Transform parent, string name, Vector2 position, Vector2 size, string text, UITheme theme)
        {
            var b = Ensure(parent, name, typeof(Image));
            Place(b, position, size);
            SetBar(b, theme, theme.secondaryButton.normal);
            var label = Ensure(b, "Label", typeof(TextMeshProUGUI));
            Stretch(label);
            SetLabel(label, theme.bodyFont, text, size.y >= 52f ? 26f : 24f, theme.textColor, TextAlignmentOptions.Center, FontStyles.Bold);
            label.GetComponent<TextMeshProUGUI>().raycastTarget = false;
        }

        // ---------------------------------------------------------------- 缺字检查

        static void CheckGlyphs(Transform canvas, UITheme theme, StringBuilder log)
        {
            var roots = new List<Transform> { Find(canvas, StartPanelName), Find(canvas, "StopButton"), Find(canvas, "LeaveButton") };
            var settings = Object.FindObjectsOfType<SettingsPanel>(true).FirstOrDefault();
            if (settings != null) roots.Add(Find(settings.transform, EndTourRowName));
            var onboarding = Object.FindObjectsOfType<OnboardingPanel>(true).FirstOrDefault();
            if (onboarding != null)
                foreach (string artName in new[] { TourArtName, NarrationArtName, CardArtName, NavArtAName }) roots.Add(Find(onboarding.transform, artName));
            int missing = 0;
            foreach (var r in roots.Where(t => t != null))
                foreach (var text in r.GetComponentsInChildren<TMP_Text>(true))
                    if (text.font != null && !string.IsNullOrEmpty(text.text) && !text.font.HasCharacters(text.text))
                    {
                        missing++;
                        log.AppendLine("WARN 缺字：" + text.name + " = " + text.text + "（字体 " + text.font.name + "）");
                    }
            // 标题字体是只含所需字的静态子集，后备 Full 会悄悄换成黑体：标题逐字查子集本身。
            var titleFont = theme.titleFont != null ? theme.titleFont : theme.bodyFont;
            foreach (string s in new[] { TourPageTitle, NarrationPageTitle, CardPageTitle, "开始参观" })
                if (!titleFont.HasCharacters(s)) { missing++; log.AppendLine("WARN 标题字体缺字：" + s); }
            foreach (string s in new[] { TourPageLine1, TourPageLine2, NarrationPageLine1, NarrationPageLine2, CardPageLine1, CardPageLine2, NavPageLineA })
                if (!theme.bodyFont.HasCharacters(s)) { missing++; log.AppendLine("WARN 正文字体缺字：" + s); }
            log.AppendLine(missing == 0 ? "缺字检查：新增文字都在字体里。" : "缺字检查：" + missing + " 处缺字。");
        }
    }
}
#endif
