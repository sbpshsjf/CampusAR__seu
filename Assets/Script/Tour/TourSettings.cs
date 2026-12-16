using System;
using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 导览的用户设置，保存在 PlayerPrefs。任务 5 加了"识别后自动讲解"；任务 12 的设置面板加了
    /// 讲解音量、音效音量、背景音乐、字幕和字号。界面上的开关只改这里的属性，
    /// 各功能订阅 Changed 立即生效（音量和音乐：AudioFeedback；字幕和字号：讲解面板、气泡、详情、问答）。
    /// </summary>
    public static class TourSettings
    {
        public const string AutoNarrateKey = "tour.autoNarrateOnFound";
        // 任务 12
        public const string NarrationVolumeKey = "tour.narrationVolume";
        public const string EffectsVolumeKey = "tour.effectsVolume";
        public const string MusicOnKey = "tour.musicOn";
        public const string SubtitlesOnKey = "tour.subtitlesOn";
        public const string LargeTextKey = "tour.largeText";

        /// <summary>音量分 10 格（每格 10%），0 格是静音。</summary>
        public const int VolumeSteps = 10;
        public const int DefaultNarrationVolume = 10;
        public const int DefaultEffectsVolume = 10;
        public const bool DefaultMusicOn = true;
        public const bool DefaultSubtitlesOn = true;
        public const bool DefaultAutoNarrate = false;
        public const bool DefaultLargeText = false;

        /// <summary>全部设置项的 PlayerPrefs 键（回归备份、还原用户设置时用）。</summary>
        public static readonly string[] AllKeys = { NarrationVolumeKey, EffectsVolumeKey, MusicOnKey, SubtitlesOnKey, AutoNarrateKey, LargeTextKey };

        /// <summary>任何一项设置改变后触发。</summary>
        public static event Action Changed;

        /// <summary>
        /// 识别到地标后自动开始讲解。默认关闭。
        /// 打开后的行为与把每个地标的 LandmarkNarration.autoPlayOnFound 勾上相同（由 NarrationAutoPlay 执行）。
        /// </summary>
        public static bool AutoNarrateOnFound
        {
            get { return GetBool(AutoNarrateKey, DefaultAutoNarrate); }
            set { SetBool(AutoNarrateKey, value, DefaultAutoNarrate); }
        }

        /// <summary>讲解音量（0～10 格）。也控制视频的声音（用户 2026-10-07 确认）。</summary>
        public static int NarrationVolumeLevel
        {
            get { return GetLevel(NarrationVolumeKey, DefaultNarrationVolume); }
            set { SetLevel(NarrationVolumeKey, value, DefaultNarrationVolume); }
        }

        /// <summary>音效音量（0～10 格）：悬停、点击、打开面板、识别成功、答对、答错、集章。</summary>
        public static int EffectsVolumeLevel
        {
            get { return GetLevel(EffectsVolumeKey, DefaultEffectsVolume); }
            set { SetLevel(EffectsVolumeKey, value, DefaultEffectsVolume); }
        }

        public static float NarrationVolume { get { return NarrationVolumeLevel / (float)VolumeSteps; } }
        public static float EffectsVolume { get { return EffectsVolumeLevel / (float)VolumeSteps; } }

        /// <summary>背景音乐开关。默认打开（没有音乐文件时不起作用）。</summary>
        public static bool MusicOn
        {
            get { return GetBool(MusicOnKey, DefaultMusicOn); }
            set { SetBool(MusicOnKey, value, DefaultMusicOn); }
        }

        /// <summary>字幕开关：讲解面板的字幕和数字人头顶的字幕气泡。默认打开。</summary>
        public static bool SubtitlesOn
        {
            get { return GetBool(SubtitlesOnKey, DefaultSubtitlesOn); }
            set { SetBool(SubtitlesOnKey, value, DefaultSubtitlesOn); }
        }

        /// <summary>字号「大」：放大讲解字幕、气泡、详情正文和问答回答。默认「标准」。</summary>
        public static bool LargeText
        {
            get { return GetBool(LargeTextKey, DefaultLargeText); }
            set { SetBool(LargeTextKey, value, DefaultLargeText); }
        }

        /// <summary>全部恢复默认（删掉保存的键）。</summary>
        public static void ResetToDefaults()
        {
            bool changed = false;
            foreach (string key in AllKeys)
            {
                if (!PlayerPrefs.HasKey(key)) continue;
                PlayerPrefs.DeleteKey(key);
                changed = true;
            }
            if (!changed) return;
            PlayerPrefs.Save();
            RaiseChanged();
        }

        /// <summary>所有设置都是默认值。</summary>
        public static bool AllDefault
        {
            get
            {
                return NarrationVolumeLevel == DefaultNarrationVolume && EffectsVolumeLevel == DefaultEffectsVolume && MusicOn == DefaultMusicOn
                    && SubtitlesOn == DefaultSubtitlesOn && AutoNarrateOnFound == DefaultAutoNarrate && LargeText == DefaultLargeText;
            }
        }

        static bool GetBool(string key, bool fallback)
        {
            return PlayerPrefs.GetInt(key, fallback ? 1 : 0) != 0;
        }

        static void SetBool(string key, bool value, bool fallback)
        {
            if (value == GetBool(key, fallback)) return;
            PlayerPrefs.SetInt(key, value ? 1 : 0);
            PlayerPrefs.Save();
            RaiseChanged();
        }

        static int GetLevel(string key, int fallback)
        {
            return Mathf.Clamp(PlayerPrefs.GetInt(key, fallback), 0, VolumeSteps);
        }

        static void SetLevel(string key, int value, int fallback)
        {
            value = Mathf.Clamp(value, 0, VolumeSteps);
            if (value == GetLevel(key, fallback)) return;
            PlayerPrefs.SetInt(key, value);
            PlayerPrefs.Save();
            RaiseChanged();
        }

        static void RaiseChanged()
        {
            if (Changed == null) return;
            // 订阅方抛出的异常只记日志，不影响其他订阅方和设置本身（与任务 8、9、11 的事件做法相同）。
            foreach (Action handler in Changed.GetInvocationList())
            {
                try { handler(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }
}
