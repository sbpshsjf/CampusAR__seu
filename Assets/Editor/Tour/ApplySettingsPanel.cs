#if UNITY_EDITOR
using System.Linq;
using System.Text;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using static SRTP.Tour.Editor.ApplyTourLayout;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 12：设置面板、讲解面板的「字幕已关闭」、声音（TourAudio 物体上的 AudioFeedback、主题里的音效音量、背景音乐）。
    /// 由 ApplyTourLayout.Apply() 调用（菜单 SRTP/UI 主题/套用主界面布局），也可以用菜单
    /// SRTP/内容/套用设置面板与声音（任务 12）单独执行，后者同样走一遍完整的布局和主题。可以重复执行。
    /// 坐标以设置面板（1100×640）中心为原点，草稿见 DevScreenshots/任务12/草稿/（用户 2026-10-07 选定方案）。
    /// </summary>
    public static class ApplySettingsPanel
    {
        public const string MusicPath = "Assets/Tour/Audio/tour_bgm_loop.wav";
        const string SoundRoot = "Assets/ThirdParty/KenneyInterfaceSounds/Audio/";

        // 6 行：讲解音量、音效音量、背景音乐、字幕、识别后自动讲解、字号。行卡片 1052×76，行距 82。
        public static readonly float[] RowY = { 170f, 88f, 6f, -76f, -158f, -240f };
        public static readonly Vector2 RowSize = new Vector2(1052f, 76f);
        public static readonly Vector2 ControlSize = new Vector2(160f, 64f);
        // 行内（行中心为原点）：图标、名称、音量百分比、「－」、10 格分段、「＋」；两选一的两个按钮和说明。
        const float IconX = -470f, LabelLeft = -438f, ValueRight = -184f;
        const float FirstX = -84f, SecondX = 92f, PlusX = 422f;
        const float SegmentLeft = 12f, SegmentWidth = 26f, SegmentHeight = 36f, SegmentStep = 32f;
        const float NoteLeft = 188f, NoteWidth = 314f;
        // 标题行：「新手引导」「恢复默认」「关闭」，间距 16。
        public static readonly Vector2 OnboardingPosition = new Vector2(94f, 264f);
        public static readonly Vector2 ResetPosition = new Vector2(270f, 264f);

        /// <summary>
        /// 音效的统一音量（任务 12 按实测响度定，见开发日志）：主题里的基础音量，实际音量再乘设置里的「音效音量」。
        /// 响度按 50 ms 窗口的最大 RMS × 基础音量：悬停约 0.032、点击约 0.045、打开面板约 0.062、四种提示音 0.16～0.19。
        /// </summary>
        public static readonly float HoverVolume = 0.25f, ClickVolume = 0.7f, PanelOpenVolume = 0.3f,
            TargetFoundVolume = 0.45f, SuccessVolume = 0.4f, ErrorVolume = 0.85f, StampVolume = 0.5f;

        [MenuItem("SRTP/内容/套用设置面板与声音（任务 12）")]
        public static void ApplyMenu()
        {
            Debug.Log("[ApplySettingsPanel]\n" + ApplyTourLayout.Apply());
        }

        // ---------------------------------------------------------------- 设置面板

        public static SettingsPanel Build(Transform area, UITheme theme, StringBuilder log)
        {
            var titleFont = theme.titleFont != null ? theme.titleFont : theme.bodyFont;
            var panel = Ensure(area, "SettingsPanel", typeof(Image));
            Stretch(panel);

            var icon = Ensure(panel, "SettingsIcon", typeof(Image));
            Place(icon, new Vector2(-494f, 264f), new Vector2(52f, 52f));
            SetIcon(icon, theme, "settings", theme.accentColor);
            var title = Ensure(panel, "SettingsTitle", typeof(TextMeshProUGUI));
            Place(title, new Vector2(-268f, 264f), new Vector2(380f, 72f));
            SetLabel(title, titleFont, "设置", theme.titleSize, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);

            var onboarding = ApplyTourProgress.TextButton(panel, "SettingsOnboardingButton", OnboardingPosition, CloseSize, "新手引导", theme);
            var reset = ApplyTourProgress.TextButton(panel, "SettingsResetButton", ResetPosition, CloseSize, "恢复默认", theme);
            var close = ApplyTourProgress.TextButton(panel, "SettingsCloseButton", ClosePosition, CloseSize, "关闭", theme);

            var component = panel.GetComponent<SettingsPanel>();
            if (component == null) component = Undo.AddComponent<SettingsPanel>(panel.gameObject);
            Undo.RecordObject(component, UndoName);
            component.theme = theme;

            component.narrationVolume = VolumeRow(panel, 1, "record_voice_over", "讲解音量", "Narration", theme);
            component.effectsVolume = VolumeRow(panel, 2, "volume_up", "音效音量", "Effects", theme);
            component.music = ChoiceRow(panel, 3, "music_note", "背景音乐", "Music", "开", "关", "讲解、视频时调低", theme);
            component.subtitles = ChoiceRow(panel, 4, "subtitles", "字幕", "Subtitles", "开", "关", "含数字人气泡", theme);
            component.autoNarrate = ChoiceRow(panel, 5, "center_focus_strong", "识别后自动讲解", "AutoNarrate", "开", "关", null, theme);
            component.textSize = ChoiceRow(panel, 6, "format_size", "字号", "TextSize", "标准", "大", null, theme);

            var row6 = Find(panel, "SettingsRow6");
            var sample = Ensure(row6, "TextSizeSample", typeof(TextMeshProUGUI));
            Place(sample, new Vector2(NoteLeft + NoteWidth / 2f, 0f), new Vector2(NoteWidth, 60f));
            SetLabel(sample, theme.bodyFont, "示例：大礼堂", 36f, theme.secondaryTextColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            component.sampleText = sample.GetComponent<TMP_Text>();
            component.standardSampleSize = 36f;
            component.largeSampleSize = 44f;

            component.onboardingButton = onboarding;
            component.resetButton = reset;
            component.closeButton = close;
            component.musicNote = "讲解、视频时调低";
            component.noMusicNote = "暂无音乐文件";

            SetClick(component.narrationVolume.minusButton, component.OnNarrationMinus);
            SetClick(component.narrationVolume.plusButton, component.OnNarrationPlus);
            SetClick(component.effectsVolume.minusButton, component.OnEffectsMinus);
            SetClick(component.effectsVolume.plusButton, component.OnEffectsPlus);
            SetClick(component.music.firstButton, component.OnMusicOn);
            SetClick(component.music.secondButton, component.OnMusicOff);
            SetClick(component.subtitles.firstButton, component.OnSubtitlesOn);
            SetClick(component.subtitles.secondButton, component.OnSubtitlesOff);
            SetClick(component.autoNarrate.firstButton, component.OnAutoNarrateOn);
            SetClick(component.autoNarrate.secondButton, component.OnAutoNarrateOff);
            SetClick(component.textSize.firstButton, component.OnTextStandard);
            SetClick(component.textSize.secondButton, component.OnTextLarge);
            SetClick(onboarding, component.OnOnboardingClicked);
            SetClick(reset, component.OnResetClicked);
            SetClick(close, component.OnCloseClicked);

            SetActive(panel.gameObject, false);
            log.AppendLine("设置面板：6 行（讲解音量、音效音量、背景音乐、字幕、识别后自动讲解、字号），标题行「新手引导」「恢复默认」「关闭」。");
            return component;
        }

        static RectTransform Row(Transform panel, int index, string iconName, string label, UITheme theme)
        {
            var row = Ensure(panel, "SettingsRow" + index, typeof(Image));
            Place(row, new Vector2(0f, RowY[index - 1]), RowSize);
            var icon = Ensure(row, "Icon", typeof(Image));
            Place(icon, new Vector2(IconX, 0f), new Vector2(40f, 40f));
            SetIcon(icon, theme, iconName, theme.accentColor);
            var text = Ensure(row, "Label", typeof(TextMeshProUGUI));
            Place(text, new Vector2(LabelLeft + 140f, 0f), new Vector2(280f, 60f));
            SetLabel(text, theme.bodyFont, label, 36f, theme.textColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            return row;
        }

        static SettingsPanel.VolumeRow VolumeRow(Transform panel, int index, string iconName, string label, string prefix, UITheme theme)
        {
            var row = Row(panel, index, iconName, label, theme);
            var value = Ensure(row, "Value", typeof(TextMeshProUGUI));
            Place(value, new Vector2(ValueRight - 50f, 0f), new Vector2(100f, 60f));
            SetLabel(value, theme.bodyFont, "100%", theme.bodySize, theme.accentColor, TextAlignmentOptions.MidlineRight, FontStyles.Bold);

            var minus = SymbolButton(row, prefix + "MinusButton", new Vector2(FirstX, 0f), "－", theme);
            var plus = SymbolButton(row, prefix + "PlusButton", new Vector2(PlusX, 0f), "＋", theme);
            var bar = Ensure(row, "Segments");
            Place(bar, new Vector2(SegmentLeft + (9 * SegmentStep + SegmentWidth) / 2f, 0f), new Vector2(9 * SegmentStep + SegmentWidth, SegmentHeight));
            var segments = new Image[TourSettings.VolumeSteps];
            for (int i = 0; i < segments.Length; i++)
            {
                var segment = Ensure(bar, "Segment" + (i + 1), typeof(Image));
                Place(segment, new Vector2(-(9 * SegmentStep) / 2f + i * SegmentStep, 0f), new Vector2(SegmentWidth, SegmentHeight));
                SetBar(segment, theme, theme.accentColor);
                var image = segment.GetComponent<Image>();
                image.pixelsPerUnitMultiplier = 3f; // 圆角从 16 缩到约 5，26 宽的小格不会被 9-slice 挤变形
                segments[i] = image;
            }
            return new SettingsPanel.VolumeRow
            {
                minusButton = minus,
                plusButton = plus,
                segments = segments,
                valueText = value.GetComponent<TMP_Text>(),
            };
        }

        static SettingsPanel.ChoiceRow ChoiceRow(Transform panel, int index, string iconName, string label, string prefix, string first, string second, string note, UITheme theme)
        {
            var row = Row(panel, index, iconName, label, theme);
            var firstButton = ApplyTourProgress.TextButton(row, prefix + "FirstButton", new Vector2(FirstX, 0f), ControlSize, first, theme);
            var secondButton = ApplyTourProgress.TextButton(row, prefix + "SecondButton", new Vector2(SecondX, 0f), ControlSize, second, theme);
            TMP_Text noteText = null;
            if (note != null)
            {
                var noteRect = Ensure(row, "Note", typeof(TextMeshProUGUI));
                Place(noteRect, new Vector2(NoteLeft + NoteWidth / 2f, 0f), new Vector2(NoteWidth, 60f));
                SetLabel(noteRect, theme.bodyFont, note, theme.bodySize, theme.secondaryTextColor, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                noteText = noteRect.GetComponent<TMP_Text>();
            }
            return new SettingsPanel.ChoiceRow
            {
                firstButton = firstButton,
                secondButton = secondButton,
                firstLabel = firstButton.GetComponentInChildren<TMP_Text>(true),
                secondLabel = secondButton.GetComponentInChildren<TMP_Text>(true),
                note = noteText,
            };
        }

        /// <summary>
        /// 只有一个符号的按钮（全角「－」「＋」，Full 字体里有），160×64；字号由 ApplyTourTheme 的 SymbolButtons 定为 44。
        /// 用文字不用图标：任务 3 的回归要求每个按钮都有 ≥ 32 号的文字（2026-10-07 第一次完整回归时发现）。
        /// </summary>
        static Button SymbolButton(Transform parent, string name, Vector2 position, string symbol, UITheme theme)
        {
            var button = Ensure(parent, name, typeof(Image), typeof(Button));
            Place(button, position, ControlSize);
            // 本任务第一版用的是图标子物体：去掉（只在本任务里建过，不是既有对象）。
            var oldIcon = button.Cast<Transform>().FirstOrDefault(t => t.name == "Icon");
            if (oldIcon != null) Undo.DestroyObjectImmediate(oldIcon.gameObject);
            var label = Ensure(button, "Label", typeof(TextMeshProUGUI));
            Stretch(label);
            SetLabel(label, theme.bodyFont, symbol, ApplyTourTheme.SymbolLabelSize, theme.secondaryButton.label, TextAlignmentOptions.Center, FontStyles.Bold);
            SetTarget(button);
            return button.GetComponent<Button>();
        }

        // ---------------------------------------------------------------- 讲解面板：字幕关闭时的显示

        /// <summary>讲解面板字幕卡片里的「字幕已关闭」（图标 + 一句话），平时停用，由 NarrationPlayerUI 开关。</summary>
        public static void BuildSubtitleOff(Transform narrationPanel, NarrationPlayerUI player, UITheme theme)
        {
            var card = Find(narrationPanel, "SubtitleCard");
            var group = Ensure(card, "SubtitleOff");
            Stretch(group);
            var icon = Ensure(group, "Icon", typeof(Image));
            Place(icon, new Vector2(0f, 32f), new Vector2(56f, 56f));
            SetIcon(icon, theme, "subtitles", theme.secondaryTextColor);
            var text = Ensure(group, "Text", typeof(TextMeshProUGUI));
            Place(text, new Vector2(0f, -30f), new Vector2(988f, 52f));
            SetLabel(text, theme.bodyFont, "字幕已关闭，可以在「设置」里打开", 36f, theme.secondaryTextColor, TextAlignmentOptions.Center, FontStyles.Normal);
            SetActive(group.gameObject, false);
            Undo.RecordObject(player, UndoName);
            player.subtitleOff = group.gameObject;
            player.largeSubtitleSize = 44f;
            player.largeSubtitleMinSize = 36f;
        }

        // ---------------------------------------------------------------- 声音

        /// <summary>
        /// 场景根下的 TourAudio（AudioFeedback）：主题、背景音乐；主题里的音效和音量按任务 12 的统一音量写入；
        /// 背景音乐的导入设置（Vorbis、Streaming）。
        /// </summary>
        public static AudioFeedback EnsureAudio(UnityEngine.SceneManagement.Scene scene, UITheme theme, StringBuilder log)
        {
            Undo.RecordObject(theme, UndoName);
            if (theme.stampClip == null) theme.stampClip = AssetDatabase.LoadAssetAtPath<AudioClip>(SoundRoot + "maximize_006.ogg");
            theme.hoverVolume = HoverVolume;
            theme.clickVolume = ClickVolume;
            theme.panelOpenVolume = PanelOpenVolume;
            theme.targetFoundVolume = TargetFoundVolume;
            theme.successVolume = SuccessVolume;
            theme.errorVolume = ErrorVolume;
            theme.stampVolume = StampVolume;
            EditorUtility.SetDirty(theme);
            AssetDatabase.SaveAssets();

            var music = ImportMusic(log);
            var go = EnsureRoot(scene, "TourAudio", typeof(AudioFeedback));
            var audio = go.GetComponent<AudioFeedback>();
            Undo.RecordObject(audio, UndoName);
            audio.theme = theme;
            audio.musicClip = music;
            audio.musicVolume = 0.2f;
            audio.duckedMusicVolume = 0.05f;
            audio.duckSeconds = 0.5f;
            audio.musicFadeSeconds = 1f;
            log.AppendLine("声音：TourAudio（AudioFeedback），背景音乐 " + (music != null ? music.name + " " + music.length.ToString("0.0") + " s" : "无") + "，默认 20%、讲解或视频播放时 5%。");
            return audio;
        }

        static AudioClip ImportMusic(StringBuilder log)
        {
            var importer = AssetImporter.GetAtPath(MusicPath) as AudioImporter;
            if (importer == null)
            {
                log.AppendLine("WARN 没有背景音乐文件 " + MusicPath + "：设置面板里的背景音乐开关不可点。");
                return null;
            }
            var settings = importer.defaultSampleSettings;
            bool changed = settings.loadType != AudioClipLoadType.Streaming || settings.compressionFormat != AudioCompressionFormat.Vorbis
                || !Mathf.Approximately(settings.quality, 0.5f) || settings.sampleRateSetting != AudioSampleRateSetting.PreserveSampleRate
                || importer.forceToMono;
            if (changed)
            {
                // 64 s 立体声：流式加载，不整段解压进内存；Vorbis 50% 质量约 1 MB。
                settings.loadType = AudioClipLoadType.Streaming;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.5f;
                settings.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                importer.defaultSampleSettings = settings;
                importer.forceToMono = false;
                importer.SaveAndReimport();
                log.AppendLine("背景音乐导入设置：Streaming + Vorbis 50%。");
            }
            return AssetDatabase.LoadAssetAtPath<AudioClip>(MusicPath);
        }
    }
}
#endif
