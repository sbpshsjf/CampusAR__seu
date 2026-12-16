#if UNITY_EDITOR
using System.Linq;
using System.Text;
using SRTP.Tour.Exhibits;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static SRTP.Tour.Editor.ApplyTourLayout;

namespace SRTP.Tour.Editor.Exhibits
{
    /// <summary>
    /// 地标互动展品（2026-10-19）的场景部分，由 ApplyTourLayout.Apply() 调用；可以重复执行（对象按名字有则复用）。
    /// - PanelArea/ExhibitPanel：1100×880，中心在 Canvas 中心（比面板区高 100，上沿 440 不碰状态条）；
    ///   标题条（图标、站名、「重来」、「关闭」）、提示语、8 个动作按钮（位置由 ExhibitPanel 运行时排）、左右「转」、右下「示意模型」；
    /// - 场景根对象 TourExhibitStage（ExhibitStage + 目录）；
    /// 场景原有平行光在保护审计清单里，不改场景：运行时由 ExhibitStage 在 Awake 里让它不照第 29 层。
    /// </summary>
    public static class ApplyExhibitPanel
    {
        public const string PanelName = "ExhibitPanel", StageName = "TourExhibitStage";
        public const float HeaderY = 396f;

        public static ExhibitPanel Build(Transform area, Transform canvas, UITheme theme, StringBuilder log)
        {
            var titleFont = theme.titleFont != null ? theme.titleFont : theme.bodyFont;
            var panel = Ensure(area, PanelName, typeof(Image));
            Place(panel, new Vector2(0f, -PanelAreaPosition.y), ExhibitLayout.PanelSize);

            var icon = Ensure(panel, "ExhibitIcon", typeof(Image));
            Place(icon, new Vector2(-494f, HeaderY), new Vector2(52f, 52f));
            SetIcon(icon, theme, "touch_app", theme.accentColor);
            var title = Ensure(panel, "ExhibitTitle", typeof(TextMeshProUGUI));
            Place(title, new Vector2(-170f, HeaderY), new Vector2(560f, 72f));
            SetLabel(title, titleFont, "互动", theme.titleSize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);

            var reset = TextButton(panel, "ExhibitResetButton", new Vector2(266f, HeaderY), new Vector2(160f, 64f), "重来", theme);
            var close = TextButton(panel, "ExhibitCloseButton", ClosePosition + new Vector2(0f, HeaderY - ClosePosition.y), CloseSize, "关闭", theme);

            var hint = Ensure(panel, "ExhibitHint", typeof(TextMeshProUGUI));
            Place(hint, new Vector2(0f, -226f), new Vector2(1000f, 64f));
            SetLabel(hint, theme.bodyFont, "", theme.bodySize, theme.textColor, TextAlignmentOptions.Center, FontStyles.Normal);
            FitText(hint.GetComponent<TMP_Text>(), 24f, theme.bodySize, true); // 完成说明最长 40 多字：可换成两行、字号 24～32 自动缩
            var badge = Ensure(panel, "ExhibitBadge", typeof(TextMeshProUGUI));
            Place(badge, new Vector2(430f, -186f), new Vector2(200f, 40f));
            SetLabel(badge, theme.bodyFont, "示意模型", 28f, theme.secondaryTextColor, TextAlignmentOptions.MidlineRight, FontStyles.Normal);

            var actions = new Button[ExhibitPanel.MaxActions];
            for (int i = 0; i < actions.Length; i++)
                actions[i] = TextButton(panel, "ExhibitAction" + i, new Vector2(0f, ExhibitPanel.OneRowY), ExhibitPanel.ActionSize, "", theme);
            var left = IconButton(panel, "ExhibitRotateLeft", new Vector2(-ExhibitPanel.RotateX, ExhibitPanel.OneRowY), "chevron_left", true, theme);
            var right = IconButton(panel, "ExhibitRotateRight", new Vector2(ExhibitPanel.RotateX, ExhibitPanel.OneRowY), "chevron_right", false, theme);

            var component = panel.GetComponent<ExhibitPanel>();
            if (component == null) component = Undo.AddComponent<ExhibitPanel>(panel.gameObject);
            Undo.RecordObject(component, UndoName);
            component.theme = theme;
            component.titleText = title.GetComponent<TMP_Text>();
            component.hintText = hint.GetComponent<TMP_Text>();
            component.actionButtons = actions;
            component.rotateLeft = left;
            component.rotateRight = right;
            component.resetButton = reset;
            component.closeButton = close;
            SetActive(panel.gameObject, false);

            EnsureStage(canvas.gameObject.scene, log);
            log.AppendLine("互动展台：PanelArea/" + PanelName + " 1100×880、8 个动作按钮、左右转、重来、关闭；舞台 " + StageName + "。");
            return component;
        }

        static Button TextButton(Transform parent, string name, Vector2 position, Vector2 size, string text, UITheme theme)
        {
            var button = Ensure(parent, name, typeof(Image), typeof(Button));
            Place(button, position, size);
            var label = Ensure(button, "Text (TMP)", typeof(TextMeshProUGUI));
            Stretch(label);
            SetLabel(label, theme.bodyFont, text, theme.buttonLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            SetTarget(button);
            return button.GetComponent<Button>();
        }

        static void FitText(TMP_Text text, float min, float max, bool wrap)
        {
            Undo.RecordObject(text, UndoName);
            text.enableAutoSizing = true;
            text.fontSizeMin = min;
            text.fontSizeMax = max;
            text.enableWordWrapping = wrap;
            text.overflowMode = TextOverflowModes.Overflow;
        }

        /// <summary>「◀ 转」/「转 ▶」：图标 44 + 一个字，整体居中，和「详情」的翻页按钮同样做法。</summary>
        static Button IconButton(Transform parent, string name, Vector2 position, string iconName, bool iconLeft, UITheme theme)
        {
            var button = Ensure(parent, name, typeof(Image), typeof(Button));
            Place(button, position, ExhibitPanel.ActionSize);
            var icon = Ensure(button, "Icon", typeof(Image));
            Place(icon, new Vector2(iconLeft ? -26f : 26f, 0f), new Vector2(44f, 44f));
            SetIcon(icon, theme, iconName, theme.secondaryButton.label);
            var label = Ensure(button, "Label", typeof(TextMeshProUGUI));
            Place(label, new Vector2(iconLeft ? 18f : -18f, 0f), new Vector2(48f, 64f));
            SetLabel(label, theme.bodyFont, "转", theme.buttonLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            SetTarget(button);
            return button.GetComponent<Button>();
        }

        /// <summary>舞台根对象（ExhibitStage + 目录）。</summary>
        static void EnsureStage(UnityEngine.SceneManagement.Scene scene, StringBuilder log)
        {
            var root = EnsureRoot(scene, StageName, typeof(ExhibitStage));
            var stage = root.GetComponent<ExhibitStage>();
            var catalog = AssetDatabase.LoadAssetAtPath<ExhibitCatalog>(BuildExhibits.CatalogPath);
            if (catalog == null) log.AppendLine("WARN 没有展品目录 " + BuildExhibits.CatalogPath + "（先执行 SRTP/互动展品/生成全部模型）");
            if (stage.catalog != catalog)
            {
                Undo.RecordObject(stage, UndoName);
                stage.catalog = catalog;
            }
        }
    }
}
#endif
