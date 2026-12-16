#if UNITY_EDITOR
using System.Linq;
using System.Text;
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
    /// 任务 11：问答面板的状态显示（空闲 / 思考中 / 失败 + 重试 / 回答分页 / 服务器信息）和语音不可用时的输入行。
    /// 由 ApplyTourLayout.Apply() 在摆好问答面板之后调用（菜单 SRTP/UI 主题/套用主界面布局），也可以用菜单
    /// SRTP/内容/套用问答面板（任务 11）单独执行，后者同样走一遍完整的布局和主题。可以重复执行。
    ///
    /// 不删除、不重建既有对象：QAPanelController 的 answerText（AnswerText）保留并继续由它写入，只是停用不显示；
    /// TextCard 上旧的 TMPBackgroundAutoSize 停用（卡片高度任务 4 起固定 436，它只剩下贴合 AnswerText 的作用）。
    /// 坐标以问答面板（1100×640）中心为原点，草稿见 DevScreenshots/任务11/草稿/（用户 2026-10-07 确认）。
    /// </summary>
    public static class ApplyQaPanel
    {
        // 回答卡片 868×436，中心在面板 (-92, 78)；内容区在标题条下方，左右各留 40。
        public static readonly Vector2 ContentPosition = new Vector2(0f, -27f); // 相对卡片中心
        public static readonly Vector2 ContentSize = new Vector2(788f, 342f);
        // 右列：关闭 (446, 264) 下面依次是「服务器」、上一页、页码、下一页。
        public static readonly Vector2 ServerButtonPosition = new Vector2(446f, 168f);
        public static readonly Vector2 PrevButtonPosition = new Vector2(446f, 4f);
        public static readonly Vector2 PageTextPosition = new Vector2(446f, -52f);
        public static readonly Vector2 NextButtonPosition = new Vector2(446f, -108f);
        public static readonly Vector2 SideButtonSize = new Vector2(160f, 64f);
        public static readonly Vector2 RetryButtonSize = new Vector2(200f, 72f);
        // 输入行：语音可用时 输入框 620 + 语音输入 200 + 发送 200；不可用时输入框加宽到 836（占掉语音按钮的位置）。
        public static readonly Vector2 InputPositionWithVoice = new Vector2(-216f, -264f);
        public static readonly Vector2 InputSizeWithVoice = new Vector2(620f, 64f);
        public static readonly Vector2 InputPositionTextOnly = new Vector2(-108f, -264f);
        public static readonly Vector2 InputSizeTextOnly = new Vector2(836f, 64f);
        const string CircleSprite = ApplyTourProgress.Root + "/Sprites/tour_circle_fill.png";

        // ---- RAGFlow 接入（2026-10-08）：「改地址」和数字小键盘，草稿见 DevScreenshots/RAGFlow接入/草稿/（用户 2026-10-08 确认）。
        // 坐标同样以面板中心为原点；放进卡片里的物体在 Build 时换算成卡片坐标。
        public static readonly Vector2 EditButtonPosition = new Vector2(446f, 88f); // 右列「服务器（返回）」下面
        // 回答朗读：与「改地址」同一格（「改地址」只在服务器信息页出现，「停止 / 朗读」只在回答页出现，不会同时显示）
        public static readonly Vector2 SpeechButtonPosition = new Vector2(446f, 88f);
        public static readonly Vector2 KeySize = new Vector2(160f, 64f);
        // 电话式 3×4：1 2 3 / 4 5 6 / 7 8 9 / . 0 :；键 160×64、间距 16，在卡片内容区里上下居中。
        public static readonly float[] KeyColumns = { -426f, -250f, -74f };
        public static readonly float[] KeyRows = { 170f, 90f, 10f, -70f };
        public static readonly string[] KeyLabels = { "1", "2", "3", "4", "5", "6", "7", "8", "9", ".", "0", ":" };
        // 键盘右边：「服务器 IP:端口」、地址框、「退格」「清空」
        public static readonly Vector2 AddressLabelPosition = new Vector2(172f, 184f);
        public static readonly Vector2 AddressBoxPosition = new Vector2(172f, 122f);
        public static readonly Vector2 AddressBoxSize = new Vector2(300f, 64f);
        public static readonly Vector2 BackspacePosition = new Vector2(172f, 10f);
        public static readonly Vector2 ClearPosition = new Vector2(172f, -70f);
        // 底部一行（键盘开着时提问输入行隐藏）：测试结果占输入框的位置，「测试」「保存」占「语音输入」「发送」的位置。
        public static readonly Vector2 TestButtonPosition = new Vector2(210f, -264f);
        public static readonly Vector2 SaveButtonPosition = new Vector2(426f, -264f);
        public static readonly Vector2 BottomButtonSize = new Vector2(200f, 64f);

        public static string KeyName(string label)
        {
            return "QAKey" + (label == "." ? "Dot" : label == ":" ? "Colon" : label);
        }

        [MenuItem("SRTP/内容/套用问答面板（任务 11）")]
        public static void ApplyMenu()
        {
            Debug.Log("[ApplyQaPanel]\n" + ApplyTourLayout.Apply());
        }

        public static QAPanelView Build(Transform question, UITheme theme, StringBuilder log)
        {
            var titleFont = theme.titleFont != null ? theme.titleFont : theme.bodyFont;
            var card = Find(question, "TextCard");

            // ---- 旧的回答文字：保留（QAPanelController 仍然写它），停用不显示
            var autoSize = card.GetComponent<TMPBackgroundAutoSize>();
            if (autoSize != null && autoSize.enabled)
            {
                Undo.RecordObject(autoSize, UndoName);
                autoSize.enabled = false;
            }
            var oldAnswer = Find(card, "AnswerText");
            if (oldAnswer != null) SetActive(oldAnswer.gameObject, false);

            // ---- 卡片内容区
            var content = Ensure(card, "QAContent");
            Place(content, ContentPosition, ContentSize);

            var stateGroup = Ensure(content, "QAStateGroup");
            Stretch(stateGroup);
            var icon = Ensure(stateGroup, "QAStateIcon", typeof(Image));
            Place(icon, new Vector2(0f, 120f), new Vector2(64f, 64f));
            SetIcon(icon, theme, "question_answer", theme.accentColor);

            var dotsRoot = Ensure(stateGroup, "QAThinkingDots");
            Place(dotsRoot, new Vector2(0f, 120f), new Vector2(140f, 32f));
            var dots = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                var dot = Ensure(dotsRoot, "Dot" + (i + 1), typeof(Image));
                Place(dot, new Vector2(-44f + 44f * i, 0f), new Vector2(26f, 26f));
                ApplyTourProgress.SetPicture(dot, CircleSprite, theme.accentColor);
                dots[i] = dot.GetComponent<Image>();
            }

            var title = StateText(stateGroup, "QAStateTitle", titleFont, theme.subtitleSize, theme.textColor, "有什么想了解的？", 60f);
            title.GetComponent<TMP_Text>().richText = true; // 「思考中...」用透明的点占位
            var message = StateText(stateGroup, "QAStateMessage", theme.bodyFont, theme.bodySize, theme.secondaryTextColor, "", 44f);
            var detail = StateText(stateGroup, "QAStateDetail", theme.bodyFont, theme.bodySize, theme.secondaryTextColor, "", 44f);
            var retry = IconButton(stateGroup, "QARetryButton", new Vector2(0f, -130f), RetryButtonSize, "refresh", "重试", theme, false, true);

            var answer = Ensure(content, "QAAnswerBody", typeof(TextMeshProUGUI));
            Stretch(answer);
            SetLabel(answer, theme.bodyFont, "", theme.bodySize, theme.textColor, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            var answerText = answer.GetComponent<TMP_Text>();
            answerText.enableWordWrapping = true;
            answerText.richText = false; // 回答原样显示，里面的 < > 不当成标签
            answerText.margin = Vector4.zero;

            var serverInfo = Ensure(content, "QAServerInfo");
            Stretch(serverInfo);
            var serverText = Ensure(serverInfo, "QAServerInfoText", typeof(TextMeshProUGUI));
            Stretch(serverText);
            SetLabel(serverText, theme.bodyFont, "", theme.bodySize, theme.textColor, TextAlignmentOptions.TopLeft, FontStyles.Normal);
            var serverTmp = serverText.GetComponent<TMP_Text>();
            serverTmp.enableWordWrapping = true;
            serverTmp.richText = true;
            serverTmp.paragraphSpacing = 6f;

            // ---- 右列
            var serverButton = IconButton(question, "QAServerButton", ServerButtonPosition, SideButtonSize, "settings", "服务器", theme, false, false);
            var prev = IconButton(question, "QAPrevButton", PrevButtonPosition, SideButtonSize, "chevron_left", "上一页", theme, false, false);
            var pageText = Ensure(question, "QAPageText", typeof(TextMeshProUGUI));
            Place(pageText, PageTextPosition, new Vector2(160f, 44f));
            SetLabel(pageText, theme.bodyFont, "1 / 2", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.Center, FontStyles.Normal);
            var next = IconButton(question, "QANextButton", NextButtonPosition, SideButtonSize, "chevron_right", "下一页", theme, true, false);

            // ---- 面板组件
            var view = question.GetComponent<QAPanelView>();
            if (view == null) view = Undo.AddComponent<QAPanelView>(question.gameObject);
            Undo.RecordObject(view, UndoName);
            view.theme = theme;
            view.controller = Object.FindObjectsOfType<QAPanelController>(true).FirstOrDefault();
            view.content = content;
            view.stateGroup = stateGroup.gameObject;
            view.stateIcon = icon.GetComponent<Image>();
            view.thinkingDots = dotsRoot;
            view.dots = dots;
            view.stateTitle = title.GetComponent<TMP_Text>();
            view.stateMessage = message.GetComponent<TMP_Text>();
            view.stateDetail = detail.GetComponent<TMP_Text>();
            view.retryButton = retry;
            view.answerBody = answerText;
            view.serverInfo = serverInfo.gameObject;
            view.serverInfoText = serverTmp;
            view.serverButton = serverButton;
            view.serverButtonIcon = serverButton.transform.Find("Icon").GetComponent<Image>();
            view.serverButtonLabel = serverButton.transform.Find("Label").GetComponent<TMP_Text>();
            view.prevButton = prev;
            view.nextButton = next;
            view.pageText = pageText.GetComponent<TMP_Text>();
            view.questionInput = Find(question, "QuestionInput").GetComponent<TMP_InputField>();
            view.voiceButton = Find(question, "VoiceButton").GetComponent<Button>();
            view.sendButton = Find(question, "SendButton").GetComponent<Button>();
            view.inputPositionWithVoice = InputPositionWithVoice;
            view.inputSizeWithVoice = InputSizeWithVoice;
            view.inputPositionTextOnly = InputPositionTextOnly;
            view.inputSizeTextOnly = InputSizeTextOnly;
            SetClick(retry, view.OnRetryClicked);
            SetClick(serverButton, view.OnServerClicked);
            SetClick(prev, view.OnPrevClicked);
            SetClick(next, view.OnNextClicked);
            if (view.controller == null) log.AppendLine("WARN 没有找到 QAPanelController。");
            BuildServerEditor(question, (RectTransform)card, view, theme, log);
            BuildLocalVoice(question, view, log);
            BuildAnswerSpeech(question, view, theme, log);

            // 初始状态：空闲页；回答、服务器信息、翻页、圆点、重试隐藏（运行时由 QAPanelView 决定）。
            SetActive(stateGroup.gameObject, true);
            SetActive(icon.gameObject, true);
            SetActive(dotsRoot.gameObject, false);
            SetActive(retry.gameObject, false);
            SetActive(answer.gameObject, false);
            SetActive(serverInfo.gameObject, false);
            SetActive(prev.gameObject, false);
            SetActive(next.gameObject, false);
            SetActive(pageText.gameObject, false);
            EditorSceneManager.MarkSceneDirty(question.gameObject.scene);
            log.AppendLine("问答面板（任务 11）：状态显示、回答分页、「服务器」信息。");
            return view;
        }

        /// <summary>
        /// D2 追加（2026-10-10，用户确认）：「语音输入」改由挂在问答面板上的 QALocalVoiceInput 在头显本地识别（sherpa-onnx），
        /// 按钮文字「语音输入」，输入框占位「点这里手动输入」（运行时 QAPanelView 按语音是否可用再设一次）。
        /// VoiceManager 上的 VoiceInputToQA（路线第 2.5 节的既有脚本，不改）保留，按钮不再调用它。可以重复执行。
        /// </summary>
        public static QALocalVoiceInput BuildLocalVoice(Transform question, QAPanelView view, StringBuilder log)
        {
            var voice = question.GetComponent<QALocalVoiceInput>();
            if (voice == null) voice = Undo.AddComponent<QALocalVoiceInput>(question.gameObject);
            Undo.RecordObject(voice, UndoName);
            voice.questionInput = view.questionInput;
            Undo.RecordObject(view, UndoName);
            view.voiceInput = voice;
            SetClick(view.voiceButton, voice.OnVoiceButtonClicked);
            var label = view.voiceButton.GetComponentInChildren<TMP_Text>(true);
            if (label != null && label.text != QAPanelView.VoiceLabel)
            {
                Undo.RecordObject(label, UndoName);
                label.text = QAPanelView.VoiceLabel;
            }
            var placeholder = view.questionInput.placeholder as TMP_Text;
            if (placeholder != null && placeholder.text != QAPanelView.PlaceholderWithVoice)
            {
                Undo.RecordObject(placeholder, UndoName);
                placeholder.text = QAPanelView.PlaceholderWithVoice;
            }
            EditorSceneManager.MarkSceneDirty(question.gameObject.scene);
            log.AppendLine("问答面板（D2 追加）：「语音输入」→ QALocalVoiceInput（头显本地识别），输入框占位「" + QAPanelView.PlaceholderWithVoice + "」。");
            return voice;
        }

        /// <summary>
        /// 回答朗读（2026-10-12，用户确认）：挂在问答面板上的 QAAnswerSpeech、它用的 2D AudioSource（放在场景里：任务 12 规定导览脚本不自建声源，
        /// 与讲解 NarrationManager 的做法相同）和右列「停止 / 朗读」按钮（初始不激活，运行时由 QAPanelView 在显示回答时打开）。可以重复执行。
        /// </summary>
        public static QAAnswerSpeech BuildAnswerSpeech(Transform question, QAPanelView view, UITheme theme, StringBuilder log)
        {
            var button = IconButton(question, "QASpeechButton", SpeechButtonPosition, SideButtonSize, QAAnswerSpeech.SpeakIcon, QAAnswerSpeech.SpeakLabel, theme, false, false);
            // 先放好声源再加组件，免得 RequireComponent 自动再加一个。
            var source = question.GetComponent<AudioSource>();
            if (source == null) source = Undo.AddComponent<AudioSource>(question.gameObject);
            if (source.playOnAwake || source.loop || source.spatialBlend != 0f || source.spatialize || source.volume != 1f)
            {
                Undo.RecordObject(source, UndoName);
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 0f;
                source.spatialize = false;
                source.volume = 1f;
            }
            var speech = question.GetComponent<QAAnswerSpeech>();
            if (speech == null) speech = Undo.AddComponent<QAAnswerSpeech>(question.gameObject);
            Undo.RecordObject(speech, UndoName);
            speech.controller = view.controller;
            speech.voiceInput = view.voiceInput;
            speech.answerBody = view.answerBody;
            Undo.RecordObject(view, UndoName);
            view.speech = speech;
            view.speechButton = button;
            SetClick(button, speech.OnButtonClicked);
            SetActive(button.gameObject, false);
            EditorSceneManager.MarkSceneDirty(question.gameObject.scene);
            log.AppendLine("问答面板（回答朗读）：QAAnswerSpeech、右列「" + QAAnswerSpeech.StopLabel + " / " + QAAnswerSpeech.SpeakLabel + "」" + SpeechButtonPosition + "。");
            return speech;
        }

        /// <summary>
        /// RAGFlow 接入：右列「改地址」、卡片里的数字键盘（QAServerKeypad）、底部一行的测试结果和「测试」「保存」，
        /// 以及挂在问答面板上的 QAServerEditor。全部初始隐藏，运行时由 QAPanelView / QAServerEditor 打开。可以重复执行。
        /// </summary>
        static void BuildServerEditor(Transform question, RectTransform card, QAPanelView view, UITheme theme, StringBuilder log)
        {
            // 卡片中心在面板里的位置（卡片贴着面板上边，pivot 在上边中点）。
            var parent = (RectTransform)card.parent;
            Vector2 anchor = new Vector2((card.anchorMin.x - 0.5f) * parent.rect.width, (card.anchorMin.y - 0.5f) * parent.rect.height);
            Vector2 cardCenter = anchor + card.anchoredPosition + Vector2.Scale(new Vector2(0.5f, 0.5f) - card.pivot, card.sizeDelta);
            if (Vector2.Distance(cardCenter, new Vector2(-92f, 78f)) > 0.5f) log.AppendLine("WARN 回答卡片中心在 " + cardCenter + "（应为 (-92, 78)），键盘按实际位置摆放。");

            var editButton = IconButton(question, "QAServerEditButton", EditButtonPosition, SideButtonSize, "edit", "改地址", theme, false, false);

            var keypad = Ensure(card, "QAServerKeypad");
            Stretch(keypad); // 与卡片一样大：子物体的坐标 = 面板坐标 − 卡片中心
            var keys = new Button[KeyLabels.Length];
            for (int i = 0; i < KeyLabels.Length; i++)
            {
                var position = new Vector2(KeyColumns[i % 3], KeyRows[i / 3]) - cardCenter;
                keys[i] = TextButton(keypad, KeyName(KeyLabels[i]), position, KeySize, KeyLabels[i], theme);
            }
            var addressLabel = Ensure(keypad, "QAServerAddressLabel", typeof(TextMeshProUGUI));
            Place(addressLabel, AddressLabelPosition - cardCenter, new Vector2(AddressBoxSize.x, 44f));
            SetLabel(addressLabel, theme.bodyFont, "服务器 IP:端口", theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var box = Ensure(keypad, "QAServerAddressBox", typeof(Image));
            Place(box, AddressBoxPosition - cardCenter, AddressBoxSize);
            SetBar(box, theme, theme.inputColor);
            var address = Ensure(box, "QAServerAddressText", typeof(TextMeshProUGUI));
            Stretch(address);
            SetLabel(address, theme.bodyFont, "", theme.bodySize, theme.inputTextColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var addressTmp = address.GetComponent<TMP_Text>();
            addressTmp.richText = true; // 金色的光标「|」
            addressTmp.margin = new Vector4(16f, 0f, 12f, 0f);
            var backspace = IconButton(keypad, "QAServerBackspaceButton", BackspacePosition - cardCenter, SideButtonSize, "backspace", "退格", theme, false, false);
            var clear = TextButton(keypad, "QAServerClearButton", ClearPosition - cardCenter, SideButtonSize, "清空", theme);

            var strip = Ensure(question, "QAServerStatus", typeof(Image));
            Place(strip, InputPositionWithVoice, InputSizeWithVoice);
            SetBar(strip, theme, theme.cardColor);
            var status = Ensure(strip, "QAServerStatusText", typeof(TextMeshProUGUI));
            Stretch(status);
            SetLabel(status, theme.bodyFont, QAServerEditor.HintText, theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var statusTmp = status.GetComponent<TMP_Text>();
            statusTmp.margin = new Vector4(16f, 0f, 16f, 0f);
            statusTmp.overflowMode = TextOverflowModes.Truncate; // 一行放不下时截断（Full 没有省略号）
            var test = TextButton(question, "QAServerTestButton", TestButtonPosition, BottomButtonSize, "测试", theme);
            var save = TextButton(question, "QAServerSaveButton", SaveButtonPosition, BottomButtonSize, "保存", theme);

            var editor = question.GetComponent<QAServerEditor>();
            if (editor == null) editor = Undo.AddComponent<QAServerEditor>(question.gameObject);
            Undo.RecordObject(editor, UndoName);
            editor.theme = theme;
            editor.controller = view.controller;
            editor.keypad = keypad.gameObject;
            editor.addressText = addressTmp;
            editor.keys = keys;
            editor.backspaceButton = backspace;
            editor.clearButton = clear;
            editor.statusStrip = strip.gameObject;
            editor.statusText = statusTmp;
            editor.testButton = test;
            editor.saveButton = save;
            for (int i = 0; i < keys.Length; i++) SetClick(keys[i], editor.Type, KeyLabels[i]);
            SetClick(backspace, editor.Backspace);
            SetClick(clear, editor.Clear);
            SetClick(test, editor.Test);
            SetClick(save, editor.Save);
            SetClick(editButton, view.OnEditClicked);
            view.editButton = editButton;
            view.editor = editor;

            foreach (var go in new[] { editButton.gameObject, keypad.gameObject, strip.gameObject, test.gameObject, save.gameObject }) SetActive(go, false);
            log.AppendLine("问答面板（RAGFlow 接入）：「改地址」、数字小键盘 " + keys.Length + " 键、测试 / 保存；卡片中心 " + cardCenter + "。");
        }

        /// <summary>只有文字的按钮（颜色、字号由主题统一设置）。</summary>
        static Button TextButton(Transform parent, string name, Vector2 position, Vector2 size, string text, UITheme theme)
        {
            var button = Ensure(parent, name, typeof(Image), typeof(Button));
            Place(button, position, size);
            var label = Ensure(button, "Label", typeof(TextMeshProUGUI));
            Stretch(label);
            SetLabel(label, theme.bodyFont, text, theme.buttonLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            SetTarget(button);
            return button.GetComponent<Button>();
        }

        static RectTransform StateText(Transform parent, string name, TMP_FontAsset font, float size, Color color, string content, float height)
        {
            var rect = Ensure(parent, name, typeof(TextMeshProUGUI));
            Place(rect, Vector2.zero, new Vector2(ContentSize.x, height));
            SetLabel(rect, font, content, size, color, TextAlignmentOptions.Center, FontStyles.Normal);
            var text = rect.GetComponent<TMP_Text>();
            text.enableWordWrapping = true;
            text.margin = Vector4.zero;
            return rect;
        }

        /// <summary>图标 + 文字的按钮（与影像面板相同的排法）；iconRight 时图标在文字右边（「下一页」）。</summary>
        static Button IconButton(Transform parent, string name, Vector2 position, Vector2 size, string iconName, string text, UITheme theme, bool iconRight, bool primary)
        {
            var button = Ensure(parent, name, typeof(Image), typeof(Button));
            Place(button, position, size);
            float iconSize = size.y <= 64f ? 40f : 44f;
            float labelWidth = text.Length * theme.buttonLabelSize;
            float contentWidth = iconSize + 12f + labelWidth;
            float iconX = iconRight ? contentWidth / 2f - iconSize / 2f : -contentWidth / 2f + iconSize / 2f;
            float labelX = iconRight ? -contentWidth / 2f + labelWidth / 2f : contentWidth / 2f - labelWidth / 2f;
            var colors = primary ? theme.primaryButton : theme.secondaryButton;
            var icon = Ensure(button, "Icon", typeof(Image));
            Place(icon, new Vector2(iconX, 0f), new Vector2(iconSize, iconSize));
            SetIcon(icon, theme, iconName, colors.label);
            var label = Ensure(button, "Label", typeof(TextMeshProUGUI));
            Place(label, new Vector2(labelX, 0f), new Vector2(labelWidth + 8f, 64f));
            SetLabel(label, theme.bodyFont, text, theme.buttonLabelSize, colors.label, TextAlignmentOptions.Center, FontStyles.Bold);
            SetTarget(button);
            return button.GetComponent<Button>();
        }
    }
}
#endif
