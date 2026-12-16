#if UNITY_EDITOR
using System.Linq;
using System.Reflection;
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
    /// 叮东对话问答（2026-10-25，设计 §5、草稿 1 用户确认）：把问答面板 Canvas/PanelArea/Question 重排成「和叮东对话」。
    /// 坐标都是 Question 本地的设计单位（Canvas 缩放 0.001、距眼 2 m；Canvas y = Question y − 100）：
    /// 回答气泡在叮东头顶、游客气泡在它右上、语音 / 打字按钮在叮东脚下、「结束对话」在右上角；翻页、停止 / 朗读、来源行在气泡底行。
    /// 隐藏输入框、发送、服务器、改地址；加 ChatModeView 并接线。可以重复执行；只在 Edit Mode 下执行，场景只标记为已修改，不自动保存。
    /// </summary>
    public static class ApplyChatMode
    {
        public const string StandName = "ChatStand", VisitorName = "VisitorBubble", SourceLineName = "QASourceLine", TypeButtonName = "TypeButton", TailName = "BubbleTail";
        public static readonly Vector2 StandPosition = new Vector2(0f, -146f), StandSize = new Vector2(420f, 790f); // 叮东身体：中心仰角约 −7°，高约 22°
        public static readonly Vector2 BubblePosition = new Vector2(0f, 470f), BubbleSize = new Vector2(900f, 300f);
        public static readonly Vector2 ContentPosition = new Vector2(0f, 17f), ContentSize = new Vector2(840f, 236f); // 气泡里的内容区（TextCard 本地）
        public const float VisitorRight = 420f, VisitorHeight = ChatModeView.VisitorMinHeight;
        public const float VisitorY = ChatModeView.VisitorBottom + VisitorHeight / 2f;
        public static readonly Vector2 VoicePosition = new Vector2(0f, -640f), VoiceSize = new Vector2(240f, 80f);
        public static readonly Vector2 EndPosition = new Vector2(290f, -640f), EndSize = new Vector2(220f, 80f); // 追问卡换一个（2026-10-28，草稿 2 08A）：在「点我说话」右边、同一行
        public static readonly Vector2 PrevPosition = new Vector2(260f, 345f), NextPosition = new Vector2(400f, 345f), PagerButtonSize = new Vector2(80f, 44f);
        public static readonly Vector2 PagePosition = new Vector2(330f, 345f), PageSize = new Vector2(72f, 44f);
        public static readonly Vector2 SourcePosition = new Vector2(-270f, 345f), SourceSize = new Vector2(300f, 36f);
        public static readonly Vector2 SpeechPosition = new Vector2(148f, 345f), SpeechSize = new Vector2(110f, 44f);
        public static readonly Vector2 RetrySize = new Vector2(200f, 56f); // 气泡里「再试一次」只有文字（草稿 1 按比例约 200×56）
        public const float StateIconSize = 40f, StateGap = 6f;
        public static readonly Vector2 InputPosition = new Vector2(0f, -560f), InputSize = new Vector2(560f, 72f); // 「打字提问」时的输入框
        static readonly string[] HiddenChildren = { "SendButton", "QuestionInput", "QAServerButton", "QAServerEditButton", "QAServerStatus", "QAServerTestButton", "QAServerSaveButton", "VoiceStatusText" };

        [MenuItem("SRTP/界面/生成对话模式")]
        public static void ApplyMenu()
        {
            Debug.Log("[ApplyChatMode]\n" + Apply());
        }

        public static string Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return "Play Mode 下不执行：改动不会保存。";
            var view = Object.FindObjectsOfType<QAPanelView>(true).FirstOrDefault();
            var canvas = Object.FindObjectsOfType<Canvas>(true).FirstOrDefault();
            if (view == null || canvas == null) return "找不到问答面板（QAPanelView）或 Canvas，未执行。";
            var q = view.transform;
            var card = q.Find("TextCard");
            if (card == null) return "找不到 Question/TextCard，未执行。";
            var log = new StringBuilder();
            var theme = ApplyTourTheme.EnsureAssets(log);

            Undo.SetCurrentGroupName(UndoName);
            int group = Undo.GetCurrentGroup();

            // 回答气泡：TextCard 挪到叮东头顶，标题条和小键盘不要，内容区缩到气泡里，加一个尾巴指向叮东
            Place(card, BubblePosition, BubbleSize);
            foreach (var n in new[] { "AssistantHeader", "QAServerKeypad" })
            {
                var t = card.Find(n);
                if (t != null) SetActive(t.gameObject, false);
            }
            var content = card.Find("QAContent");
            if (content != null) Place(content, ContentPosition, ContentSize);
            var cardImage = card.GetComponent<Image>();
            var tail = Ensure(card, TailName, typeof(Image));
            Place(tail, new Vector2(0f, -BubbleSize.y / 2f), new Vector2(44f, 44f));
            Undo.RecordObject(tail, UndoName);
            tail.localRotation = Quaternion.Euler(0f, 0f, 45f);
            var tailImage = tail.GetComponent<Image>();
            Undo.RecordObject(tailImage, UndoName);
            tailImage.sprite = theme.roundSprite;
            tailImage.type = Image.Type.Sliced;
            tailImage.pixelsPerUnitMultiplier = 4f;
            tailImage.color = cardImage != null ? cardImage.color : theme.cardColor;
            tailImage.raycastTarget = false;
            if (tail.GetSiblingIndex() != 0) { Undo.SetTransformParent(tail, card, UndoName); tail.SetSiblingIndex(0); }

            // 原来问答面板的底板（盖满面板区）不要了：对话时只有气泡和叮东
            var panelImage = q.GetComponent<Image>();
            if (panelImage != null && (panelImage.enabled || panelImage.raycastTarget)) { Undo.RecordObject(panelImage, UndoName); panelImage.enabled = false; panelImage.raycastTarget = false; }

            foreach (var n in HiddenChildren)
            {
                var t = q.Find(n);
                if (t != null) SetActive(t.gameObject, false);
            }

            // 叮东站位
            var stand = Ensure(q, StandName);
            Place(stand, StandPosition, StandSize);

            // 语音按钮：话筒图标 + 文字
            var voice = view.voiceButton;
            if (voice != null)
            {
                Place(voice.transform, VoicePosition, VoiceSize);
                var icon = Ensure(voice.transform, "Icon", typeof(Image));
                Place(icon, new Vector2(-74f, 0f), new Vector2(40f, 40f));
                SetIcon(icon, theme, "mic", theme.secondaryButton.label);
                var label = voice.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault();
                if (label != null) { Place(label.transform, new Vector2(22f, 0f), new Vector2(150f, VoiceSize.y)); SetText(label, QAPanelView.VoiceLabel); }
            }

            // 打字提问（语音不可用时代替语音按钮）
            var type = Ensure(q, TypeButtonName, typeof(Image), typeof(Button), typeof(UIFeedback));
            Place(type, VoicePosition, VoiceSize);
            CopyButtonLook(voice, type.GetComponent<Button>(), theme);
            var typeIcon = Ensure(type, "Icon", typeof(Image));
            Place(typeIcon, new Vector2(-74f, 0f), new Vector2(40f, 40f));
            SetIcon(typeIcon, theme, "keyboard", theme.secondaryButton.label);
            var typeLabel = Ensure(type, "Label", typeof(TextMeshProUGUI));
            Place(typeLabel, new Vector2(22f, 0f), new Vector2(150f, VoiceSize.y));
            SetLabel(typeLabel, theme.bodyFont, ChatModeView.TypeLabel, theme.buttonLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            SetActive(type.gameObject, false);

            // 结束对话
            var close = q.Find("QACloseButton");
            if (close != null)
            {
                Place(close, EndPosition, EndSize);
                var icon = Ensure(close, "Icon", typeof(Image));
                Place(icon, new Vector2(-70f, 0f), new Vector2(36f, 36f));
                SetIcon(icon, theme, "close", theme.secondaryButton.label);
                var label = close.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault();
                if (label != null) { Place(label.transform, new Vector2(20f, 0f), new Vector2(150f, EndSize.y)); SetText(label, ChatModeView.EndLabel); }
            }

            // 气泡底行：翻页（只有图标）、页码、停止 / 朗读、来源行
            PagerButton(view.prevButton, PrevPosition);
            PagerButton(view.nextButton, NextPosition);
            if (view.pageText != null) { Place(view.pageText.transform, PagePosition, PageSize); SetSize(view.pageText, ApplyTourTheme.CompactLabelSize); }
            if (view.speechButton != null)
            {
                Place(view.speechButton.transform, SpeechPosition, SpeechSize);
                var icon = view.speechButton.transform.Find("Icon");
                if (icon != null) Place(icon, new Vector2(-30f, 0f), new Vector2(28f, 28f));
                var label = view.speechButton.transform.Find("Label");
                if (label != null) { Place(label, new Vector2(16f, 0f), new Vector2(60f, SpeechSize.y)); SetSize(label.GetComponent<TMP_Text>(), ApplyTourTheme.CompactLabelSize); }
            }
            var source = Ensure(q, SourceLineName, typeof(TextMeshProUGUI));
            Place(source, SourcePosition, SourceSize);
            SetLabel(source, theme.bodyFont, "", ApplyTourTheme.CompactLabelSize, theme.secondaryTextColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var sourceText = source.GetComponent<TMP_Text>();
            sourceText.enableAutoSizing = true;
            sourceText.fontSizeMin = 16f;
            sourceText.fontSizeMax = ApplyTourTheme.CompactLabelSize;
            sourceText.overflowMode = TextOverflowModes.Ellipsis;
            SetActive(source.gameObject, false);

            // 失败 / 未设置等状态在气泡里排成一列（QAPanelView.Stack）：气泡内容区只有 236 高，按草稿 1 用小图标、小间距、只有文字的「再试一次」
            Undo.RecordObject(view, UndoName);
            view.iconSize = StateIconSize;
            view.stackGap = StateGap;
            if (view.retryButton != null)
            {
                var retry = (RectTransform)view.retryButton.transform;
                retry.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, RetrySize.x);
                retry.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, RetrySize.y);
                var icon = retry.Find("Icon");
                if (icon != null) SetActive(icon.gameObject, false);
                var label = view.retryButton.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault();
                if (label != null)
                {
                    Place(label.transform, Vector2.zero, RetrySize);
                    SetText(label, QAPanelView.RetryLabel);
                    SetSize(label, ApplyTourTheme.CompactLabelSize);
                }
            }

            // 输入框（只在打字提问时出现）摆到语音按钮上方
            Undo.RecordObject(view, UndoName);
            view.inputPositionWithVoice = view.inputPositionTextOnly = InputPosition;
            view.inputSizeWithVoice = view.inputSizeTextOnly = InputSize;
            view.sourceLine = sourceText;

            // ChatModeView
            var chat = q.GetComponent<ChatModeView>();
            if (chat == null) chat = Undo.AddComponent<ChatModeView>(q.gameObject);
            Undo.RecordObject(chat, UndoName);
            chat.view = view;
            chat.controller = Object.FindObjectsOfType<QAPanelController>(true).FirstOrDefault();
            chat.voiceInput = view.voiceInput;
            chat.stand = stand;
            chat.typeButton = type.GetComponent<Button>();
            chat.hideWhileChatting = new[] { "TopStatusBar", "HintText" }.Select(n => canvas.transform.Find(n)).Where(t => t != null).Select(t => t.gameObject).ToArray();
            if (chat.hideWhileChatting.Length != 2) log.AppendLine("WARN 对话时要隐藏的状态条 / 提示行没找全：" + chat.hideWhileChatting.Length);
            SetClick(chat.typeButton, chat.OnTypeClicked);
            ApplyVisitorBubble(chat, theme);

            Undo.CollapseUndoOperations(group);
            EditorSceneManager.MarkSceneDirty(q.gameObject.scene);
            RebuildTitleFont(theme, log);
            log.AppendLine("对话模式：回答气泡 " + BubbleSize + "、游客气泡、语音 / 打字按钮、结束对话、来源行，ChatModeView 已接线。");
            return log.ToString();
        }

        /// <summary>单独更新游客气泡，供已有问答场景更新。</summary>
        public static void ApplyVisitorBubble(ChatModeView chat, UITheme theme)
        {
            var visitor = Ensure(chat.transform, VisitorName, typeof(Image));
            Place(visitor, new Vector2(VisitorRight - 200f, VisitorY), new Vector2(400f, VisitorHeight));
            var background = visitor.GetComponent<Image>();
            Undo.RecordObject(background, UndoName);
            background.sprite = theme.roundSprite;
            background.type = Image.Type.Sliced;
            background.pixelsPerUnitMultiplier = ApplyTourTheme.RoundMultiplier(VisitorHeight);
            background.color = theme.accentColor;
            background.raycastTarget = false;

            var label = Ensure(visitor, "VisitorText", typeof(TextMeshProUGUI));
            Stretch(label);
            var inset = new Vector2(ChatModeView.VisitorPaddingX, ChatModeView.VisitorPaddingY);
            label.offsetMin = inset;
            label.offsetMax = -inset;
            SetLabel(label, theme.bodyFont, "", ChatModeView.VisitorFontSize, theme.onAccentTextColor, TextAlignmentOptions.Center, FontStyles.Bold);
            var text = label.GetComponent<TMP_Text>();
            text.enableAutoSizing = false;
            text.enableWordWrapping = true;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.richText = false;
            text.parseCtrlCharacters = false;
            text.margin = Vector4.zero;

            Undo.RecordObject(chat, UndoName);
            chat.visitorBubble = visitor.gameObject;
            chat.visitorText = text;
            chat.visitorRight = VisitorRight;
            SetActive(visitor.gameObject, false);
            EditorSceneManager.MarkSceneDirty(chat.gameObject.scene);
        }

        static void SetText(TMP_Text text, string value)
        {
            if (text == null || text.text == value) return;
            Undo.RecordObject(text, UndoName);
            text.text = value;
        }

        static void SetSize(TMP_Text text, float size)
        {
            if (text == null) return;
            Undo.RecordObject(text, UndoName);
            text.enableAutoSizing = false;
            text.fontSize = size;
        }

        /// <summary>翻页按钮：只留图标，居中。</summary>
        static void PagerButton(Button button, Vector2 position)
        {
            if (button == null) return;
            Place(button.transform, position, PagerButtonSize);
            var icon = button.transform.Find("Icon");
            if (icon != null) Place(icon, Vector2.zero, new Vector2(36f, 36f));
            var label = button.transform.Find("Label");
            if (label != null) SetActive(label.gameObject, false);
        }

        static void CopyButtonLook(Button from, Button to, UITheme theme)
        {
            var image = to.GetComponent<Image>();
            var src = from != null ? from.GetComponent<Image>() : null;
            Undo.RecordObject(image, UndoName);
            image.sprite = src != null ? src.sprite : theme.roundSprite;
            image.type = src != null ? src.type : Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = src != null ? src.pixelsPerUnitMultiplier : 1f;
            image.color = Color.white;
            image.raycastTarget = true;
            Undo.RecordObject(to, UndoName);
            to.transition = Selectable.Transition.ColorTint;
            to.colors = from != null ? from.colors : theme.MakeColorBlock(theme.secondaryButton, to.colors);
            SetTarget(to.transform);
            var feedback = to.GetComponent<UIFeedback>();
            Undo.RecordObject(feedback, UndoName);
            feedback.theme = theme;
            feedback.scaleOnHover = true;
        }

        static void RebuildTitleFont(UITheme theme, StringBuilder log)
        {
            var method = typeof(ApplyTourTheme).GetMethod("EnsureTitleFont", BindingFlags.Static | BindingFlags.NonPublic);
            if (method == null) { log.AppendLine("WARN 找不到 ApplyTourTheme.EnsureTitleFont"); return; }
            var font = (TMP_FontAsset)method.Invoke(null, new object[] { theme.bodyFont, log });
            if (font != null && theme.titleFont != font)
            {
                theme.titleFont = font;
                EditorUtility.SetDirty(theme);
                AssetDatabase.SaveAssets();
            }
        }

        // ---------------------------------------------------------------- 给检查用

        static Rect RectIn(RectTransform rect, Transform space)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            float xMin = float.MaxValue, xMax = float.MinValue, yMin = float.MaxValue, yMax = float.MinValue;
            foreach (var c in corners)
            {
                var p = space.InverseTransformPoint(c);
                xMin = Mathf.Min(xMin, p.x); xMax = Mathf.Max(xMax, p.x); yMin = Mathf.Min(yMin, p.y); yMax = Mathf.Max(yMax, p.y);
            }
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        /// <summary>这个元素整个在回答气泡（TextCard）里。</summary>
        public static bool InsideBubble(RectTransform rect)
        {
            var view = Object.FindObjectsOfType<QAPanelView>(true).FirstOrDefault();
            var card = view != null ? view.transform.Find("TextCard") as RectTransform : null;
            if (card == null || rect == null) return false;
            var r = RectIn(rect, view.transform);
            var c = RectIn(card, view.transform);
            return r.xMin >= c.xMin - 0.5f && r.xMax <= c.xMax + 0.5f && r.yMin >= c.yMin - 0.5f && r.yMax <= c.yMax + 0.5f;
        }

        /// <summary>两个元素在问答面板里的矩形是否重叠（文字按实际排版高度算）。</summary>
        public static bool Overlaps(RectTransform a, RectTransform b)
        {
            var view = Object.FindObjectsOfType<QAPanelView>(true).FirstOrDefault();
            if (view == null || a == null || b == null) return false;
            var ra = TextRect(a, view.transform);
            var rb = TextRect(b, view.transform);
            return ra.xMax > rb.xMin && ra.xMin < rb.xMax && ra.yMax > rb.yMin && ra.yMin < rb.yMax;
        }

        static Rect TextRect(RectTransform rect, Transform space)
        {
            var r = RectIn(rect, space);
            var text = rect.GetComponent<TMP_Text>();
            if (text == null || string.IsNullOrEmpty(text.text)) return r;
            float used = Mathf.Min(r.height, text.GetPreferredValues(text.text, r.width, 0f).y);
            return text.alignment == TextAlignmentOptions.TopLeft || text.alignment == TextAlignmentOptions.Top || text.alignment == TextAlignmentOptions.TopRight
                ? Rect.MinMaxRect(r.xMin, r.yMax - used, r.xMax, r.yMax)
                : Rect.MinMaxRect(r.xMin, r.center.y - used / 2f, r.xMax, r.center.y + used / 2f);
        }
    }
}
#endif
