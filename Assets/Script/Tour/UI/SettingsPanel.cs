using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 设置面板（任务 12）：讲解音量、音效音量、背景音乐、字幕、识别后自动讲解、字号，以及「新手引导」「恢复默认」。
    /// 由导航栏「设置」打开（PanelManager 的 settings 入口）。
    ///
    /// - 音量用「－ / ＋」按钮和 10 格分段显示（不用 Slider：手柄射线没有拖动事件），到头的按钮禁用；
    /// - 开关和字号用两个并排的按钮，当前选中的一个是金色；
    /// - 按钮只改 TourSettings（PlayerPrefs），各功能订阅 TourSettings.Changed 立即生效；面板也订阅它刷新显示，
    ///   所以别处改了设置（例如回归检查、恢复默认）面板上也立即反映出来。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SettingsPanel : MonoBehaviour
    {
        [Serializable]
        public sealed class VolumeRow
        {
            public Button minusButton;
            public Button plusButton;
            [Tooltip("10 格分段，第 i 格在音量 ≥ i + 1 格时点亮")]
            public Image[] segments = new Image[0];
            public TMP_Text valueText;
        }

        [Serializable]
        public sealed class ChoiceRow
        {
            [Tooltip("左边的按钮：「开」或「标准」")]
            public Button firstButton;
            [Tooltip("右边的按钮：「关」或「大」")]
            public Button secondButton;
            public TMP_Text firstLabel;
            public TMP_Text secondLabel;
            [Tooltip("按钮右边的说明（可以为空）")]
            public TMP_Text note;
        }

        public UITheme theme;

        [Header("各行")]
        public VolumeRow narrationVolume = new VolumeRow();
        public VolumeRow effectsVolume = new VolumeRow();
        public ChoiceRow music = new ChoiceRow();
        public ChoiceRow subtitles = new ChoiceRow();
        public ChoiceRow autoNarrate = new ChoiceRow();
        public ChoiceRow textSize = new ChoiceRow();
        [Tooltip("字号一行右边的示例文字，跟着字号变大小")]
        public TMP_Text sampleText;
        public float standardSampleSize = 36f;
        public float largeSampleSize = 44f;

        [Header("标题行")]
        public Button onboardingButton;
        public Button resetButton;
        public Button closeButton;

        [Header("A/C 实验（2026-10-16）：研究会话里「识别后自动讲解」一行换成「结束参观」")]
        [Tooltip("「识别后自动讲解」整行（SettingsRow5）")]
        public GameObject autoNarrateRow;
        [Tooltip("「结束参观」整行（EndTourRow），平时停用")]
        public GameObject endTourRow;

        [Header("颜色与文字")]
        public Color segmentOffColor = new Color32(0x34, 0x4E, 0x74, 255);
        public string musicNote = "讲解、视频时调低";
        public string noMusicNote = "暂无音乐文件";

        void OnEnable()
        {
            TourSettings.Changed += Refresh;
            Refresh();
        }

        void OnDisable()
        {
            TourSettings.Changed -= Refresh;
        }

        // ------------------------------------------------------------ 按钮（onClick 由 ApplySettingsPanel 接好）

        public void OnNarrationMinus() { TourSettings.NarrationVolumeLevel = TourSettings.NarrationVolumeLevel - 1; }
        public void OnNarrationPlus() { TourSettings.NarrationVolumeLevel = TourSettings.NarrationVolumeLevel + 1; }
        public void OnEffectsMinus() { TourSettings.EffectsVolumeLevel = TourSettings.EffectsVolumeLevel - 1; }
        public void OnEffectsPlus() { TourSettings.EffectsVolumeLevel = TourSettings.EffectsVolumeLevel + 1; }
        public void OnMusicOn() { if (HasMusic) TourSettings.MusicOn = true; }
        public void OnMusicOff() { if (HasMusic) TourSettings.MusicOn = false; }
        public void OnSubtitlesOn() { TourSettings.SubtitlesOn = true; }
        public void OnSubtitlesOff() { TourSettings.SubtitlesOn = false; }
        public void OnAutoNarrateOn() { TourSettings.AutoNarrateOnFound = true; }
        public void OnAutoNarrateOff() { TourSettings.AutoNarrateOnFound = false; }
        public void OnTextStandard() { TourSettings.LargeText = false; }
        public void OnTextLarge() { TourSettings.LargeText = true; }

        public void OnResetClicked()
        {
            TourSettings.ResetToDefaults();
            Refresh();
        }

        /// <summary>「新手引导」：打开新手引导（任务 8 的 help 入口；导航栏上原来的「帮助」任务 12 换成了「设置」）。</summary>
        public void OnOnboardingClicked()
        {
            if (PanelManager.Instance != null) PanelManager.Instance.Open(PanelManager.HelpId);
        }

        public void OnCloseClicked()
        {
            if (PanelManager.Instance != null) PanelManager.Instance.CloseCurrent();
        }

        // ------------------------------------------------------------ 显示

        static bool HasMusic
        {
            get { return AudioFeedback.Instance != null && AudioFeedback.Instance.HasMusic; }
        }

        /// <summary>按当前设置刷新整个面板（回归检查也可以直接调用）。</summary>
        public void Refresh()
        {
            // A/C 实验：导览会话（A、C、普通导览）里选中即播，不需要「识别后自动讲解」；换成「结束参观」。
            bool tour = SRTP.Tour.Research.ResearchSession.TourRulesActive;
            if (autoNarrateRow != null && autoNarrateRow.activeSelf == tour) autoNarrateRow.SetActive(!tour);
            if (endTourRow != null && endTourRow.activeSelf != tour) endTourRow.SetActive(tour);
            ShowVolume(narrationVolume, TourSettings.NarrationVolumeLevel);
            ShowVolume(effectsVolume, TourSettings.EffectsVolumeLevel);

            bool hasMusic = HasMusic;
            ShowChoice(music, hasMusic && TourSettings.MusicOn, hasMusic);
            if (music.note != null) SetText(music.note, hasMusic ? musicNote : noMusicNote);
            ShowChoice(subtitles, TourSettings.SubtitlesOn, true);
            ShowChoice(autoNarrate, TourSettings.AutoNarrateOnFound, true);
            ShowChoice(textSize, !TourSettings.LargeText, true);
            if (sampleText != null)
            {
                float size = TourSettings.LargeText ? largeSampleSize : standardSampleSize;
                if (!Mathf.Approximately(sampleText.fontSize, size)) sampleText.fontSize = size;
            }
            if (resetButton != null)
            {
                resetButton.interactable = !TourSettings.AllDefault;
                SetContent(resetButton, resetButton.interactable);
            }
        }

        void ShowVolume(VolumeRow row, int level)
        {
            if (row == null) return;
            if (row.minusButton != null)
            {
                row.minusButton.interactable = level > 0;
                SetContent(row.minusButton, level > 0);
            }
            if (row.plusButton != null)
            {
                row.plusButton.interactable = level < TourSettings.VolumeSteps;
                SetContent(row.plusButton, level < TourSettings.VolumeSteps);
            }
            Color on = theme != null ? theme.accentColor : Color.yellow;
            for (int i = 0; i < row.segments.Length; i++)
            {
                if (row.segments[i] == null) continue;
                Color color = i < level ? on : segmentOffColor;
                if (row.segments[i].color != color) row.segments[i].color = color;
            }
            if (row.valueText != null) SetText(row.valueText, level * (100 / TourSettings.VolumeSteps) + "%");
        }

        /// <summary>两个并排的按钮：选中的一个用主按钮（金色）配色；enabled 为 false 时两个都禁用（例如没有音乐文件）。</summary>
        void ShowChoice(ChoiceRow row, bool firstSelected, bool enabled)
        {
            if (row == null) return;
            Style(row.firstButton, row.firstLabel, enabled && firstSelected, enabled);
            Style(row.secondButton, row.secondLabel, enabled && !firstSelected, enabled);
        }

        void Style(Button button, TMP_Text label, bool selected, bool enabled)
        {
            if (button == null) return;
            button.interactable = enabled;
            if (theme == null) return;
            var colors = selected ? theme.primaryButton : theme.secondaryButton;
            var block = theme.MakeColorBlock(colors, button.colors);
            if (button.colors != block) button.colors = block;
            if (label == null) return;
            Color content = colors.label;
            if (!enabled)
            {
                content = theme.secondaryTextColor;
                content.a = 0.45f;
            }
            if (label.color != content) label.color = content;
        }

        /// <summary>次要按钮上的图标和文字：禁用时用次要文字色、45% 不透明度（与导航栏的禁用按钮一致）。</summary>
        void SetContent(Button button, bool enabled)
        {
            if (theme == null) return;
            Color content = theme.secondaryButton.label;
            if (!enabled)
            {
                content = theme.secondaryTextColor;
                content.a = 0.45f;
            }
            foreach (var graphic in button.GetComponentsInChildren<Graphic>(true))
                if (graphic != button.targetGraphic && graphic.color != content) graphic.color = content;
        }

        /// <summary>某个两选一的行当前选中左边（「开」「标准」）还是右边，给回归检查用：1 = 左，2 = 右，0 = 都没选（禁用）。</summary>
        public int SelectedOf(ChoiceRow row)
        {
            if (row == null || row.firstButton == null || !row.firstButton.interactable) return 0;
            return theme != null && row.firstButton.colors.normalColor == theme.primaryButton.normal ? 1 : 2;
        }

        static void SetText(TMP_Text target, string value)
        {
            if (target != null && target.text != value) target.text = value;
        }
    }
}
