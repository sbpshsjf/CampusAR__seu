#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using SRTP.Tour.Dev;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.Video;
using Vuforia;
using Image = UnityEngine.UI.Image;
using Object = UnityEngine.Object;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 12 的一键回归检查：声音（AudioFeedback、背景音乐自动降低）和设置面板。
    /// - 静态：TourAudio 与背景音乐的导入设置；8 种音效都有音频、来自 Kenney Interface Sounds、音量与统一设计一致、响度有层次；
    ///   场景里所有 AudioSource 都是 2D（讲解保持 2D）；设置面板的布局（单 Canvas、按钮平贴且 ≥ 160×64、间距 ≥ 16、
    ///   没有滚动 / 拖动 / 下拉控件、装饰不接收射线）；导航栏「设置」和不在导航栏上的新手引导；新文字不缺字；
    ///   运行时脚本只经 AudioFeedback 播放音效；路线第 2.5 节的既有导览脚本没有改动。
    /// - Play Mode（识别大礼堂）：每一项设置用「射线点击」改动后立即生效（讲解 / 视频音量、音效音量、背景音乐开关、字幕、
    ///   识别后自动讲解、字号），音量到头的按钮禁用；讲解播放、暂停、播完，视频播放、关闭时背景音乐降到 5% 再恢复；
    ///   「恢复默认」「新手引导」；默认和改过两种状态的可点击性（E3c）和截图。
    /// - 退出前（RegisterBeforeExit）通过面板把设置改成非默认值；重启后（RegisterAfterRestart）核对设置仍然保留并且生效，
    ///   再用「恢复默认」改回来。回归开跑前用户自己的设置已由运行器备份，结束后还原。
    /// 菜单 SRTP/编辑器回归/声音与设置面板检查（静态）可以在 Edit Mode 下单独跑静态部分。
    /// </summary>
    static class TourTask12Checks
    {
        const float SimDistance = 0.5f;
        const float SimWidth = 0.283f;
        const string KenneySounds = "Assets/ThirdParty/KenneyInterfaceSounds/";
        const string UiSounds = "Assets/ui/Sounds/";
        // 退出前在设置面板里改成的值（重启后核对）
        const int PersistNarration = 6;
        const int PersistEffects = 3;

        /// <summary>路线第 2.5 节列出的既有导览脚本在任务 12 开工时的 SHA-256（本任务不改它们）。</summary>
        static readonly Dictionary<string, string> LegacyScripts = new Dictionary<string, string>
        {
            // 任务 D1（2026-10-10）对 AppContext、VuforiaTargetNarrationBinder 各新增了公开方法（CurrentOwner / TransferOwner、TakeOverLocation，
            // 原有方法不变），对 QAPanelController 按用户要求放开了 RAGFlow 接口未识别地标时的提问；这三个换成改动后的哈希。
            // 改动前的值：AppContext 7ffa14eeeb4e5783d4d4abc00d5b029642ffc688a77e021b10f839fc03785a83、
            // QAPanelController faf7bae25ebcb22c38bcfd6faf05229e92a6d194318e057e1ff4dd6f7308c588、
            // VuforiaTargetNarrationBinder 735704e407232383a2b508de892c614b11d7461b3f77dd73b08adecb76503bcc。
            { "Assets/Script/AppContext.cs", "808371a24b5b015fb02e92e06da95d17a18cf601893e56c5880aef3f10e91af3" },
            { "Assets/Script/GuideAvatarController.cs", "8a9614326f77602cfebd5eb240d3b941b11e992c11af75c3e44d4ab133ab5a21" },
            { "Assets/Script/GuideQuizDefaults.cs", "85e0bc06b097372487d59b19b0363dd24ea4fab361021b3d30d5b9838f54762f" },
            // A/C 实验（2026-10-16，计划任务 3）对 NarrationManager 只做了增量修改：播放序号 PlaybackSerial、事件 Transition、带原因的重载，
            // 原有方法只在执行处多发一个事件（Pause、Resume 从表达式体改成块体，行为不变）。改动前的值：e814476664924e87a4e1b02edae49f782b3ff3927a52e841191d5824549a4dae。
            { "Assets/Script/NarrationManager.cs", "8985b66e048ee53cf602e5e844c40eeb2b6c1ef17149d012e91a0fb04ca786f7" },
            { "Assets/Script/PlayMediaEntry.cs", "8a32c30683bfcceafc5068f046e44d03cdfb949417817ca874da7bf0ecd2f9fc" },
            // RAGFlow 接入（2026-10-08）按路线第 2.5 节对 QAPanelController 做了向后兼容的增量修改（新增接口、助手 ID、Key 属性和 RAGFlow 请求），
            // 这里换成改动后的哈希；任务 12 开工时的值是 68fa79ea3753d381cc904362608bdfce9df54907d7b6eed85b1b146d8cfc9351。
            // A/C 实验（2026-10-16，计划任务 4）：QAPanelController 新增 RequestSerial、Cancel、ResetToIdle、PauseNarrationInsteadOfStop 和在途请求的引用；
            // 唯一改动的原有行是 StopCurrentMedia（导览会话里暂停讲解，没有会话时照旧停止）。改动前的值：9a38728fb4279d27940704a4019fcd087a31cea9a4ffca9f5830bde622b2fc6b。
            // A/B/C（2026-10-17，计划任务 8）：新增静态钩子 RagflowBodyOverride（研究层带上本站最近几轮对话）；唯一改动的原有行是 SendRagflowRequest 里拼请求体的那一行
            // （先问钩子，返回 null 时照旧单轮）。改动前的值：3128d9d5f520deb58581fe5b8b938499e575c7705929808a54833a28f4b7f977。
            // 叮东对话问答（2026-10-25，计划任务 4）：新增 DeepSeek 问答——QaProtocol 加 Deepseek、QaFailureKind 加 Balance / RateLimit、
            // 静态钩子 DeepseekRequestOverride、属性 LastDeepseek、协程 SendDeepseekRequest；改动的原有行：MissingSetting 的地址行（DeepSeek 单独说明）+ 插入 DeepSeek 的 Key 判断、
            // 不重试的条件加 Balance、没识别地标也能问的条件加 Deepseek、分派处加 Deepseek 分支。改动前的值：4d54e79762f4156f0181cd4059d992031fcfd39edd6c777bd6742f4df31bae06。
            { "Assets/Script/QAPanelController.cs", "2f5e120191a5f14f63eb0036330e71dc37cca1c9e6951bf2812bb65241881006" },
            { "Assets/Script/QuizChallengeController.cs", "5a37a0969f38e7145916a9e83cc7cb2a342e5e199f1a8823d2fd947180ea2fa0" },
            { "Assets/Script/VoiceInputToQA.cs", "68b234670844d49c41b84f40f60d3b5b6a64f07e9676d4b77c070824fe59dcaa" },
            { "Assets/Script/VuforiaTargetNarrationBinder.cs", "8c0d20cc917665f0595b73405eab6c03c33b20ab8b64ce9a1d359ae99ea023df" },
        };

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("任务12 声音与设置面板", Run);
            TourEditorRegression.RegisterBeforeExit("任务12 通过设置面板改设置（带过重启）", BeforeExit);
            TourEditorRegression.RegisterAfterRestart("任务12 设置在重启后保留并生效", BeforeRestart, AfterRestart);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "任务12 " + title, problems);
        }

        static string Line(bool ok, string title, string detail)
        {
            return Line(ok, title, new[] { detail });
        }

        /// <summary>按 HandRay 的右手 pointerId 发点击（Button 不可交互时不会触发 onClick，与真机相同）。</summary>
        static void Click(Button button)
        {
            ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current) { pointerId = UIFeedback.RightPointerId }, ExecuteEvents.pointerClickHandler);
        }

        static void Hover(Button button, bool enter)
        {
            var data = new PointerEventData(EventSystem.current) { pointerId = UIFeedback.RightPointerId };
            if (enter) ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerEnterHandler);
            else ExecuteEvents.Execute(button.gameObject, data, ExecuteEvents.pointerExitHandler);
        }

        static string Sha256(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
        }

        static string Squash(string text)
        {
            return Regex.Replace(text ?? "", @"\s+", "");
        }

        static bool Near(float a, float b, float epsilon = 0.006f)
        {
            return Mathf.Abs(a - b) <= epsilon;
        }

        static UITheme LoadTheme()
        {
            return AssetDatabase.LoadAssetAtPath<UITheme>(ApplyTourTheme.ThemePath);
        }

        static readonly TourSound[] AllSounds = (TourSound[])Enum.GetValues(typeof(TourSound));

        static float DesignVolume(TourSound sound)
        {
            switch (sound)
            {
                case TourSound.Hover: return ApplySettingsPanel.HoverVolume;
                case TourSound.Click:
                case TourSound.Back: return ApplySettingsPanel.ClickVolume;
                case TourSound.PanelOpen: return ApplySettingsPanel.PanelOpenVolume;
                case TourSound.TargetFound: return ApplySettingsPanel.TargetFoundVolume;
                case TourSound.Correct: return ApplySettingsPanel.SuccessVolume;
                case TourSound.Wrong: return ApplySettingsPanel.ErrorVolume;
                default: return ApplySettingsPanel.StampVolume;
            }
        }

        static string NameOf(TourSound sound)
        {
            switch (sound)
            {
                case TourSound.Hover: return "悬停";
                case TourSound.Click: return "点击";
                case TourSound.Back: return "关闭 / 返回";
                case TourSound.PanelOpen: return "打开面板";
                case TourSound.TargetFound: return "识别成功";
                case TourSound.Correct: return "答对";
                case TourSound.Wrong: return "答错";
                default: return "集章";
            }
        }

        // ---------------------------------------------------------------- 静态检查

        [MenuItem("SRTP/编辑器回归/声音与设置面板检查（静态）")]
        static void StaticMenu()
        {
            var lines = StaticChecks();
            Debug.Log("[TourTask12Checks] " + (lines.Any(l => l.StartsWith("FAIL ")) ? "FAIL" : "PASS") + "\n" + string.Join("\n", lines));
        }

        public static List<string> StaticChecks()
        {
            var lines = new List<string>();
            lines.AddRange(AudioSetup());
            lines.AddRange(Sounds());
            lines.AddRange(Layout());
            lines.AddRange(Entries());
            lines.AddRange(Glyphs());
            lines.AddRange(SourceRules());
            lines.AddRange(SettingsRules());
            return lines;
        }

        /// <summary>TourAudio、背景音乐和它的导入设置；场景里的 AudioSource 全部是 2D。</summary>
        static List<string> AudioSetup()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var theme = LoadTheme();
            var audios = Object.FindObjectsOfType<AudioFeedback>(true);
            if (audios.Length != 1) problems.Add("AudioFeedback 数量 " + audios.Length + "（应为 1）");
            var audio = audios.FirstOrDefault();
            if (audio != null)
            {
                if (audio.transform.parent != null || audio.name != "TourAudio") problems.Add("AudioFeedback 应在场景根物体 TourAudio 上：" + TourLandmarkRules.PathOf(audio.transform));
                if (audio.theme != theme) problems.Add("AudioFeedback.theme 不是主题文件");
                if (audio.musicClip == null || AssetDatabase.GetAssetPath(audio.musicClip) != ApplySettingsPanel.MusicPath) problems.Add("背景音乐不是 " + ApplySettingsPanel.MusicPath);
                if (!Near(audio.musicVolume, 0.2f, 1e-4f) || !Near(audio.duckedMusicVolume, 0.05f, 1e-4f)) problems.Add("背景音乐音量 " + audio.musicVolume + " / 降低到 " + audio.duckedMusicVolume + "（应为 0.2 / 0.05）");
                // 场景里不预先放 AudioSource；Play Mode 下是运行时建的 2D 声源 Effects、Music，2026-10-19 起还有互动展品的循环声 ExhibitLoop。
                var sources = audio.GetComponentsInChildren<AudioSource>(true);
                if (!Application.isPlaying && sources.Length > 0) problems.Add("TourAudio 下不应预先放 AudioSource（运行时自己建 2D 的）");
                if (Application.isPlaying && (sources.Length != 3 || sources.Any(a => a.spatialBlend > 0f) || !sources.Any(a => a.name == "Effects") || !sources.Any(a => a.name == "Music" && a.loop) || !sources.Any(a => a.name == "ExhibitLoop" && a.loop)))
                    problems.Add("运行时 TourAudio 下应是 2D 的 Effects、循环的 Music 和 ExhibitLoop：" + string.Join("、", sources.Select(a => a.name).ToArray()));
            }
            var importer = AssetImporter.GetAtPath(ApplySettingsPanel.MusicPath) as AudioImporter;
            if (importer == null) problems.Add("没有背景音乐文件");
            else
            {
                var s = importer.defaultSampleSettings;
                if (s.loadType != AudioClipLoadType.Streaming || s.compressionFormat != AudioCompressionFormat.Vorbis || !Near(s.quality, 0.5f, 1e-3f))
                    problems.Add("背景音乐导入设置 " + s.loadType + " / " + s.compressionFormat + " / " + s.quality + "（应为 Streaming / Vorbis / 0.5）");
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ApplySettingsPanel.MusicPath);
                if (clip == null || clip.length < 30f || clip.channels != 2) problems.Add("背景音乐 " + (clip != null ? clip.length + " s / " + clip.channels + " 声道" : "读不到"));
            }
            lines.Add(Line(problems.Count == 0, "TourAudio（AudioFeedback）唯一；背景音乐 tour_bgm_loop 默认 20%、降到 5%，Streaming + Vorbis", problems));

            problems = new List<string>();
            int count = 0;
            foreach (var source in Object.FindObjectsOfType<AudioSource>(true))
            {
                if (!source.gameObject.scene.IsValid()) continue;
                count++;
                if (source.spatialBlend > 0f || source.spatialize) problems.Add(TourLandmarkRules.PathOf(source.transform) + " spatialBlend=" + source.spatialBlend + " spatialize=" + source.spatialize);
            }
            var manager = Object.FindObjectOfType<NarrationManager>(true);
            if (manager == null || manager.audioSource == null) problems.Add("找不到 NarrationManager.audioSource");
            lines.Add(Line(problems.Count == 0, "场景里 " + count + " 个 AudioSource 全部是 2D（讲解保持 2D：NarrationManager spatialBlend=0）", problems));
            return lines;
        }

        /// <summary>50 ms 窗口的最大 RMS，作为响度的近似。</summary>
        static float Loudness(AudioClip clip)
        {
            if (clip == null) return 0f;
            if (clip.loadState != AudioDataLoadState.Loaded) clip.LoadAudioData();
            var data = new float[clip.samples * clip.channels];
            if (!clip.GetData(data, 0)) return -1f;
            int channels = clip.channels;
            int window = Mathf.Max(1, (int)(0.05f * clip.frequency));
            double best = 0;
            for (int start = 0; start < clip.samples; start += window / 4)
            {
                double sum = 0;
                int n = 0;
                for (int f = start; f < Mathf.Min(clip.samples, start + window); f++)
                    for (int k = 0; k < channels; k++) { float x = data[f * channels + k]; sum += x * x; n++; }
                if (n > 0) best = Math.Max(best, Math.Sqrt(sum / n));
                if (start + window >= clip.samples) break;
            }
            return (float)best;
        }

        /// <summary>8 种音效：都有音频、来源、基础音量与统一设计一致、7 个事件各不相同、响度有层次。</summary>
        static List<string> Sounds()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var theme = LoadTheme();
            if (theme == null)
            {
                lines.Add(Line(false, "音效", new[] { "读不到主题文件" }));
                return lines;
            }
            var loud = new Dictionary<TourSound, float>();
            var table = new List<string>();
            foreach (var sound in AllSounds)
            {
                AudioClip clip;
                float volume;
                AudioFeedback.Resolve(theme, sound, out clip, out volume);
                string path = clip != null ? AssetDatabase.GetAssetPath(clip) : "";
                if (clip == null) { problems.Add(NameOf(sound) + "没有音频"); continue; }
                if (!path.StartsWith(KenneySounds) && !path.StartsWith(UiSounds)) problems.Add(NameOf(sound) + "的音频不是 Kenney Interface Sounds / Assets/ui/Sounds：" + path);
                if (!Near(volume, DesignVolume(sound), 1e-4f)) problems.Add(NameOf(sound) + "基础音量 " + volume + "，应为 " + DesignVolume(sound));
                float l = Loudness(clip);
                loud[sound] = l * volume;
                table.Add(NameOf(sound) + " " + clip.name + " ×" + volume.ToString("0.##") + " ≈ " + (l * volume).ToString("0.000"));
            }
            var required = new[] { TourSound.Hover, TourSound.Click, TourSound.PanelOpen, TourSound.TargetFound, TourSound.Correct, TourSound.Wrong, TourSound.Stamp };
            var clips = required.Select(s => { AudioClip c; float v; AudioFeedback.Resolve(theme, s, out c, out v); return c; }).Where(c => c != null).ToList();
            if (clips.Distinct().Count() != required.Length) problems.Add("7 个事件的音频有重复");
            lines.Add(Line(problems.Count == 0, "7 个事件各有一个音效（另有关闭 / 返回），来自 Kenney Interface Sounds，基础音量与统一设计一致", problems));
            lines.Add("INFO 任务12 音效响度（50 ms 最大 RMS × 基础音量）：" + string.Join("；", table.ToArray()));

            problems = new List<string>();
            if (loud.Count == AllSounds.Length)
            {
                float light = new[] { loud[TourSound.Hover], loud[TourSound.Click], loud[TourSound.Back] }.Max();
                var cues = new[] { loud[TourSound.TargetFound], loud[TourSound.Correct], loud[TourSound.Wrong], loud[TourSound.Stamp] };
                if (!(light < loud[TourSound.PanelOpen] && loud[TourSound.PanelOpen] < cues.Min())) problems.Add("层次不对：轻 " + light.ToString("0.000") + "、打开面板 " + loud[TourSound.PanelOpen].ToString("0.000") + "、提示音最小 " + cues.Min().ToString("0.000"));
                if (cues.Max() > cues.Min() * 1.5f) problems.Add("四种提示音响度相差超过 1.5 倍：" + string.Join(" / ", cues.Select(c => c.ToString("0.000")).ToArray()));
            }
            else problems.Add("有音效读不到");
            lines.Add(Line(problems.Count == 0, "响度有层次：悬停 / 点击 < 打开面板 < 识别成功 / 答对 / 答错 / 集章（四者相差 ≤ 1.5 倍）", problems));

            problems = new List<string>();
            foreach (var feedback in Object.FindObjectsOfType<UIFeedback>(true))
            {
                if (feedback.theme != theme) problems.Add(feedback.name + " 的主题不是主题文件");
                if (feedback.clickClipOverride != null && feedback.clickClipOverride != theme.backClip) problems.Add(feedback.name + " 用了主题之外的点击音效 " + feedback.clickClipOverride.name);
            }
            lines.Add(Line(problems.Count == 0, "按钮的点击音效只有「点击」和「关闭 / 返回」两种（都由 AudioFeedback 播放）", problems));
            return lines;
        }

        static Transform FindPanel()
        {
            var canvas = Object.FindObjectsOfType<Canvas>(true).FirstOrDefault();
            return canvas != null ? canvas.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "SettingsPanel" && t.parent != null && t.parent.name == "PanelArea") : null;
        }

        static List<string> Layout()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            int canvases = Object.FindObjectsOfType<Canvas>(true).Length;
            if (canvases != 1) problems.Add("Canvas 数量 " + canvases);
            var panel = FindPanel();
            if (panel == null)
            {
                lines.Add(Line(false, "设置面板", new[] { "找不到 PanelArea/SettingsPanel" }));
                return lines;
            }
            var settings = panel.GetComponent<SettingsPanel>();
            if (settings == null) problems.Add("SettingsPanel 上没有 SettingsPanel 组件");
            else
            {
                var missing = new List<string>();
                if (settings.theme != LoadTheme()) missing.Add("theme");
                foreach (var row in new[] { settings.narrationVolume, settings.effectsVolume })
                    if (row == null || row.minusButton == null || row.plusButton == null || row.valueText == null || row.segments == null || row.segments.Length != TourSettings.VolumeSteps || row.segments.Any(s => s == null))
                        missing.Add("音量行");
                foreach (var row in new[] { settings.music, settings.subtitles, settings.autoNarrate, settings.textSize })
                    if (row == null || row.firstButton == null || row.secondButton == null || row.firstLabel == null || row.secondLabel == null)
                        missing.Add("两选一的行");
                if (settings.music.note == null || settings.subtitles.note == null) missing.Add("说明文字");
                if (settings.sampleText == null) missing.Add("sampleText");
                if (settings.onboardingButton == null || settings.resetButton == null || settings.closeButton == null) missing.Add("标题行按钮");
                if (missing.Count > 0) problems.Add("SettingsPanel 引用为空：" + string.Join("、", missing.Distinct().ToArray()));
            }
            if (panel.gameObject.activeSelf) problems.Add("设置面板在场景里应是关着的");
            if (panel.GetComponent<UIPanelAnimator>() == null || panel.GetComponent<CanvasGroup>() == null) problems.Add("设置面板没有 UIPanelAnimator + CanvasGroup");
            var image = panel.GetComponent<Image>();
            if (image == null || !image.raycastTarget) problems.Add("设置面板底图要接收射线（模态面板，挡住下层按钮）");
            var rect = (RectTransform)panel;
            if (rect.anchorMin != Vector2.zero || rect.anchorMax != Vector2.one || rect.offsetMin != Vector2.zero || rect.offsetMax != Vector2.zero) problems.Add("设置面板没有铺满中央面板区");
            lines.Add(Line(problems.Count == 0, "设置面板：单 Canvas、在 PanelArea 里铺满 1100×640、平时关着、引用齐全", problems));

            // 按钮：15 个，平贴、≥ 160×64、在面板里、两两间距 ≥ 16；没有滚动 / 拖动 / 下拉；装饰不接收射线
            problems = new List<string>();
            // A/C 实验（2026-10-16）：「结束参观」一行（SettingsRowEndTour）只在研究会话里代替第 5 行显示，两行不会同时出现；
            // 这里只检查没有会话时的面板，不数那一行（它在会话里的布局由 TourResearchChecks 的 E3c 检查）。
            var endTourRow = panel.Find("SettingsRowEndTour");
            var buttons = panel.GetComponentsInChildren<Button>(true).Where(b => endTourRow == null || !b.transform.IsChildOf(endTourRow)).ToArray();
            if (buttons.Length != 15) problems.Add("按钮数 " + buttons.Length + "（应为 15：3 + 2×2 + 4×2）");
            var rects = new List<KeyValuePair<string, Rect>>();
            var corners = new Vector3[4];
            foreach (var button in buttons)
            {
                var r = (RectTransform)button.transform;
                if (r.rect.width < 160f - 0.01f || r.rect.height < 64f - 0.01f) problems.Add(button.name + " 尺寸 " + r.rect.size);
                for (var t = button.transform; t != null && t != panel.parent; t = t.parent)
                {
                    if (Mathf.Abs(t.localPosition.z) > 0.001f || Quaternion.Angle(t.localRotation, Quaternion.identity) > 0.01f || Vector3.Distance(t.localScale, Vector3.one) > 0.001f)
                    { problems.Add(button.name + " 或上级 " + t.name + " 不平贴（z / 旋转 / 缩放）"); break; }
                }
                if (button.GetComponent<UIFeedback>() == null) problems.Add(button.name + " 没有 UIFeedback");
                r.GetWorldCorners(corners);
                Vector2 min = panel.InverseTransformPoint(corners[0]);
                Vector2 max = panel.InverseTransformPoint(corners[2]);
                var box = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                if (box.xMin < -550f + 24f - 0.01f || box.xMax > 550f - 24f + 0.01f || box.yMin < -320f + 24f - 0.01f || box.yMax > 320f - 24f + 0.01f) problems.Add(button.name + " 离面板边不足 24：" + box);
                rects.Add(new KeyValuePair<string, Rect>(button.name + "@" + button.transform.parent.name, box));
            }
            for (int i = 0; i < rects.Count; i++)
                for (int j = i + 1; j < rects.Count; j++)
                {
                    var a = rects[i].Value;
                    var b = rects[j].Value;
                    float gap = Mathf.Max(Mathf.Max(b.xMin - a.xMax, a.xMin - b.xMax), Mathf.Max(b.yMin - a.yMax, a.yMin - b.yMax));
                    if (gap < 16f - 0.1f) problems.Add(rects[i].Key + " / " + rects[j].Key + " 间距 " + gap.ToString("0.#"));
                }
            var forbidden = panel.GetComponentsInChildren<Component>(true).Where(c => c is ScrollRect || c is Scrollbar || c is Slider || c is TMP_Dropdown || c is Dropdown || c is Toggle || c is TMP_InputField || c is InputField).ToList();
            foreach (var c in forbidden) problems.Add("不允许的控件 " + c.GetType().Name + "：" + c.name);
            foreach (var graphic in panel.GetComponentsInChildren<Graphic>(true))
            {
                if (!graphic.raycastTarget) continue;
                if (graphic.transform != panel && graphic.GetComponent<Button>() == null) problems.Add("装饰图形接收射线：" + TourLandmarkRules.PathOf(graphic.transform));
            }
            var close = settings != null ? settings.closeButton : null;
            var feedback = close != null ? close.GetComponent<UIFeedback>() : null;
            var theme = LoadTheme();
            if (feedback == null || theme == null || feedback.clickClipOverride != theme.backClip) problems.Add("「关闭」的点击音效应是关闭 / 返回音效");
            lines.Add(Line(problems.Count == 0, "设置面板：15 个按钮平贴、≥ 160×64、离面板边 ≥ 24、两两间距 ≥ 16；没有 Slider / 滚动 / 下拉 / 开关控件；装饰不接收射线", problems));
            return lines;
        }

        /// <summary>导航栏「设置」、不在导航栏上的新手引导、新手引导第 3 页、讲解面板的「字幕已关闭」。</summary>
        static List<string> Entries()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var manager = Object.FindObjectsOfType<PanelManager>(true).FirstOrDefault();
            var panel = FindPanel();
            var onboarding = Object.FindObjectsOfType<OnboardingPanel>(true).FirstOrDefault();
            var theme = LoadTheme();
            if (manager == null || panel == null || onboarding == null || theme == null)
            {
                lines.Add(Line(false, "导航栏「设置」", new[] { "缺少 PanelManager / 设置面板 / 新手引导 / 主题" }));
                return lines;
            }
            var settingsEntry = manager.entries.FirstOrDefault(e => e.id == PanelManager.SettingsId);
            var helpEntry = manager.entries.FirstOrDefault(e => e.id == PanelManager.HelpId);
            if (settingsEntry == null || settingsEntry.navButton == null || settingsEntry.navButton.name != "NavSettings") problems.Add("导航栏没有「设置」按钮 NavSettings");
            else
            {
                if (settingsEntry.panel != panel.gameObject) problems.Add("「设置」没有接到设置面板");
                if (settingsEntry.availability != PanelManager.Availability.Always) problems.Add("「设置」不是始终可用");
                if (settingsEntry.label == null || settingsEntry.label.text != "设置") problems.Add("「设置」按钮文字=" + (settingsEntry.label != null ? settingsEntry.label.text : "无"));
                var icon = settingsEntry.icon as Image;
                if (icon == null || icon.sprite != theme.FindIcon("settings")) problems.Add("「设置」按钮图标不是 settings");
            }
            if (helpEntry == null || helpEntry.panel != onboarding.gameObject || helpEntry.navButton != null) problems.Add("新手引导应作为不在导航栏上的面板接到 PanelManager");
            int navButtons = manager.entries.Count(e => e.navButton != null);
            if (navButtons != 8) problems.Add("导航按钮 " + navButtons + " 个（应为 8 个：2026-10-19 加了「互动」）");
            var canvas = Object.FindObjectsOfType<Canvas>(true).FirstOrDefault();
            if (canvas != null && canvas.GetComponentsInChildren<Transform>(true).Any(t => t.name == "NavHelp")) problems.Add("还有名为 NavHelp 的对象（应改名为 NavSettings 继续用）");
            var page3 = ApplyTourProgress.OnboardingPages[2];
            if (!page3[1].Contains("设置") || page3[1].Contains("帮助")) problems.Add("新手引导第 3 页还写着「帮助」：" + page3[1]);
            var tileLabel = onboarding.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Tile8"); // 2026-10-19 加「互动」后「设置」是第 8 格
            var tileText = tileLabel != null ? tileLabel.GetComponentInChildren<TMP_Text>(true) : null;
            if (tileText == null || tileText.text != "设置") problems.Add("新手引导第 3 页示意图的第 8 格=" + (tileText != null ? tileText.text : "无"));
            lines.Add(Line(problems.Count == 0, "导航栏「帮助」换成「设置」（2026-10-19 起共 8 个按钮），新手引导改从设置面板打开，引导第 3 页跟着改", problems));

            problems = new List<string>();
            var player = Object.FindObjectsOfType<NarrationPlayerUI>(true).FirstOrDefault();
            if (player == null || player.subtitleOff == null) problems.Add("NarrationPlayerUI.subtitleOff 为空");
            else
            {
                if (player.subtitleOff.activeSelf) problems.Add("「字幕已关闭」在场景里应是停用的");
                if (player.subtitleOff.transform.parent == null || player.subtitleOff.transform.parent.name != "SubtitleCard") problems.Add("「字幕已关闭」不在字幕卡片里");
                if (player.subtitleOff.GetComponentsInChildren<Graphic>(true).Any(g => g.raycastTarget)) problems.Add("「字幕已关闭」的图形接收射线");
                if (!Near(player.largeSubtitleSize, 44f, 1e-3f) || !Near(player.largeSubtitleMinSize, 36f, 1e-3f)) problems.Add("大字号字幕 " + player.largeSubtitleSize + " / " + player.largeSubtitleMinSize);
            }
            lines.Add(Line(problems.Count == 0, "讲解面板：字幕卡片里有停用的「字幕已关闭」，大字号字幕 44 号（长句缩到 36）", problems));
            return lines;
        }

        static List<string> Glyphs()
        {
            var lines = new List<string>();
            var theme = LoadTheme();
            var body = theme != null ? theme.bodyFont : null;
            var title = theme != null ? theme.titleFont : null;
            var problems = new List<string>();
            var panel = FindPanel();
            var player = Object.FindObjectsOfType<NarrationPlayerUI>(true).FirstOrDefault();
            if (body == null || title == null || panel == null || player == null || player.subtitleOff == null) problems.Add("缺少字体、设置面板或「字幕已关闭」");
            else
            {
                var settings = panel.GetComponent<SettingsPanel>();
                var texts = panel.GetComponentsInChildren<TMP_Text>(true).Concat(player.subtitleOff.GetComponentsInChildren<TMP_Text>(true))
                    .Where(t => t.font == body).Select(t => t.text).ToList();
                for (int level = 0; level <= TourSettings.VolumeSteps; level++) texts.Add(level * 10 + "%");
                texts.Add(settings.musicNote);
                texts.Add(settings.noMusicNote);
                texts.AddRange(ApplyTourProgress.OnboardingPages[2]);
                foreach (var text in texts.Where(t => !string.IsNullOrEmpty(t)).Distinct())
                {
                    uint[] missing;
                    if (!body.HasCharacters(text, out missing)) problems.Add("Full 缺：" + string.Join(" ", missing.Select(c => ((char)c).ToString()).ToArray()) + "（" + text + "）");
                }
                uint[] missingTitle;
                if (!title.HasCharacters("设置", out missingTitle)) problems.Add("宋体缺「设置」");
                lines.Add(Line(problems.Count == 0, "设置面板和「字幕已关闭」的文字不缺字（Full " + texts.Distinct().Count() + " 段、宋体标题「设置」）", problems));
                return lines;
            }
            lines.Add(Line(false, "设置面板的文字不缺字", problems));
            return lines;
        }

        /// <summary>运行时脚本只经 AudioFeedback 播放音效；路线第 2.5 节的既有导览脚本没有改动。</summary>
        static List<string> SourceRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            var files = Directory.GetFiles("Assets/Script/Tour", "*.cs", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/')).ToList();
            foreach (var file in files)
            {
                if (file.EndsWith("/AudioFeedback.cs")) continue;
                string text = File.ReadAllText(file);
                if (text.Contains("PlayOneShot(")) problems.Add(file + " 直接调用 PlayOneShot");
                if (text.Contains("AddComponent<AudioSource>")) problems.Add(file + " 自己建 AudioSource");
                if (!file.EndsWith("/UIFeedback.cs") && text.Contains("UIFeedback.Play(")) problems.Add(file + " 还在用 UIFeedback.Play（应改为 AudioFeedback.Play(TourSound)）");
            }
            lines.Add(Line(problems.Count == 0, "Assets/Script/Tour 下 " + files.Count + " 个脚本都经 AudioFeedback 播放音效（没有别处的 PlayOneShot / 自建 AudioSource）", problems));

            problems = new List<string>();
            foreach (var pair in LegacyScripts)
            {
                if (!File.Exists(pair.Key)) { problems.Add(pair.Key + " 不在了"); continue; }
                string sha = Sha256(pair.Key);
                if (sha != pair.Value) problems.Add(pair.Key + " SHA-256 变了：" + sha);
            }
            lines.Add(Line(problems.Count == 0, "路线第 2.5 节的 " + LegacyScripts.Count + " 个既有导览脚本没有改动（SHA-256 与开工前一致）", problems));
            return lines;
        }

        static List<string> SettingsRules()
        {
            var lines = new List<string>();
            var problems = new List<string>();
            if (TourSettings.AllKeys.Length != 6 || TourSettings.AllKeys.Distinct().Count() != 6) problems.Add("设置键 " + string.Join(",", TourSettings.AllKeys));
            // 常量直接比较会被编译器当成恒真 / 恒假（CS0162），一律用反射读。
            Func<string, object> constant = name => typeof(TourSettings).GetField(name).GetValue(null);
            if ((int)constant("VolumeSteps") != 10) problems.Add("音量格数 " + constant("VolumeSteps"));
            if ((int)constant("DefaultNarrationVolume") != 10 || (int)constant("DefaultEffectsVolume") != 10) problems.Add("默认音量不是 100%");
            if (!(bool)constant("DefaultMusicOn") || !(bool)constant("DefaultSubtitlesOn") || (bool)constant("DefaultAutoNarrate") || (bool)constant("DefaultLargeText"))
                problems.Add("默认开关不是：音乐开、字幕开、自动讲解关、字号标准");
            lines.Add(Line(problems.Count == 0, "设置项 6 个（PlayerPrefs 键各不相同）；默认：讲解 100%、音效 100%、背景音乐开、字幕开、自动讲解关、字号标准", problems));
            return lines;
        }

        // ---------------------------------------------------------------- Play Mode

        sealed class Context
        {
            public PanelManager Manager;
            public SettingsPanel Panel;
            public AudioFeedback Audio;
            public NarrationManager Narration;
            public NarrationPlayerUI Player;
            public LandmarkDetailPanel Detail;
            public QAPanelView Qa;
            public MediaPanel Media;
            public AvatarSpeechBubble Bubble;
            public TourProgress Progress;
            public OnboardingPanel Onboarding;
            public UITheme Theme;
            public ObserverBehaviour Hall, Door;
            public Button SettingsNav, NarrationNav, DetailNav, QaNav, MediaNav;
            public VideoPlayer Video;
        }

        static Context Find(List<string> report)
        {
            Func<string, ObserverBehaviour> target = n => TourTargetSimulator.ByTarget(n).FirstOrDefault();
            var c = new Context
            {
                Manager = PanelManager.Instance,
                Panel = Object.FindObjectOfType<SettingsPanel>(true),
                Audio = AudioFeedback.Instance,
                Narration = NarrationManager.Instance,
                Player = Object.FindObjectOfType<NarrationPlayerUI>(true),
                Detail = Object.FindObjectOfType<LandmarkDetailPanel>(true),
                Qa = Object.FindObjectOfType<QAPanelView>(true),
                Media = Object.FindObjectOfType<MediaPanel>(true),
                Bubble = Object.FindObjectOfType<AvatarSpeechBubble>(true),
                Progress = Object.FindObjectOfType<TourProgress>(true),
                Onboarding = Object.FindObjectOfType<OnboardingPanel>(true),
                Theme = LoadTheme(),
                Hall = target("hall11"),
                Door = target("door8"),
            };
            if (c.Manager != null)
            {
                Func<string, Button> nav = id => c.Manager.entries.Where(e => e.id == id).Select(e => e.navButton).FirstOrDefault();
                c.SettingsNav = nav(PanelManager.SettingsId);
                c.NarrationNav = nav(PanelManager.NarrationId);
                c.DetailNav = nav(PanelManager.DetailId);
                c.QaNav = nav(PanelManager.QaId);
                c.MediaNav = nav(PanelManager.MediaId);
            }
            c.Video = c.Media != null ? c.Media.Player : null;
            if (c.Video == null) c.Video = Object.FindObjectsOfType<VideoPlayer>(true).FirstOrDefault();
            bool ok = c.Manager != null && c.Panel != null && c.Audio != null && c.Narration != null && c.Narration.audioSource != null && c.Player != null && c.Detail != null
                && c.Qa != null && c.Media != null && c.Bubble != null && c.Progress != null && c.Onboarding != null && c.Theme != null && c.Hall != null && c.Door != null
                && c.SettingsNav != null && c.NarrationNav != null && c.DetailNav != null && c.QaNav != null && c.MediaNav != null && c.Video != null;
            if (!ok) report.Add(Line(false, "Play Mode 对象", new[] { "缺少 PanelManager / SettingsPanel / AudioFeedback / NarrationManager / 各面板 / 数字人气泡 / 导航按钮 / hall11 / door8 / VideoPlayer" }));
            return ok ? c : null;
        }

        static IEnumerable<object> WaitFor(Func<bool> condition, double timeout)
        {
            double until = EditorApplication.timeSinceStartup + timeout;
            while (!condition() && EditorApplication.timeSinceStartup < until) yield return TourEditorRegression.Frames(1);
        }

        /// <summary>截图前等按钮的颜色过渡和面板淡入；不截图时不等。</summary>
        static IEnumerable<object> Shot(string name)
        {
            if (TourEditorRegression.CurrentShotDir == null) yield break;
            yield return TourEditorRegression.Seconds(0.3);
            TourEditorRegression.PanelShot(name);
        }

        static IEnumerable<object> WaitEffect()
        {
            yield return TourEditorRegression.Frames(2);
            foreach (var step in WaitFor(() => TargetFoundEffect.ActiveCount == 0, 4)) yield return step;
        }

        /// <summary>打开设置面板（已经开着就不动）。</summary>
        static IEnumerable<object> OpenSettings(Context c)
        {
            if (!c.Manager.IsOpen(PanelManager.SettingsId)) Click(c.SettingsNav);
            yield return TourEditorRegression.Seconds(0.35);
        }

        static int Lit(SettingsPanel.VolumeRow row, UITheme theme)
        {
            return row.segments.Count(s => s != null && s.color == theme.accentColor);
        }

        /// <summary>面板上显示的内容与当前设置一致。</summary>
        static List<string> Display(Context c)
        {
            var problems = new List<string>();
            var p = c.Panel;
            Action<SettingsPanel.VolumeRow, int, string> volume = (row, level, label) =>
            {
                if (Lit(row, c.Theme) != level) problems.Add(label + "点亮 " + Lit(row, c.Theme) + " 格，应为 " + level);
                if (row.valueText.text != level * 10 + "%") problems.Add(label + "数值=" + row.valueText.text);
                if (row.minusButton.interactable != level > 0) problems.Add(label + "「－」可用=" + row.minusButton.interactable);
                if (row.plusButton.interactable != level < TourSettings.VolumeSteps) problems.Add(label + "「＋」可用=" + row.plusButton.interactable);
            };
            volume(p.narrationVolume, TourSettings.NarrationVolumeLevel, "讲解音量");
            volume(p.effectsVolume, TourSettings.EffectsVolumeLevel, "音效音量");
            Action<SettingsPanel.ChoiceRow, int, string> choice = (row, expected, label) =>
            {
                int selected = p.SelectedOf(row);
                if (selected != expected) problems.Add(label + "选中 " + selected + "，应为 " + expected);
            };
            bool hasMusic = c.Audio.HasMusic;
            choice(p.music, !hasMusic ? 0 : TourSettings.MusicOn ? 1 : 2, "背景音乐");
            if (p.music.note.text != (hasMusic ? p.musicNote : p.noMusicNote)) problems.Add("背景音乐说明=" + p.music.note.text);
            choice(p.subtitles, TourSettings.SubtitlesOn ? 1 : 2, "字幕");
            choice(p.autoNarrate, TourSettings.AutoNarrateOnFound ? 1 : 2, "识别后自动讲解");
            choice(p.textSize, TourSettings.LargeText ? 2 : 1, "字号");
            if (!Near(p.sampleText.fontSize, TourSettings.LargeText ? p.largeSampleSize : p.standardSampleSize, 0.01f)) problems.Add("示例文字字号 " + p.sampleText.fontSize);
            if (p.resetButton.interactable == TourSettings.AllDefault) problems.Add("「恢复默认」可用=" + p.resetButton.interactable);
            return problems;
        }

        static string SettingsText()
        {
            return "讲解 " + TourSettings.NarrationVolumeLevel + " 音效 " + TourSettings.EffectsVolumeLevel + " 音乐 " + TourSettings.MusicOn + " 字幕 " + TourSettings.SubtitlesOn
                + " 自动讲解 " + TourSettings.AutoNarrateOnFound + " 大字 " + TourSettings.LargeText;
        }

        static IEnumerator Run(List<string> report)
        {
            report.AddRange(StaticChecks());
            var c = Find(report);
            if (c == null) yield break;

            bool suppressed = TourProgress.SuppressPopups;
            TourProgress.SuppressPopups = true;
            c.Manager.CloseCurrent();
            c.Narration.Stop();
            TourTargetSimulator.SetStatus(c.Hall, Status.NO_POSE, SimDistance, SimWidth);
            TourTargetSimulator.SetStatus(c.Door, Status.NO_POSE, SimDistance, SimWidth);
            yield return TourEditorRegression.Seconds(0.5);
            // 识别会记到访：先保存游览进度，结束时原样还原（任务 8 的重启后检查依赖它）。
            string snapshot = JsonUtility.ToJson(c.Progress.Data);
            if (!TourSettings.AllDefault)
            {
                report.Add(Line(false, "开始时设置应为默认值（运行器已备份并清掉用户设置）", SettingsText()));
                TourSettings.ResetToDefaults();
            }

            try
            {
                TourTargetSimulator.SetStatus(c.Hall, Status.TRACKED, SimDistance, SimWidth);
                foreach (var step in WaitEffect()) yield return step;
                var steps = Defaults(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = Volumes(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = Music(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = DuckNarration(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = DuckVideo(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = Subtitles(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = TextSize(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = AutoNarrate(c, report);
                while (steps.MoveNext()) yield return steps.Current;
                steps = ChangedAndReset(c, report);
                while (steps.MoveNext()) yield return steps.Current;
            }
            finally
            {
                TourSettings.ResetToDefaults();
                c.Narration.Stop();
                c.Manager.CloseCurrent();
                TourTargetSimulator.SetStatus(c.Hall, Status.NO_POSE, SimDistance, SimWidth);
                TourTargetSimulator.SetStatus(c.Door, Status.NO_POSE, SimDistance, SimWidth);
                TargetFoundFeedback.ResetCooldowns();
                File.WriteAllText(TourProgress.FilePath, snapshot);
                c.Progress.Load();
                TourProgress.SuppressPopups = suppressed;
            }
            report.Add(Line(JsonUtility.ToJson(c.Progress.Data) == snapshot && TourSettings.AllDefault, "检查结束后还原游览进度，设置回到默认值"));
        }

        // ---- 1. 默认值、打开设置面板

        static IEnumerator Defaults(Context c, List<string> report)
        {
            foreach (var step in WaitFor(() => c.Audio.MusicPlaying && Near(c.Audio.MusicCurrentVolume, 0.2f), 3)) yield return step;
            var problems = new List<string>();
            if (!c.Audio.MusicPlaying || !Near(c.Audio.MusicCurrentVolume, 0.2f)) problems.Add("背景音乐 播放=" + c.Audio.MusicPlaying + " 音量=" + c.Audio.MusicCurrentVolume);
            if (!Near(c.Narration.audioSource.volume, 1f)) problems.Add("讲解音量 " + c.Narration.audioSource.volume);
            if (!Near(c.Video.GetDirectAudioVolume(0), 1f)) problems.Add("视频音量 " + c.Video.GetDirectAudioVolume(0));
            if (c.Narration.audioSource.spatialBlend > 0f || c.Audio.EffectsSource.spatialBlend > 0f || c.Audio.MusicSource.spatialBlend > 0f) problems.Add("运行时有 3D 声音");
            report.Add(Line(problems.Count == 0, "默认设置：背景音乐在播、20%；讲解和视频音量 100%；讲解、音效、音乐都是 2D", problems));

            int openSounds = PanelManager.OpenSoundCount, openPlayed = AudioFeedback.CountOf(TourSound.PanelOpen), clicks = UIFeedback.ClickSoundCount;
            Hover(c.SettingsNav, true);
            Click(c.SettingsNav);
            Hover(c.SettingsNav, false);
            yield return TourEditorRegression.Seconds(0.4);
            problems = Display(c);
            if (c.Manager.CurrentId != PanelManager.SettingsId) problems.Add("CurrentId=" + c.Manager.CurrentId);
            if (PanelManager.OpenSoundCount != openSounds + 1 || AudioFeedback.CountOf(TourSound.PanelOpen) != openPlayed + 1) problems.Add("打开面板音效 " + (PanelManager.OpenSoundCount - openSounds) + " 次");
            if (UIFeedback.ClickSoundCount != clicks + 1) problems.Add("点击音效 " + (UIFeedback.ClickSoundCount - clicks) + " 次");
            report.Add(Line(problems.Count == 0, "点导航栏「设置」打开设置面板（打开面板音效 1 次）；显示默认值，「＋」「恢复默认」禁用", problems));
            report.AddRange(TourEditorRegression.CheckButtons("任务12 设置面板（默认）", c.Panel.transform));
            foreach (var step in Shot("120_任务12_设置面板_默认")) yield return step;
        }

        // ---- 2. 讲解音量、音效音量

        static IEnumerator Volumes(Context c, List<string> report)
        {
            var p = c.Panel;
            var problems = new List<string>();
            Action<int, string> narration = (expected, when) =>
            {
                float v = expected / 10f;
                if (TourSettings.NarrationVolumeLevel != expected || PlayerPrefs.GetInt(TourSettings.NarrationVolumeKey, -1) != expected) problems.Add(when + "：设置 " + TourSettings.NarrationVolumeLevel + " / 存档 " + PlayerPrefs.GetInt(TourSettings.NarrationVolumeKey, -1));
                if (!Near(c.Narration.audioSource.volume, v, 1e-4f)) problems.Add(when + "：讲解音量 " + c.Narration.audioSource.volume);
                if (!Near(c.Video.GetDirectAudioVolume(0), v, 1e-4f)) problems.Add(when + "：视频音量 " + c.Video.GetDirectAudioVolume(0));
                if (Lit(p.narrationVolume, c.Theme) != expected) problems.Add(when + "：点亮 " + Lit(p.narrationVolume, c.Theme));
            };
            // 每点一次都在同一帧核对：设置、存档、讲解和视频的音量、分段显示（立即生效）。
            for (int i = 9; i >= 0; i--)
            {
                Click(p.narrationVolume.minusButton);
                narration(i, "「－」到 " + i);
            }
            Click(p.narrationVolume.minusButton); // 已经是 0：按钮禁用，点了没有反应
            narration(0, "0 格再点「－」");
            if (p.narrationVolume.minusButton.interactable) problems.Add("0 格时「－」没有禁用");
            for (int i = 1; i <= 10; i++)
            {
                Click(p.narrationVolume.plusButton);
                narration(i, "「＋」到 " + i);
            }
            Click(p.narrationVolume.plusButton);
            narration(10, "10 格再点「＋」");
            if (p.narrationVolume.plusButton.interactable) problems.Add("10 格时「＋」没有禁用");
            for (int i = 9; i >= PersistNarration; i--) Click(p.narrationVolume.minusButton);
            narration(PersistNarration, "调到 60%");
            report.Add(Line(problems.Count == 0, "讲解音量：「－」「＋」每点一次立即改讲解和视频的音量、存进 PlayerPrefs、分段跟着变；0 格 / 10 格时对应按钮禁用", problems));
            yield return TourEditorRegression.Frames(1);

            problems = new List<string>();
            for (int i = 9; i >= PersistEffects; i--) Click(p.effectsVolume.minusButton);
            if (TourSettings.EffectsVolumeLevel != PersistEffects || PlayerPrefs.GetInt(TourSettings.EffectsVolumeKey, -1) != PersistEffects) problems.Add("音效音量 " + TourSettings.EffectsVolumeLevel);
            if (Lit(p.effectsVolume, c.Theme) != PersistEffects || p.effectsVolume.valueText.text != "30%") problems.Add("显示 " + p.effectsVolume.valueText.text);
            float effects = PersistEffects / 10f;
            foreach (var sound in AllSounds)
            {
                AudioClip clip;
                float base_;
                AudioFeedback.Resolve(c.Theme, sound, out clip, out base_);
                int before = AudioFeedback.CountOf(sound);
                bool played = AudioFeedback.Play(sound);
                if (!played || AudioFeedback.CountOf(sound) != before + 1 || AudioFeedback.LastClip != clip || !Near(AudioFeedback.LastVolume, base_ * effects, 1e-4f))
                    problems.Add(NameOf(sound) + "：播放=" + played + " 音频=" + (AudioFeedback.LastClip != null ? AudioFeedback.LastClip.name : "无") + " 音量=" + AudioFeedback.LastVolume + "（应为 " + base_ * effects + "）");
            }
            yield return TourEditorRegression.Seconds(0.1); // 悬停音效两次之间至少隔 0.06 s
            int hovers = UIFeedback.HoverSoundCount;
            Hover(p.closeButton, true);
            if (UIFeedback.HoverSoundCount != hovers + 1 || AudioFeedback.LastClip != c.Theme.hoverClip || !Near(AudioFeedback.LastVolume, c.Theme.hoverVolume * effects, 1e-4f))
                problems.Add("悬停在「关闭」上：音效 " + (UIFeedback.HoverSoundCount - hovers) + " 次，音量 " + AudioFeedback.LastVolume);
            Hover(p.closeButton, false);
            // 0 格：照常"播放"（计数），音量为 0
            TourSettings.EffectsVolumeLevel = 0;
            AudioFeedback.Play(TourSound.Click);
            if (!Near(AudioFeedback.LastVolume, 0f, 1e-6f)) problems.Add("音效 0 格时音量 " + AudioFeedback.LastVolume);
            TourSettings.EffectsVolumeLevel = PersistEffects;
            report.Add(Line(problems.Count == 0, "音效音量：调到 30% 后 8 种音效（含悬停）的实际音量立即变为基础音量 × 0.3；0 格时静音", problems));
            foreach (var step in Shot("121_任务12_设置面板_调音量")) yield return step;
        }

        // ---- 3. 背景音乐开关（含没有音乐文件时）

        static IEnumerator Music(Context c, List<string> report)
        {
            var p = c.Panel;
            var problems = new List<string>();
            Click(p.music.secondButton);
            if (TourSettings.MusicOn || PlayerPrefs.GetInt(TourSettings.MusicOnKey, -1) != 0) problems.Add("点「关」后设置=" + TourSettings.MusicOn);
            if (!Near(c.Audio.MusicTarget, 0f, 1e-6f)) problems.Add("点「关」后目标音量 " + c.Audio.MusicTarget);
            if (p.SelectedOf(p.music) != 2) problems.Add("「关」没有选中");
            double start = EditorApplication.timeSinceStartup;
            foreach (var step in WaitFor(() => !c.Audio.MusicPlaying && c.Audio.MusicCurrentVolume <= 0f, 3)) yield return step;
            double off = EditorApplication.timeSinceStartup - start;
            if (c.Audio.MusicPlaying || c.Audio.MusicCurrentVolume > 0f) problems.Add("3 s 后背景音乐 播放=" + c.Audio.MusicPlaying + " 音量=" + c.Audio.MusicCurrentVolume);
            Click(p.music.firstButton);
            if (!TourSettings.MusicOn || !Near(c.Audio.MusicTarget, 0.2f, 1e-6f) || !c.Audio.MusicPlaying) problems.Add("点「开」后 设置=" + TourSettings.MusicOn + " 目标=" + c.Audio.MusicTarget + " 播放=" + c.Audio.MusicPlaying);
            start = EditorApplication.timeSinceStartup;
            foreach (var step in WaitFor(() => Near(c.Audio.MusicCurrentVolume, 0.2f, 1e-4f), 3)) yield return step;
            double on = EditorApplication.timeSinceStartup - start;
            if (!Near(c.Audio.MusicCurrentVolume, 0.2f, 1e-4f)) problems.Add("3 s 后音量 " + c.Audio.MusicCurrentVolume);
            report.Add(Line(problems.Count == 0, "背景音乐：点「关」立即淡出并暂停（" + off.ToString("0.0") + " s），点「开」继续播放并淡入到 20%（" + on.ToString("0.0") + " s）", problems));

            // 没有音乐文件时：开关不可点，说明「暂无音乐文件」，不播放
            problems = new List<string>();
            var clip = c.Audio.musicClip;
            c.Audio.musicClip = null;
            p.Refresh();
            yield return TourEditorRegression.Frames(2);
            if (p.music.firstButton.interactable || p.music.secondButton.interactable || p.SelectedOf(p.music) != 0) problems.Add("没有音乐时开关仍可点");
            if (p.music.note.text != p.noMusicNote) problems.Add("说明=" + p.music.note.text);
            if (c.Audio.HasMusic || !Near(c.Audio.MusicTarget, 0f, 1e-6f) || c.Audio.MusicPlaying) problems.Add("没有音乐时 目标=" + c.Audio.MusicTarget + " 播放=" + c.Audio.MusicPlaying);
            report.AddRange(TourEditorRegression.CheckButtons("任务12 设置面板（没有音乐文件）", p.transform));
            c.Audio.musicClip = clip;
            p.Refresh();
            foreach (var step in WaitFor(() => Near(c.Audio.MusicCurrentVolume, 0.2f, 1e-4f), 3)) yield return step;
            if (!p.music.firstButton.interactable || p.SelectedOf(p.music) != 1 || !Near(c.Audio.MusicCurrentVolume, 0.2f, 1e-4f)) problems.Add("换回音乐后没有恢复：音量 " + c.Audio.MusicCurrentVolume);
            report.Add(Line(problems.Count == 0, "没有背景音乐文件时开关禁用、显示「暂无音乐文件」、不播放；换回后恢复", problems));
        }

        // ---- 4. 讲解播放时背景音乐降到 5%，暂停、播完后恢复

        static IEnumerator DuckNarration(Context c, List<string> report)
        {
            var problems = new List<string>();
            var source = c.Narration.audioSource;
            Click(c.NarrationNav); // 打开讲解面板并开始播放
            double start = EditorApplication.timeSinceStartup;
            foreach (var step in WaitFor(() => Near(c.Audio.MusicCurrentVolume, 0.05f, 1e-4f), 3)) yield return step;
            double down = EditorApplication.timeSinceStartup - start;
            if (!source.isPlaying || !c.Audio.IsDucking || !Near(c.Audio.MusicTarget, 0.05f, 1e-6f) || !Near(c.Audio.MusicCurrentVolume, 0.05f, 1e-4f))
                problems.Add("讲解播放：在播=" + source.isPlaying + " 降低=" + c.Audio.IsDucking + " 音量=" + c.Audio.MusicCurrentVolume);
            if (!Near(source.volume, PersistNarration / 10f, 1e-4f)) problems.Add("讲解音量 " + source.volume + "（设置 60%）");
            if (source.spatialBlend > 0f) problems.Add("讲解变成了 3D");
            foreach (var step in Shot("122_任务12_讲解中_背景音乐降低")) yield return step;

            Click(c.Player.playButton); // 暂停
            start = EditorApplication.timeSinceStartup;
            foreach (var step in WaitFor(() => Near(c.Audio.MusicCurrentVolume, 0.2f, 1e-4f), 3)) yield return step;
            double pauseUp = EditorApplication.timeSinceStartup - start;
            if (NarrationPlayback.State != NarrationState.Paused || c.Audio.IsDucking || !Near(c.Audio.MusicCurrentVolume, 0.2f, 1e-4f)) problems.Add("暂停后：状态=" + NarrationPlayback.State + " 音量=" + c.Audio.MusicCurrentVolume);

            Click(c.Player.playButton); // 继续
            foreach (var step in WaitFor(() => Near(c.Audio.MusicCurrentVolume, 0.05f, 1e-4f), 3)) yield return step;
            if (!Near(c.Audio.MusicCurrentVolume, 0.05f, 1e-4f)) problems.Add("继续后音量 " + c.Audio.MusicCurrentVolume);

            // 拨到片尾，等它自然播完
            source.time = Mathf.Max(0f, source.clip.length - 0.8f);
            foreach (var step in WaitFor(() => !source.isPlaying, 4)) yield return step;
            start = EditorApplication.timeSinceStartup;
            foreach (var step in WaitFor(() => Near(c.Audio.MusicCurrentVolume, 0.2f, 1e-4f), 3)) yield return step;
            double endUp = EditorApplication.timeSinceStartup - start;
            if (source.isPlaying || c.Audio.IsDucking || !Near(c.Audio.MusicCurrentVolume, 0.2f, 1e-4f)) problems.Add("播完后：在播=" + source.isPlaying + " 音量=" + c.Audio.MusicCurrentVolume);
            c.Narration.Stop(); // 拨过进度：复位，免得下次 Play 从拨到的位置开始
            report.Add(Line(problems.Count == 0, "讲解播放时背景音乐降到 5%（" + down.ToString("0.0") + " s），暂停时恢复 20%（" + pauseUp.ToString("0.0") + " s），继续时再降，播完后恢复（" + endUp.ToString("0.0") + " s）", problems));
        }

        // ---- 5. 视频播放时背景音乐降到 5%，关闭后恢复

        static IEnumerator DuckVideo(Context c, List<string> report)
        {
            var problems = new List<string>();
            Click(c.MediaNav);
            foreach (var step in WaitFor(() => c.Media.State == MediaPanel.VideoState.Playing && c.Media.Player != null && c.Media.Player.time > 0.3, 10)) yield return step;
            foreach (var step in WaitFor(() => Near(c.Audio.MusicCurrentVolume, 0.05f, 1e-4f), 3)) yield return step;
            if (c.Media.State != MediaPanel.VideoState.Playing) problems.Add("10 s 内视频没有开始播放，状态=" + c.Media.State);
            if (!c.Audio.IsDucking || !Near(c.Audio.MusicCurrentVolume, 0.05f, 1e-4f)) problems.Add("视频播放时 降低=" + c.Audio.IsDucking + " 音量=" + c.Audio.MusicCurrentVolume);
            var player = c.Media.Player;
            if (player != null && player.audioOutputMode == VideoAudioOutputMode.Direct && !Near(player.GetDirectAudioVolume(0), PersistNarration / 10f, 1e-4f))
                problems.Add("视频音量 " + player.GetDirectAudioVolume(0) + "（跟讲解音量 60%）");
            Click(c.MediaNav); // 再点一次关闭
            foreach (var step in WaitFor(() => Near(c.Audio.MusicCurrentVolume, 0.2f, 1e-4f), 3)) yield return step;
            if (c.Audio.IsDucking || !Near(c.Audio.MusicCurrentVolume, 0.2f, 1e-4f)) problems.Add("关闭视频后 降低=" + c.Audio.IsDucking + " 音量=" + c.Audio.MusicCurrentVolume);
            report.Add(Line(problems.Count == 0, "视频播放时背景音乐降到 5%、视频音量跟讲解音量（60%），关闭后恢复 20%", problems));
        }

        // ---- 6. 字幕开关

        static IEnumerator Subtitles(Context c, List<string> report)
        {
            var problems = new List<string>();
            foreach (var step in OpenSettings(c)) yield return step;
            Click(c.Panel.subtitles.secondButton);
            if (TourSettings.SubtitlesOn || PlayerPrefs.GetInt(TourSettings.SubtitlesOnKey, -1) != 0) problems.Add("点「关」后设置=" + TourSettings.SubtitlesOn);
            Click(c.NarrationNav); // 打开讲解面板并播放
            yield return TourEditorRegression.Seconds(1.0);
            var track = SubtitleTrack.Instance;
            if (!c.Narration.audioSource.isPlaying) problems.Add("讲解没有播放");
            if (!c.Player.subtitleOff.activeInHierarchy || c.Player.subtitleText.gameObject.activeSelf) problems.Add("字幕关闭时 字幕已关闭=" + c.Player.subtitleOff.activeInHierarchy + " 字幕文字=" + c.Player.subtitleText.gameObject.activeSelf);
            if (c.Bubble.Visible) problems.Add("字幕关闭时数字人头顶还有字幕气泡");
            foreach (var step in Shot("123_任务12_讲解_字幕关闭")) yield return step;

            // 面板开着时改设置（与点按钮同一个入口 TourSettings）：下一帧就恢复字幕
            TourSettings.SubtitlesOn = true;
            yield return TourEditorRegression.Frames(2);
            if (c.Player.subtitleOff.activeSelf || !c.Player.subtitleText.gameObject.activeSelf || c.Player.subtitleText.text != track.CurrentText) problems.Add("打开字幕后面板没有立即显示当前句");
            if (!c.Bubble.Visible || c.Bubble.ShownText != track.CurrentText) problems.Add("打开字幕后气泡=" + c.Bubble.Visible + " 「" + c.Bubble.ShownText + "」");
            TourSettings.SubtitlesOn = false;
            yield return TourEditorRegression.Frames(2);
            if (!c.Player.subtitleOff.activeSelf || c.Bubble.Visible) problems.Add("面板开着时关掉字幕没有立即生效");

            // 回到设置面板点「开」（讲解继续播放）：任务 D1（2026-10-10，用户要求）起气泡只在讲解面板打开时显示，
            // 所以设置面板开着时不出现；再开讲解面板，字幕和气泡立即是当前句
            foreach (var step in OpenSettings(c)) yield return step;
            Click(c.Panel.subtitles.firstButton);
            yield return TourEditorRegression.Frames(2);
            if (!TourSettings.SubtitlesOn || c.Bubble.Visible) problems.Add("在设置面板点「开」后 设置=" + TourSettings.SubtitlesOn + " 气泡=" + c.Bubble.Visible + "（讲解面板关着时不应显示）");
            Click(c.NarrationNav);
            yield return TourEditorRegression.Seconds(0.4);
            if (c.Player.subtitleOff.activeSelf || c.Player.subtitleText.text != track.CurrentText) problems.Add("重新打开讲解面板后字幕=" + c.Player.subtitleText.text);
            if (!c.Bubble.Visible || c.Bubble.ShownText != track.CurrentText) problems.Add("重新打开讲解面板后气泡=" + c.Bubble.Visible + " 「" + c.Bubble.ShownText + "」");
            report.Add(Line(problems.Count == 0, "字幕开关：关掉后讲解面板显示「字幕已关闭」、数字人气泡不出现；打开后讲解面板和气泡立即恢复当前句（气泡只在讲解面板打开时显示）", problems));
        }

        // ---- 7. 字号

        static IEnumerator TextSize(Context c, List<string> report)
        {
            var problems = new List<string>();
            var narrations = Object.FindObjectsOfType<LandmarkNarration>(true).Where(n => !string.IsNullOrEmpty(n.locationId) && !string.IsNullOrEmpty(n.narrationText))
                .GroupBy(n => n.locationId).ToDictionary(g => g.Key, g => g.First().narrationText);
            string hallText = narrations.ContainsKey("seu_dlt_01") ? narrations["seu_dlt_01"] : "";

            // 标准字号下的基准：字幕、气泡、详情、问答
            c.Narration.Restart();
            yield return TourEditorRegression.Seconds(0.3);
            float subtitleMax = c.Player.subtitleText.fontSizeMax, subtitleMin = c.Player.subtitleText.fontSizeMin;
            float bubbleSize = c.Bubble.text.fontSize;
            Click(c.DetailNav);
            yield return TourEditorRegression.Seconds(0.4);
            float detailSize = c.Detail.bodyText.fontSize;
            int detailPages = c.Detail.PageCount;
            Click(c.QaNav);
            yield return TourEditorRegression.Seconds(0.4);
            float answerSize = c.Qa.answerBody.fontSize;
            // 用 mock 回答的格式量分页（不发请求，不改问答的状态）。回答正文在空闲页是停用的：量的时候临时打开，结束后按状态重画。
            string longAnswer = "【本地测试成功】\n问题：" + hallText + "\n地标：seu_dlt_01";
            var answerObject = c.Qa.answerBody.gameObject;
            bool answerShown = answerObject.activeSelf;
            answerObject.SetActive(true);
            int answerPages = QAPanelView.Paginate(longAnswer, c.Qa.Fits).Count;
            if (!Near(subtitleMax, 36f, 0.01f) || !Near(subtitleMin, 32f, 0.01f) || !Near(detailSize, 36f, 0.01f) || !Near(answerSize, 32f, 0.01f))
                problems.Add("标准字号 字幕 " + subtitleMax + "/" + subtitleMin + " 详情 " + detailSize + " 问答 " + answerSize);

            // 问答面板开着时切到大字号（与点按钮同一个入口）：回答正文立即变 40 号
            TourSettings.LargeText = true;
            yield return TourEditorRegression.Frames(2);
            if (!Near(c.Qa.answerBody.fontSize, 40f, 0.01f)) problems.Add("问答面板开着时切到大字，回答正文 " + c.Qa.answerBody.fontSize);
            answerObject.SetActive(true); // 切字号后 QAPanelView 重画过一次空闲页
            var largeAnswer = QAPanelView.Paginate(longAnswer, c.Qa.Fits);
            if (largeAnswer.Count < answerPages || largeAnswer.Any(page => !c.Qa.Fits(page)) || Squash(string.Join("", largeAnswer.ToArray())) != Squash(string.Join("", QAPanelView.Paginate(longAnswer, s => true).ToArray())))
                problems.Add("问答大字分页：" + answerPages + " → " + largeAnswer.Count + " 页（应不少于原来、每页放得下、内容不变）");
            TourSettings.LargeText = false;
            yield return TourEditorRegression.Frames(2);
            if (!Near(c.Qa.answerBody.fontSize, answerSize, 0.01f)) problems.Add("切回标准后回答正文 " + c.Qa.answerBody.fontSize);
            answerObject.SetActive(answerShown);
            c.Qa.Render();

            // 在设置面板里点「大」
            foreach (var step in OpenSettings(c)) yield return step;
            Click(c.Panel.textSize.secondButton);
            yield return TourEditorRegression.Frames(2);
            if (!TourSettings.LargeText || PlayerPrefs.GetInt(TourSettings.LargeTextKey, -1) != 1 || c.Panel.SelectedOf(c.Panel.textSize) != 2) problems.Add("点「大」后设置=" + TourSettings.LargeText);
            if (!Near(c.Panel.sampleText.fontSize, 44f, 0.01f)) problems.Add("示例文字 " + c.Panel.sampleText.fontSize);
            // 任务 D1（2026-10-10，用户要求）：气泡只在讲解面板打开时显示，设置面板开着时不显示；字号在重新打开讲解面板后核对。
            if (c.Bubble.Visible) problems.Add("设置面板开着时数字人头顶有气泡（应只在讲解面板打开时显示）");

            if (AvatarPresenter.Instance != null) AvatarPresenter.Instance.FinishChatNow(); // 叮东对话问答：刚才开过问答（对话），叮东立刻回位，气泡才跟着讲解出现
            Click(c.NarrationNav);
            yield return TourEditorRegression.Seconds(0.4);
            if (!Near(c.Bubble.text.fontSize, bubbleSize * c.Bubble.largeTextScale, 0.01f) || !c.Bubble.Visible || c.Bubble.BodySize.x > c.Bubble.largeMaxWidth + 0.5f)
                problems.Add("气泡 字号 " + c.Bubble.text.fontSize + "（应为 " + bubbleSize * c.Bubble.largeTextScale + "）宽 " + c.Bubble.BodySize.x + " 显示=" + c.Bubble.Visible);
            var subtitle = c.Player.subtitleText;
            if (!Near(subtitle.fontSizeMax, 44f, 0.01f) || !Near(subtitle.fontSizeMin, 36f, 0.01f)) problems.Add("字幕字号 " + subtitle.fontSizeMax + "/" + subtitle.fontSizeMin);
            foreach (var step in Shot("124_任务12_讲解_大字号")) yield return step;
            // 四个地标的每一句在大字号下都放得进字幕区（自动缩放不低于 36）
            int sentences = 0;
            float smallest = 99f;
            string saved = subtitle.text;
            foreach (var pair in narrations)
                foreach (var sentence in SubtitleTrack.SplitSentences(pair.Value))
                {
                    sentences++;
                    subtitle.text = sentence;
                    subtitle.ForceMeshUpdate();
                    smallest = Mathf.Min(smallest, subtitle.fontSize);
                    if (subtitle.isTextOverflowing || subtitle.fontSize < 36f - 0.01f) problems.Add(pair.Key + " 一句放不下（字号 " + subtitle.fontSize + "）：" + sentence);
                }
            subtitle.text = saved;
            subtitle.ForceMeshUpdate();

            Click(c.DetailNav);
            yield return TourEditorRegression.Seconds(0.4);
            var pages = c.Detail.Pages.ToList();
            if (!Near(c.Detail.bodyText.fontSize, 44f, 0.01f)) problems.Add("详情正文 " + c.Detail.bodyText.fontSize);
            if (pages.Count < detailPages || pages.Any(page => !c.Detail.Fits(page)) || Squash(string.Join("", pages.ToArray())) != Squash(hallText))
                problems.Add("详情大字分页：" + detailPages + " → " + pages.Count + " 页（应不少于原来、每页放得下、拼起来与讲解稿一致）");
            foreach (var step in Shot("125_任务12_详情_大字号")) yield return step;

            // 详情开着时切回标准：立即恢复原来的字号和页数
            TourSettings.LargeText = false;
            yield return TourEditorRegression.Frames(2);
            if (!Near(c.Detail.bodyText.fontSize, detailSize, 0.01f) || c.Detail.PageCount != detailPages) problems.Add("详情开着时切回标准：字号 " + c.Detail.bodyText.fontSize + " 页数 " + c.Detail.PageCount);
            c.Narration.Stop();
            report.Add(Line(problems.Count == 0, "字号「大」：字幕 36→44（" + sentences + " 句都放得下，最小 " + smallest.ToString("0.#") + " 号）、气泡 ×1.25、详情 36→44（" + detailPages + " → " + pages.Count
                + " 页）、问答 32→40（" + answerPages + " → " + largeAnswer.Count + " 页）立即生效；切回标准立即恢复", problems));
        }

        // ---- 8. 识别后自动讲解

        static IEnumerator AutoNarrate(Context c, List<string> report)
        {
            var problems = new List<string>();
            var landmarks = Object.FindObjectsOfType<LandmarkNarration>(true);
            TourTargetSimulator.SetStatus(c.Hall, Status.NO_POSE, SimDistance, SimWidth);
            c.Narration.Stop();
            foreach (var step in OpenSettings(c)) yield return step;
            Click(c.Panel.autoNarrate.firstButton);
            if (!TourSettings.AutoNarrateOnFound || PlayerPrefs.GetInt(TourSettings.AutoNarrateKey, -1) != 1) problems.Add("点「开」后设置=" + TourSettings.AutoNarrateOnFound);
            if (landmarks.Any(l => !l.autoPlayOnFound)) problems.Add("打开后还有地标的 autoPlayOnFound 是 false");
            c.Manager.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);
            TourTargetSimulator.SetStatus(c.Door, Status.TRACKED, SimDistance, SimWidth);
            foreach (var step in WaitFor(() => c.Narration.audioSource.isPlaying, 3)) yield return step;
            string clip = c.Narration.audioSource.clip != null ? c.Narration.audioSource.clip.name : "";
            if (!c.Narration.audioSource.isPlaying || c.Manager.CurrentId != "") problems.Add("识别大门后 自动讲解=" + c.Narration.audioSource.isPlaying + "（" + clip + "）面板=" + c.Manager.CurrentId);
            foreach (var step in WaitFor(() => Near(c.Audio.MusicCurrentVolume, 0.05f, 1e-4f), 3)) yield return step;
            if (!Near(c.Audio.MusicCurrentVolume, 0.05f, 1e-4f)) problems.Add("自动讲解时背景音乐 " + c.Audio.MusicCurrentVolume);
            foreach (var step in WaitEffect()) yield return step;
            TourTargetSimulator.SetStatus(c.Door, Status.NO_POSE, SimDistance, SimWidth);
            c.Narration.Stop();

            foreach (var step in OpenSettings(c)) yield return step;
            Click(c.Panel.autoNarrate.secondButton);
            if (TourSettings.AutoNarrateOnFound || landmarks.Any(l => l.autoPlayOnFound)) problems.Add("点「关」后自动讲解仍打开");
            c.Manager.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);
            TourTargetSimulator.SetStatus(c.Door, Status.TRACKED, SimDistance, SimWidth);
            yield return TourEditorRegression.Seconds(1.5);
            if (c.Narration.audioSource.isPlaying) problems.Add("关闭后识别仍自动讲解");
            foreach (var step in WaitEffect()) yield return step;
            TourTargetSimulator.SetStatus(c.Door, Status.NO_POSE, SimDistance, SimWidth);
            TourTargetSimulator.SetStatus(c.Hall, Status.TRACKED, SimDistance, SimWidth);
            foreach (var step in WaitEffect()) yield return step;
            report.Add(Line(problems.Count == 0, "识别后自动讲解：点「开」后识别大门即开始讲解（" + clip + "，不弹面板，背景音乐降低）；点「关」后识别不再自动讲解", problems));
        }

        // ---- 9. 全部改过的状态、可点击性、「恢复默认」「新手引导」

        static IEnumerator ChangedAndReset(Context c, List<string> report)
        {
            var p = c.Panel;
            foreach (var step in OpenSettings(c)) yield return step;
            // 讲解 60%、音效 30% 已经在上面调好；其余四项也改成非默认值，这时所有按钮都可点
            Click(p.music.secondButton);
            Click(p.subtitles.secondButton);
            Click(p.autoNarrate.firstButton);
            Click(p.textSize.secondButton);
            yield return TourEditorRegression.Frames(2);
            var problems = Display(c);
            if (TourSettings.AllDefault || !p.resetButton.interactable) problems.Add("改过之后「恢复默认」没有变为可用");
            report.Add(Line(problems.Count == 0, "改过之后（讲解 60%、音效 30%、音乐关、字幕关、自动讲解开、大字）面板显示一致", problems));
            report.AddRange(TourEditorRegression.CheckButtons("任务12 设置面板（改过）", p.transform));
            foreach (var step in Shot("126_任务12_设置面板_改过")) yield return step;
            report.Add(TourEditorRegression.PerfLine("任务12 设置面板打开（识别大礼堂）"));

            problems = new List<string>();
            Click(p.resetButton);
            yield return TourEditorRegression.Frames(2);
            if (!TourSettings.AllDefault || TourSettings.AllKeys.Any(PlayerPrefs.HasKey)) problems.Add("恢复默认后 " + SettingsText());
            problems.AddRange(Display(c));
            if (!Near(c.Narration.audioSource.volume, 1f, 1e-4f) || !Near(c.Video.GetDirectAudioVolume(0), 1f, 1e-4f)) problems.Add("讲解 / 视频音量 " + c.Narration.audioSource.volume + " / " + c.Video.GetDirectAudioVolume(0));
            if (!Near(c.Audio.MusicTarget, 0.2f, 1e-6f)) problems.Add("背景音乐目标 " + c.Audio.MusicTarget);
            if (Object.FindObjectsOfType<LandmarkNarration>(true).Any(l => l.autoPlayOnFound)) problems.Add("自动讲解没有关");
            if (!Near(p.sampleText.fontSize, 36f, 0.01f)) problems.Add("示例文字 " + p.sampleText.fontSize);
            report.Add(Line(problems.Count == 0, "「恢复默认」：全部设置回到默认（PlayerPrefs 键删掉），音量、音乐、自动讲解、字号立即恢复，按钮回到禁用", problems));

            Click(p.onboardingButton);
            yield return TourEditorRegression.Seconds(0.5);
            bool opened = c.Manager.CurrentId == PanelManager.HelpId && c.Onboarding.PageIndex == 0;
            Click(c.Onboarding.skipButton);
            yield return TourEditorRegression.Seconds(0.5);
            report.Add(Line(opened && c.Manager.CurrentId == "", "设置面板「新手引导」打开引导第 1 页（设置面板随之关闭），「跳过」关上", "打开=" + opened + " CurrentId=" + c.Manager.CurrentId));
        }

        // ---------------------------------------------------------------- 退出前 / 重启后

        /// <summary>第一阶段全部检查之后：通过设置面板把六项都改成非默认值（退出再进入 Play Mode 后核对）。</summary>
        static IEnumerator BeforeExit(List<string> report)
        {
            var c = Find(report);
            if (c == null) yield break;
            c.Manager.CloseCurrent();
            yield return TourEditorRegression.Seconds(0.3);
            foreach (var step in OpenSettings(c)) yield return step;
            var p = c.Panel;
            for (int i = TourSettings.NarrationVolumeLevel; i > PersistNarration; i--) Click(p.narrationVolume.minusButton);
            for (int i = TourSettings.EffectsVolumeLevel; i > PersistEffects; i--) Click(p.effectsVolume.minusButton);
            Click(p.music.secondButton);
            Click(p.subtitles.secondButton);
            Click(p.autoNarrate.firstButton);
            Click(p.textSize.secondButton);
            yield return TourEditorRegression.Frames(2);
            bool ok = TourSettings.NarrationVolumeLevel == PersistNarration && TourSettings.EffectsVolumeLevel == PersistEffects && !TourSettings.MusicOn
                && !TourSettings.SubtitlesOn && TourSettings.AutoNarrateOnFound && TourSettings.LargeText;
            report.Add(Line(ok, "退出 Play Mode 前在设置面板里改成：讲解 60%、音效 30%、音乐关、字幕关、自动讲解开、大字", SettingsText()));
            Click(p.closeButton);
            yield return TourEditorRegression.Seconds(0.4);
        }

        /// <summary>Edit Mode 下：设置仍在 PlayerPrefs 里。</summary>
        static void BeforeRestart(List<string> report)
        {
            var problems = new List<string>();
            var expected = new Dictionary<string, int>
            {
                { TourSettings.NarrationVolumeKey, PersistNarration }, { TourSettings.EffectsVolumeKey, PersistEffects }, { TourSettings.MusicOnKey, 0 },
                { TourSettings.SubtitlesOnKey, 0 }, { TourSettings.AutoNarrateKey, 1 }, { TourSettings.LargeTextKey, 1 },
            };
            foreach (var pair in expected)
                if (!PlayerPrefs.HasKey(pair.Key) || PlayerPrefs.GetInt(pair.Key) != pair.Value) problems.Add(pair.Key + "=" + (PlayerPrefs.HasKey(pair.Key) ? PlayerPrefs.GetInt(pair.Key).ToString() : "没有"));
            report.Add(Line(problems.Count == 0, "退出 Play Mode 后六项设置都在 PlayerPrefs 里", problems));
        }

        static IEnumerator AfterRestart(List<string> report)
        {
            var c = Find(report);
            if (c == null) yield break;
            // 任务 8 的重启后检查要看到"启动时自动打开的新手引导"：这里先记下，结束时原样打开回去（各任务的先后顺序不固定）。
            string initial = c.Manager.CurrentId;
            bool suppressed = TourProgress.SuppressPopups;
            TourProgress.SuppressPopups = true;
            yield return TourEditorRegression.Seconds(1.2); // 背景音乐即使误开也会在 1 s 内淡入，留出时间看出来

            var problems = new List<string>();
            if (!(TourSettings.NarrationVolumeLevel == PersistNarration && TourSettings.EffectsVolumeLevel == PersistEffects && !TourSettings.MusicOn
                && !TourSettings.SubtitlesOn && TourSettings.AutoNarrateOnFound && TourSettings.LargeText)) problems.Add("设置=" + SettingsText());
            if (!Near(c.Narration.audioSource.volume, PersistNarration / 10f, 1e-4f) || !Near(c.Video.GetDirectAudioVolume(0), PersistNarration / 10f, 1e-4f))
                problems.Add("启动后讲解 / 视频音量 " + c.Narration.audioSource.volume + " / " + c.Video.GetDirectAudioVolume(0));
            if (c.Audio.MusicPlaying || c.Audio.MusicCurrentVolume > 0f) problems.Add("音乐关着却在播放：" + c.Audio.MusicCurrentVolume);
            if (Object.FindObjectsOfType<LandmarkNarration>(true).Any(l => !l.autoPlayOnFound)) problems.Add("自动讲解没有在启动时生效");
            AudioFeedback.Play(TourSound.Click);
            if (!Near(AudioFeedback.LastVolume, c.Theme.clickVolume * PersistEffects / 10f, 1e-4f)) problems.Add("音效音量 " + AudioFeedback.LastVolume);
            report.Add(Line(problems.Count == 0, "退出再进入 Play Mode 后设置保留并在启动时生效：讲解 / 视频 60%、音效 30%、音乐不播、自动讲解打开", problems));

            try
            {
                Click(c.SettingsNav);
                yield return TourEditorRegression.Seconds(0.5);
                problems = Display(c);
                if (c.Manager.CurrentId != PanelManager.SettingsId) problems.Add("CurrentId=" + c.Manager.CurrentId);
                report.Add(Line(problems.Count == 0, "重启后设置面板显示保留下来的值", problems));
                report.AddRange(TourEditorRegression.CheckButtons("任务12 重启后设置面板", c.Panel.transform));
                foreach (var step in Shot("127_任务12_重启后_设置面板")) yield return step;

                problems = new List<string>();
                c.Manager.Open(PanelManager.NarrationId);
                yield return TourEditorRegression.Seconds(0.4);
                if (!Near(c.Player.subtitleText.fontSizeMax, 44f, 0.01f)) problems.Add("字幕字号 " + c.Player.subtitleText.fontSizeMax);
                c.Manager.Open(PanelManager.DetailId);
                yield return TourEditorRegression.Seconds(0.4);
                if (!Near(c.Detail.bodyText.fontSize, 44f, 0.01f)) problems.Add("详情正文 " + c.Detail.bodyText.fontSize);
                c.Manager.Open(PanelManager.QaId);
                yield return TourEditorRegression.Seconds(0.4);
                if (!Near(c.Qa.answerBody.fontSize, 40f, 0.01f)) problems.Add("问答正文 " + c.Qa.answerBody.fontSize);
                report.Add(Line(problems.Count == 0, "重启后大字号仍然生效（字幕 44、详情 44、问答 40）", problems));

                problems = new List<string>();
                foreach (var step in OpenSettings(c)) yield return step;
                Click(c.Panel.resetButton);
                yield return TourEditorRegression.Frames(2);
                foreach (var step in WaitFor(() => Near(c.Audio.MusicCurrentVolume, 0.2f, 1e-4f), 3)) yield return step;
                if (!TourSettings.AllDefault) problems.Add("恢复默认后 " + SettingsText());
                if (!c.Audio.MusicPlaying || !Near(c.Audio.MusicCurrentVolume, 0.2f, 1e-4f)) problems.Add("背景音乐 播放=" + c.Audio.MusicPlaying + " 音量=" + c.Audio.MusicCurrentVolume);
                if (!Near(c.Narration.audioSource.volume, 1f, 1e-4f)) problems.Add("讲解音量 " + c.Narration.audioSource.volume);
                report.Add(Line(problems.Count == 0, "重启后「恢复默认」：设置回到默认，背景音乐开始播放并淡入到 20%", problems));
            }
            finally
            {
                TourSettings.ResetToDefaults();
                c.Manager.CloseCurrent();
                TourProgress.SuppressPopups = suppressed;
            }
            yield return TourEditorRegression.Seconds(0.4);
            if (initial == PanelManager.HelpId)
            {
                c.Manager.Open(PanelManager.HelpId);
                yield return TourEditorRegression.Seconds(0.4);
                report.Add("INFO 任务12 重启后检查开始时新手引导开着（任务 8 的检查还没跑），检查结束后重新打开引导：CurrentId=" + c.Manager.CurrentId + " 页=" + c.Onboarding.PageIndex);
            }
        }
    }
}
#endif
