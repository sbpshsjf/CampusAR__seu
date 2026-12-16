#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using SRTP.Tour.Dev;
using SRTP.Tour.UI;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Vuforia;

namespace SRTP.Tour.Editor
{
    /// <summary>
    /// 任务 5 登记到一键回归里的检查：
    /// 字幕分句与时间轴（纯逻辑 + 场景里的讲解稿）；模拟识别每个地标，在讲解面板里依次播放、暂停、继续、重播，
    /// 检查 audioSource 的状态和进度；字幕随进度切换；播完复位；地点切换时重置；没有讲解时按钮禁用；
    /// "识别后自动讲解"开关。按钮一律用与手柄射线相同的点击事件触发。
    /// </summary>
    static class TourTask5Checks
    {
        const string SubtitleResources = "Assets/Resources/Subtitles";
        const float SimDistance = 0.5f;
        const float SimWidth = 0.283f;
        const int MaxSubtitleLines = 3; // 路线任务 5：字幕区显示 2～3 行

        [InitializeOnLoadMethod]
        static void Register()
        {
            TourEditorRegression.RegisterRoutine("任务5 字幕分句与时间轴", SubtitleLogic);
            TourEditorRegression.RegisterRoutine("任务5 讲解面板：四个地标的播放、暂停、继续、重播", PlayerControls);
            TourEditorRegression.RegisterRoutine("任务5 字幕随进度切换，播完复位", FollowAndFinish);
            TourEditorRegression.RegisterRoutine("任务5 地点切换时重置，没有讲解时禁用", ResetAndDisabled);
            TourEditorRegression.RegisterRoutine("任务5 识别后自动讲解开关", AutoNarrateSwitch);
        }

        static string Line(bool ok, string title, IList<string> problems = null)
        {
            return TourLandmarkRules.Line(ok, "任务5 " + title, problems);
        }

        // ------------------------------------------------------------ 字幕分句与时间轴

        /// <summary>不依赖 Play Mode，可以在 Edit Mode 下单独运行。</summary>
        [MenuItem("SRTP/编辑器回归/字幕分句检查（静态）")]
        public static void SubtitleLogicMenu()
        {
            var lines = SubtitleLogicLines();
            Debug.Log("[TourRegression] 任务5 字幕 " + (lines.Any(l => l.StartsWith("FAIL ")) ? "FAIL" : "PASS") + "\n" + string.Join("\n", lines));
        }

        static IEnumerator SubtitleLogic(List<string> report)
        {
            report.AddRange(SubtitleLogicLines());
            yield break;
        }

        public static List<string> SubtitleLogicLines()
        {
            var lines = new List<string>();

            // ---- 分句
            lines.Add(Split("分句：按。！？；切开，标点留在句尾", "甲。乙！丙？丁；戊", "甲。", "乙！", "丙？", "丁；", "戊"));
            lines.Add(Split("分句：句末的引号、括号跟着上一句", "他说：「好。」然后走了。（完）", "他说：「好。」", "然后走了。", "（完）"));
            lines.Add(Split("分句：连续的句末标点不拆开", "真的？！好。", "真的？！", "好。"));
            lines.Add(Split("分句：换行也是句界，空白和空句被丢掉", "  标题\n\n第一句。 \r\n 第二句。  ", "标题", "第一句。", "第二句。"));
            lines.Add(Split("分句：逗号、顿号、冒号不是句界", "甲，乙、丙：丁。", "甲，乙、丙：丁。"));
            lines.Add(Split("分句：空文本得到 0 句", "  \n "));
            lines.Add(Line(SubtitleTrack.SplitSentences(null).Count == 0, "分句：null 得到 0 句"));
            lines.Add(Line(string.Join("|", SubtitleTrack.SplitSentences("甲。乙；丙", "。")) == "甲。|乙；丙", "分句：句界标点可以配置（只按句号）"));

            // ---- 按字数比例的时间轴
            lines.Add(Timeline("时间轴：按字数比例，标点和空格不计", SubtitleTrack.BuildProportional(new[] { "一二三四。", "五， 六。" }, 6f),
                Cue(0f, 4f, "一二三四。"), Cue(4f, 6f, "五， 六。")));
            lines.Add(Timeline("时间轴：没有可读字符的句子也占一份时长，保证严格递增", SubtitleTrack.BuildProportional(new[] { "一二三。", "……", "四。" }, 5f),
                Cue(0f, 3f, "一二三。"), Cue(3f, 4f, "……"), Cue(4f, 5f, "四。")));
            lines.Add(Timeline("时间轴：数字和字母按字符数计", SubtitleTrack.BuildProportional(new[] { "1933年。", "AB。" }, 7f),
                Cue(0f, 5f, "1933年。"), Cue(5f, 7f, "AB。")));
            lines.Add(Line(SubtitleTrack.BuildProportional(new string[0], 10f).Count == 0, "时间轴：0 句得到 0 条"));

            // ---- 按时间取当前句
            var two = new List<SubtitleCue> { Cue(0f, 4f, "a"), Cue(4f, 6f, "b") };
            lines.Add(Index("当前句：0 s 是第 1 句", two, 0f, 0));
            lines.Add(Index("当前句：边界之前仍是前一句", two, 3.999f, 0));
            lines.Add(Index("当前句：边界时刻属于后一句", two, 4f, 1));
            lines.Add(Index("当前句：到片尾（time == 片长）没有字幕", two, 6f, -1));
            var gap = new List<SubtitleCue> { Cue(0.5f, 2f, "a"), Cue(3f, 10f, "b") };
            lines.Add(Index("当前句：第一条开始之前没有字幕", gap, 0.2f, -1));
            lines.Add(Index("当前句：两条之间的空档没有字幕", gap, 2.5f, -1));
            lines.Add(Index("当前句：空档之后是下一条", gap, 3f, 1));
            lines.Add(Index("当前句：没有字幕条目时返回 -1", new List<SubtitleCue>(), 1f, -1));

            // ---- 手工时间点（Assets/Resources/Subtitles/<locationId>.json 的内容）
            var sentences = new[] { "甲。", "乙。" };
            lines.Add(Manual("手工时间点：带 text 的条目整体替换自动分句；end 省略时取下一条的 start 或片长",
                "{\"cues\":[{\"start\":0.5,\"end\":2,\"text\":\"第一条\"},{\"start\":3,\"text\":\"第二条\"}]}", sentences, 10f,
                Cue(0.5f, 2f, "第一条"), Cue(3f, 10f, "第二条")));
            lines.Add(Manual("手工时间点：只给 start 时沿用自动分句的文字",
                "{\"cues\":[{\"start\":0},{\"start\":7.5}]}", sentences, 10f,
                Cue(0f, 7.5f, "甲。"), Cue(7.5f, 10f, "乙。")));
            lines.Add(ManualRejected("手工时间点：JSON 写坏了", "{\"cues\":[", sentences, 10f));
            lines.Add(ManualRejected("手工时间点：没有条目", "{\"cues\":[]}", sentences, 10f));
            lines.Add(ManualRejected("手工时间点：start 没有递增", "{\"cues\":[{\"start\":5},{\"start\":5}]}", sentences, 10f));
            lines.Add(ManualRejected("手工时间点：start 为负", "{\"cues\":[{\"start\":-1},{\"start\":5}]}", sentences, 10f));
            lines.Add(ManualRejected("手工时间点：start 超出片长", "{\"cues\":[{\"start\":0},{\"start\":12}]}", sentences, 10f));
            lines.Add(ManualRejected("手工时间点：没有 text 且条数与分句数不一致", "{\"cues\":[{\"start\":0},{\"start\":3},{\"start\":6}]}", sentences, 10f));

            // ---- 两种来源的优先级
            bool manual;
            string warning;
            var built = SubtitleTrack.BuildCues("甲。乙。", 10f, "{\"cues\":[{\"start\":0},{\"start\":7.5}]}", SubtitleTrack.DefaultDelimiters, out manual, out warning);
            lines.Add(Line(manual && string.IsNullOrEmpty(warning) && Same(built, Cue(0f, 7.5f, "甲。"), Cue(7.5f, 10f, "乙。")),
                "优先级：JSON 合法时用 JSON", new[] { Describe(built) + " manual=" + manual + " warning=" + warning }));
            built = SubtitleTrack.BuildCues("甲。乙。", 10f, "{\"cues\":[{\"start\":5},{\"start\":5}]}", SubtitleTrack.DefaultDelimiters, out manual, out warning);
            lines.Add(Line(!manual && !string.IsNullOrEmpty(warning) && Same(built, Cue(0f, 5f, "甲。"), Cue(5f, 10f, "乙。")),
                "优先级：JSON 非法时回退到比例法，并给出原因", new[] { Describe(built) + " manual=" + manual + " warning=" + warning }));
            built = SubtitleTrack.BuildCues("甲。乙。", 10f, null, SubtitleTrack.DefaultDelimiters, out manual, out warning);
            lines.Add(Line(!manual && string.IsNullOrEmpty(warning) && Same(built, Cue(0f, 5f, "甲。"), Cue(5f, 10f, "乙。")),
                "优先级：没有 JSON 时用比例法，不产生警告", new[] { Describe(built) + " manual=" + manual + " warning=" + warning }));

            // ---- 场景里的讲解稿
            lines.AddRange(SceneScripts());
            return lines;
        }

        /// <summary>每个地标的讲解稿：所有对象一致且不为空；分句结果不为空；时间轴单调递增并与音频首尾对齐；用字都在 Full 字体里。</summary>
        static List<string> SceneScripts()
        {
            var lines = new List<string>();
            var theme = AssetDatabase.LoadAssetAtPath<UITheme>(ApplyTourTheme.ThemePath);
            var all = UnityEngine.Object.FindObjectsOfType<LandmarkNarration>(true);
            foreach (var landmark in TourLandmarkRules.Landmarks)
            {
                var items = all.Where(n => n.locationId == landmark.LocationId).ToList();
                var texts = items.Select(n => n.narrationText ?? "").Distinct().ToList();
                bool consistent = items.Count > 0 && texts.Count == 1 && texts[0].Trim().Length > 0;
                lines.Add(Line(consistent, "讲解稿 " + landmark.LandmarkName + "：" + items.Count + " 个对象的 narrationText 一致且不为空",
                    new[] { "不同的文本 " + texts.Count + " 种，长度 " + string.Join("/", texts.Select(t => t.Length.ToString())) }));

                var source = items.FirstOrDefault(n => !string.IsNullOrWhiteSpace(n.narrationText) && n.narrationClip != null);
                if (source == null)
                {
                    lines.Add(Line(false, "字幕 " + landmark.LandmarkName + "：没有带讲解稿和音频的对象"));
                    continue;
                }

                var sentences = SubtitleTrack.SplitSentences(source.narrationText);
                var cues = SubtitleTrack.BuildProportional(sentences, source.narrationClip.length);
                var problems = new List<string>();
                if (sentences.Count == 0) problems.Add("分句结果为空");
                if (Compact(string.Concat(sentences)) != Compact(source.narrationText)) problems.Add("分句后丢了字");
                if (cues.Count != sentences.Count) problems.Add("字幕条数 " + cues.Count + " ≠ 句数 " + sentences.Count);
                for (int i = 0; i < cues.Count; i++)
                {
                    if (string.IsNullOrWhiteSpace(cues[i].text)) problems.Add("第 " + (i + 1) + " 条是空的");
                    if (cues[i].end - cues[i].start < 0.5f) problems.Add("第 " + (i + 1) + " 条只有 " + (cues[i].end - cues[i].start).ToString("0.00") + " s");
                    if (i > 0 && cues[i].start <= cues[i - 1].start) problems.Add("第 " + (i + 1) + " 条的 start 没有递增");
                    if (i > 0 && Mathf.Abs(cues[i].start - cues[i - 1].end) > 0.001f) problems.Add("第 " + i + " 条和第 " + (i + 1) + " 条之间不连续");
                }
                if (cues.Count > 0 && Mathf.Abs(cues[0].start) > 0.001f) problems.Add("第一条不是从 0 开始");
                if (cues.Count > 0 && Mathf.Abs(cues[cues.Count - 1].end - source.narrationClip.length) > 0.001f) problems.Add("最后一条没有对齐片尾");
                lines.Add(Line(problems.Count == 0, "字幕 " + landmark.LandmarkName + "：" + sentences.Count + " 句，时间轴单调递增并对齐音频（"
                    + source.narrationClip.name + " " + source.narrationClip.length.ToString("0.0") + " s）", problems));
                lines.Add("INFO 任务5 " + landmark.LandmarkName + " 时间轴 " + string.Join(" | ", cues.Select(c => c.start.ToString("0.0") + "s " + Head(c.text))));

                var missing = theme == null || theme.bodyFont == null ? new List<string> { "找不到主题或正文字体" }
                    : sentences.Where(s => !theme.bodyFont.HasCharacters(s)).Select(Head).ToList();
                lines.Add(Line(missing.Count == 0, "字幕 " + landmark.LandmarkName + "：用字都在正文字体里", missing));
            }

            // 手工时间点文件是可选的；放了就必须对应某个地标，并且通过校验（否则运行时会悄悄回退）。
            var files = AssetDatabase.IsValidFolder(SubtitleResources)
                ? AssetDatabase.FindAssets("t:TextAsset", new[] { SubtitleResources }).Select(AssetDatabase.GUIDToAssetPath).ToList()
                : new List<string>();
            var fileProblems = new List<string>();
            foreach (string path in files)
            {
                string id = System.IO.Path.GetFileNameWithoutExtension(path);
                var source = all.FirstOrDefault(n => n.locationId == id && n.narrationClip != null);
                string text = source != null ? source.narrationText : null;
                AudioClip clip = source != null ? source.narrationClip : null;
                if (source == null && id == SRTP.Tour.Research.ResearchConfig.PracticePlaceId)
                {
                    // 龙铃音色（2026-10-23）：练习点的讲解也有时间点文件（运行时按 AppContext 的当前地点 practice 找到它）
                    var region = UnityEngine.Object.FindObjectsOfType<SRTP.Tour.Research.RegionController>(true).FirstOrDefault();
                    var config = SRTP.Tour.Research.ResearchConfig.Load();
                    clip = region != null ? region.practiceNarration : null;
                    text = config != null && config.Data != null && config.Data.practice != null ? config.Data.practice.narrationText : null;
                }
                if (clip == null || text == null) { fileProblems.Add(path + " 不对应任何地标或练习点"); continue; }
                List<SubtitleCue> manualCues;
                string error;
                var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
                if (!SubtitleTrack.TryBuildManual(asset.text, SubtitleTrack.SplitSentences(text), clip.length, out manualCues, out error))
                    fileProblems.Add(path + "：" + error);
            }
            lines.Add(Line(fileProblems.Count == 0, "手工时间点文件 " + files.Count + " 个" + (files.Count == 0 ? "（全部使用比例法）" : "，都合法"), fileProblems));
            return lines;
        }

        // ------------------------------------------------------------ 讲解面板（Play Mode）

        /// <summary>检查要用到的场景对象。缺任何一个都直接记一条 FAIL。</summary>
        sealed class Rig
        {
            public PanelManager panels;
            public NarrationPlayerUI ui;
            public SubtitleTrack track;
            public NarrationManager manager;
            public AudioSource source;
            public Button nav;
            public IReadOnlyList<ObserverBehaviour> observers;

            public static Rig Find(List<string> report, string title)
            {
                var canvas = UnityEngine.Object.FindObjectOfType<Canvas>();
                var rig = new Rig
                {
                    panels = PanelManager.Instance,
                    ui = canvas != null ? canvas.GetComponentInChildren<NarrationPlayerUI>(true) : null,
                    track = SubtitleTrack.Instance,
                    manager = NarrationManager.Instance,
                    observers = TourTargetSimulator.EnabledObservers(),
                };
                var missing = new List<string>();
                if (rig.panels == null) missing.Add("PanelManager");
                if (rig.manager == null || rig.manager.audioSource == null) missing.Add("NarrationManager / AudioSource");
                if (rig.track == null) missing.Add("SubtitleTrack（常驻物体 TourNarration）");
                if (rig.ui == null) missing.Add("NarrationPlayerUI（讲解面板）");
                else if (rig.ui.titleText == null || rig.ui.subtitleText == null || rig.ui.timeText == null || rig.ui.progressFill == null
                    || rig.ui.playButton == null || rig.ui.playLabel == null || rig.ui.playIcon == null
                    || rig.ui.replayButton == null || rig.ui.replayLabel == null || rig.ui.replayIcon == null)
                    missing.Add("NarrationPlayerUI 的引用没有接全");
                var entry = rig.panels != null ? rig.panels.entries.FirstOrDefault(e => e.id == PanelManager.NarrationId) : null;
                if (entry == null || entry.navButton == null) missing.Add("导航栏的「讲解」按钮");
                else if (entry.panel == null || rig.ui == null || entry.panel != rig.ui.gameObject) missing.Add("「讲解」入口没有接到讲解面板");
                if (missing.Count > 0)
                {
                    report.Add(Line(false, title, new[] { "缺少 " + string.Join("、", missing) }));
                    return null;
                }
                rig.source = rig.manager.audioSource;
                rig.nav = entry.navButton;
                return rig;
            }

            public ObserverBehaviour TargetOf(TourLandmarkRules.Landmark landmark)
            {
                return observers.FirstOrDefault(o => TourLandmarkRules.ForTarget(o.TargetName) == landmark);
            }

            /// <summary>回到干净的状态：讲解停止（同时清掉测试快进留下的起播位置）、面板关闭。</summary>
            public void Quiet()
            {
                manager.Stop();
                panels.CloseCurrent();
            }
        }

        static IEnumerator PlayerControls(List<string> report)
        {
            var rig = Rig.Find(report, "讲解面板");
            if (rig == null) yield break;
            rig.Quiet();
            yield return TourEditorRegression.Seconds(0.4);

            int number = 0;
            foreach (var landmark in TourLandmarkRules.Landmarks)
            {
                number++;
                string name = landmark.LandmarkName;
                var observer = rig.TargetOf(landmark);
                var data = observer != null ? NarrationOf(observer) : null;
                if (data == null || data.narrationClip == null)
                {
                    report.Add(Line(false, name + "：没有启用的目标或讲解音频"));
                    continue;
                }
                var clip = data.narrationClip;
                var expected = ExpectedCues(data);
                var events = new List<int>();
                Action<int, string> onSentence = (index, text) => events.Add(index);
                rig.track.SentenceChanged += onSentence;
                try
                {
                    TourTargetSimulator.SetStatus(observer, Status.TRACKED, SimDistance, SimWidth);
                    yield return TourEditorRegression.Seconds(0.4);

                    // ---- 点导航栏的"讲解"：面板打开，直接开始播放
                    var problems = new List<string>();
                    if (!rig.nav.interactable) problems.Add("识别后「讲解」按钮不可用");
                    Click(rig.nav);
                    yield return TourEditorRegression.Seconds(0.6);
                    OutputRms(rig.source); // 第一次取输出采样只是装上采样点，返回的是 0
                    if (rig.panels.CurrentId != PanelManager.NarrationId) problems.Add("面板没有打开：CurrentId=" + rig.panels.CurrentId);
                    if (!rig.source.isPlaying) problems.Add("没有开始播放");
                    if (rig.source.clip != clip) problems.Add("音频是 " + (rig.source.clip != null ? rig.source.clip.name : "空"));
                    if (rig.track.State != NarrationState.Playing) problems.Add("状态=" + rig.track.State);
                    if (rig.ui.titleText.text != name) problems.Add("标题=" + rig.ui.titleText.text);
                    if (rig.ui.playLabel.text != rig.ui.pauseText) problems.Add("播放按钮文字=" + rig.ui.playLabel.text + "，应为「" + rig.ui.pauseText + "」");
                    if (!rig.ui.playButton.interactable || !rig.ui.replayButton.interactable) problems.Add("播放或重播按钮是禁用态");
                    if (!Same(rig.track.Cues.ToList(), expected.ToArray())) problems.Add("字幕时间轴与讲解稿不符：" + rig.track.Cues.Count + " 条，应为 " + expected.Count + " 条");
                    if (rig.track.LocationId != landmark.LocationId) problems.Add("字幕的 locationId=" + rig.track.LocationId);
                    report.Add(Line(problems.Count == 0, name + "：点「讲解」打开面板并开始播放 " + clip.name, problems));

                    // ---- 播放中：进度按实际时间推进，进度条、时间、字幕同步，有声音输出
                    problems = new List<string>();
                    float startTime = rig.source.time;
                    double startWall = EditorApplication.timeSinceStartup;
                    float rms = 0f;
                    for (int i = 0; i < 6; i++)
                    {
                        yield return TourEditorRegression.Seconds(0.2);
                        rms = Mathf.Max(rms, OutputRms(rig.source));
                    }
                    yield return TourEditorRegression.Frames(2);
                    float advanced = rig.source.time - startTime;
                    float wall = (float)(EditorApplication.timeSinceStartup - startWall);
                    if (advanced < wall * 0.7f || advanced > wall * 1.3f + 0.1f) problems.Add("进度走了 " + advanced.ToString("0.00") + " s，实际过去 " + wall.ToString("0.00") + " s");
                    problems.AddRange(Synced(rig, clip));
                    if (expected.Count > 0 && rig.ui.subtitleText.text != expected[0].text) problems.Add("字幕不是第 1 句：" + Head(rig.ui.subtitleText.text));
                    report.Add(Line(problems.Count == 0, name + "：播放中进度推进，进度条、时间和字幕同步", problems));

                    // ---- 暂停
                    problems = new List<string>();
                    Click(rig.ui.playButton);
                    yield return TourEditorRegression.Seconds(0.2);
                    float pausedAt = rig.source.time;
                    yield return TourEditorRegression.Seconds(0.5);
                    if (rig.source.isPlaying) problems.Add("还在播放");
                    if (Mathf.Abs(rig.source.time - pausedAt) > 0.001f) problems.Add("进度还在走：" + pausedAt.ToString("0.00") + " → " + rig.source.time.ToString("0.00"));
                    if (pausedAt <= 0f) problems.Add("暂停后进度是 0");
                    if (rig.track.State != NarrationState.Paused) problems.Add("状态=" + rig.track.State);
                    if (rig.ui.playLabel.text != rig.ui.resumeText) problems.Add("播放按钮文字=" + rig.ui.playLabel.text + "，应为「" + rig.ui.resumeText + "」");
                    if (expected.Count > 0 && rig.ui.subtitleText.text != expected[0].text) problems.Add("暂停后字幕变了：" + Head(rig.ui.subtitleText.text));
                    problems.AddRange(Synced(rig, clip));
                    report.Add(Line(problems.Count == 0, name + "：暂停——停止播放，进度停在 " + pausedAt.ToString("0.0") + " s", problems));
                    if (number == 1) TourEditorRegression.PanelShot("30_讲解面板_暂停");

                    // ---- 继续
                    problems = new List<string>();
                    Click(rig.ui.playButton);
                    yield return TourEditorRegression.Seconds(0.5);
                    rms = Mathf.Max(rms, OutputRms(rig.source));
                    if (!rig.source.isPlaying) problems.Add("没有继续播放");
                    if (rig.source.time < pausedAt) problems.Add("从头播放了：" + rig.source.time.ToString("0.00") + " < " + pausedAt.ToString("0.00"));
                    if (rig.source.time > pausedAt + 1.5f) problems.Add("进度跳到了 " + rig.source.time.ToString("0.00"));
                    if (rig.track.State != NarrationState.Playing) problems.Add("状态=" + rig.track.State);
                    if (rig.ui.playLabel.text != rig.ui.pauseText) problems.Add("播放按钮文字=" + rig.ui.playLabel.text);
                    report.Add(Line(problems.Count == 0, name + "：继续——从暂停处接着播", problems));

                    // ---- 重播
                    problems = new List<string>();
                    float beforeReplay = rig.source.time;
                    Click(rig.ui.replayButton);
                    yield return TourEditorRegression.Seconds(0.4);
                    rms = Mathf.Max(rms, OutputRms(rig.source));
                    if (!rig.source.isPlaying) problems.Add("重播后没有播放");
                    if (rig.source.time >= beforeReplay || rig.source.time > 1.5f) problems.Add("进度 " + beforeReplay.ToString("0.00") + " → " + rig.source.time.ToString("0.00") + "，没有回到开头");
                    if (expected.Count > 0 && rig.ui.subtitleText.text != expected[0].text) problems.Add("字幕没有回到第 1 句");
                    problems.AddRange(Synced(rig, clip));
                    report.Add(Line(problems.Count == 0, name + "：重播——从头开始", problems));
                    // 编辑器 Game 视图开了"静音"时取不到输出采样，这时只记一条说明，不算失败。
                    if (rms <= 0.001f && EditorUtility.audioMasterMute) report.Add("INFO 任务5 " + name + "：编辑器处于静音状态，跳过声音输出检查");
                    else report.Add(Line(rms > 0.001f, name + "：播放时有声音输出（输出采样的最大 RMS=" + rms.ToString("0.0000") + "）"));

                    // ---- 字幕随进度切换：把进度拨到每一句的中间，字幕区显示这一句，而且放得进字幕区
                    problems = new List<string>();
                    for (int i = 0; i < expected.Count; i++)
                    {
                        rig.source.time = (expected[i].start + expected[i].end) / 2f;
                        yield return TourEditorRegression.Frames(3);
                        if (rig.track.CurrentIndex != i) problems.Add("第 " + (i + 1) + " 句：当前句下标=" + rig.track.CurrentIndex);
                        if (rig.ui.subtitleText.text != expected[i].text) problems.Add("第 " + (i + 1) + " 句：字幕区是 " + Head(rig.ui.subtitleText.text));
                        string fit = Fits(rig.ui.subtitleText);
                        if (fit != null) problems.Add("第 " + (i + 1) + " 句（" + expected[i].text.Length + " 字）" + fit);
                        if (i == 1) TourEditorRegression.PanelShot("3" + number + "_讲解面板_" + name);
                    }
                    var visited = Enumerable.Range(0, expected.Count).Where(i => !events.Contains(i)).Select(i => (i + 1).ToString()).ToList();
                    if (visited.Count > 0) problems.Add("没有收到这些句子的「当前句变化」事件：" + string.Join("、", visited));
                    for (int i = 1; i < events.Count; i++)
                        if (events[i] == events[i - 1]) { problems.Add("「当前句变化」事件重复触发：" + string.Join(",", events)); break; }
                    report.Add(Line(problems.Count == 0 && expected.Count > 0, name + "：" + expected.Count + " 句字幕随进度切换，每句都在 " + MaxSubtitleLines + " 行以内", problems));

                    // ---- 目标丢失后讲解不中断
                    problems = new List<string>();
                    TourTargetSimulator.SetStatus(observer, Status.NO_POSE, SimDistance, SimWidth);
                    yield return TourEditorRegression.Seconds(0.5);
                    if (!rig.source.isPlaying) problems.Add("讲解停了");
                    if (rig.panels.CurrentId != PanelManager.NarrationId) problems.Add("面板被关掉了");
                    if (!rig.ui.playButton.interactable) problems.Add("播放按钮被禁用，无法暂停");
                    if (rig.ui.titleText.text != name) problems.Add("标题变成了 " + rig.ui.titleText.text);
                    report.Add(Line(problems.Count == 0, name + "：目标丢失后讲解继续，面板仍可操作", problems));
                }
                finally
                {
                    rig.track.SentenceChanged -= onSentence;
                    TourTargetSimulator.SetStatus(observer, Status.NO_POSE, SimDistance, SimWidth);
                    rig.Quiet();
                }
                yield return TourEditorRegression.Seconds(0.5);
            }
        }

        static IEnumerator FollowAndFinish(List<string> report)
        {
            var rig = Rig.Find(report, "字幕随进度切换");
            if (rig == null) yield break;
            var landmark = TourLandmarkRules.Landmarks[0];
            var observer = rig.TargetOf(landmark);
            var data = observer != null ? NarrationOf(observer) : null;
            if (data == null || data.narrationClip == null) { report.Add(Line(false, "字幕随进度切换：没有 " + landmark.LandmarkName + " 的目标或讲解音频")); yield break; }
            var clip = data.narrationClip;
            var expected = ExpectedCues(data);
            if (expected.Count < 2) { report.Add(Line(false, "字幕随进度切换：" + landmark.LandmarkName + " 的讲解稿不足 2 句")); yield break; }

            var sentences = new List<int>();
            var states = new List<string>();
            Action<int, string> onSentence = (index, text) => sentences.Add(index);
            Action<NarrationState, NarrationState> onState = (from, to) => states.Add(from + "→" + to);
            rig.track.SentenceChanged += onSentence;
            rig.track.StateChanged += onState;
            try
            {
                rig.Quiet();
                yield return TourEditorRegression.Seconds(0.4);
                TourTargetSimulator.SetStatus(observer, Status.TRACKED, SimDistance, SimWidth);
                yield return TourEditorRegression.Seconds(0.4);
                Click(rig.nav);
                yield return TourEditorRegression.Seconds(0.5);

                // ---- 不拨进度，让它自己播过第 1、2 句的交界
                var problems = new List<string>();
                float boundary = expected[1].start;
                rig.source.time = boundary - 0.6f;
                yield return TourEditorRegression.Frames(3);
                if (rig.track.CurrentIndex != 0) problems.Add("交界前 0.6 s 的当前句下标=" + rig.track.CurrentIndex);
                double deadline = EditorApplication.timeSinceStartup + 4;
                while (rig.source.isPlaying && rig.source.time < boundary + 0.15f && EditorApplication.timeSinceStartup < deadline)
                    yield return TourEditorRegression.Seconds(0.1);
                yield return TourEditorRegression.Frames(2);
                if (rig.track.CurrentIndex != 1) problems.Add("过了交界（" + boundary.ToString("0.00") + " s）后当前句下标=" + rig.track.CurrentIndex + "，进度 " + rig.source.time.ToString("0.00"));
                if (rig.ui.subtitleText.text != expected[1].text) problems.Add("字幕区没有换到第 2 句：" + Head(rig.ui.subtitleText.text));
                if (sentences.Count == 0 || sentences[sentences.Count - 1] != 1) problems.Add("「当前句变化」事件序列=" + string.Join(",", sentences));
                report.Add(Line(problems.Count == 0, landmark.LandmarkName + "：播放到 " + boundary.ToString("0.0") + " s 时字幕自己切到第 2 句，并触发「当前句变化」事件", problems));

                // ---- 播到片尾：状态复位
                problems = new List<string>();
                rig.source.time = clip.length - 0.6f;
                deadline = EditorApplication.timeSinceStartup + 5;
                while (rig.source.isPlaying && EditorApplication.timeSinceStartup < deadline) yield return TourEditorRegression.Seconds(0.1);
                yield return TourEditorRegression.Seconds(0.6);
                if (rig.source.isPlaying) problems.Add("到片尾后还在播放");
                if (rig.track.State != NarrationState.Ready) problems.Add("状态=" + rig.track.State + "，应为 Ready");
                if (states.Count == 0 || states[states.Count - 1] != NarrationState.Playing + "→" + NarrationState.Ready) problems.Add("「播放状态变化」事件序列=" + string.Join(",", states));
                if (rig.track.CurrentIndex != -1) problems.Add("当前句下标=" + rig.track.CurrentIndex);
                if (sentences.Count == 0 || sentences[sentences.Count - 1] != -1) problems.Add("没有收到「没有字幕」的事件：" + string.Join(",", sentences));
                if (rig.ui.playLabel.text != rig.ui.playText) problems.Add("播放按钮文字=" + rig.ui.playLabel.text + "，应为「" + rig.ui.playText + "」");
                if (rig.ui.subtitleText.text != rig.ui.idleHint) problems.Add("字幕区=" + Head(rig.ui.subtitleText.text));
                if (rig.ui.Progress > 0.001f || rig.ui.progressFill.anchorMax.x > 0.001f) problems.Add("进度条=" + rig.ui.Progress.ToString("0.00"));
                if (rig.ui.timeText.text != Clock(0f) + " / " + Clock(clip.length)) problems.Add("时间文字=" + rig.ui.timeText.text);
                if (rig.panels.CurrentId != PanelManager.NarrationId) problems.Add("面板被关掉了");
                report.Add(Line(problems.Count == 0, landmark.LandmarkName + "：播完后复位——按钮回到「播放」，进度归零，字幕清空，状态 Playing → Ready", problems));

                // ---- 播完后再点"播放"：从头开始。先清掉测试自己拨进度留下的起播位置（正常使用中没有人拨进度）。
                problems = new List<string>();
                rig.source.time = 0f;
                Click(rig.ui.playButton);
                yield return TourEditorRegression.Seconds(0.5);
                if (!rig.source.isPlaying) problems.Add("没有播放");
                if (rig.source.time > 1.5f) problems.Add("进度=" + rig.source.time.ToString("0.00"));
                if (rig.track.CurrentIndex != 0) problems.Add("当前句下标=" + rig.track.CurrentIndex);
                report.Add(Line(problems.Count == 0, landmark.LandmarkName + "：播完后再点「播放」从头开始", problems));
            }
            finally
            {
                rig.track.SentenceChanged -= onSentence;
                rig.track.StateChanged -= onState;
                TourTargetSimulator.SetStatus(observer, Status.NO_POSE, SimDistance, SimWidth);
                rig.Quiet();
            }
            yield return TourEditorRegression.Seconds(0.5);
        }

        static IEnumerator ResetAndDisabled(List<string> report)
        {
            var rig = Rig.Find(report, "地点切换时重置");
            if (rig == null) yield break;
            var first = TourLandmarkRules.Landmarks[0];
            var second = TourLandmarkRules.Landmarks[1];
            var firstTarget = rig.TargetOf(first);
            var secondTarget = rig.TargetOf(second);
            var secondData = secondTarget != null ? NarrationOf(secondTarget) : null;
            if (firstTarget == null || secondData == null || secondData.narrationClip == null)
            {
                report.Add(Line(false, "地点切换时重置：缺少 " + first.LandmarkName + " / " + second.LandmarkName + " 的目标"));
                yield break;
            }
            var expected = ExpectedCues(secondData);

            try
            {
                rig.Quiet();
                yield return TourEditorRegression.Seconds(0.4);
                TourTargetSimulator.SetStatus(firstTarget, Status.TRACKED, SimDistance, SimWidth);
                yield return TourEditorRegression.Seconds(0.4);
                Click(rig.nav);
                yield return TourEditorRegression.Seconds(1.0);
                bool wasPlaying = rig.source.isPlaying;

                // ---- 面板开着、第一个地标的讲解在播，这时识别到另一个地标
                var problems = new List<string>();
                TourTargetSimulator.SetStatus(firstTarget, Status.NO_POSE, SimDistance, SimWidth);
                yield return TourEditorRegression.Seconds(0.3);
                TourTargetSimulator.SetStatus(secondTarget, Status.TRACKED, SimDistance, SimWidth);
                yield return TourEditorRegression.Seconds(0.5);
                if (!wasPlaying) problems.Add("切换之前第一个地标的讲解没有在播");
                if (rig.source.clip != secondData.narrationClip) problems.Add("音频=" + (rig.source.clip != null ? rig.source.clip.name : "空"));
                if (rig.source.isPlaying) problems.Add("换了地标后还在出声（开关关闭时不应自动播放新讲解）");
                if (rig.track.State != NarrationState.Ready) problems.Add("状态=" + rig.track.State);
                if (rig.track.LocationId != second.LocationId) problems.Add("字幕的 locationId=" + rig.track.LocationId);
                if (!Same(rig.track.Cues.ToList(), expected.ToArray())) problems.Add("字幕时间轴没有换成新地标的：" + rig.track.Cues.Count + " 条");
                if (rig.track.CurrentIndex != -1) problems.Add("当前句下标=" + rig.track.CurrentIndex);
                if (rig.ui.titleText.text != second.LandmarkName) problems.Add("标题=" + rig.ui.titleText.text);
                if (rig.ui.playLabel.text != rig.ui.playText) problems.Add("播放按钮文字=" + rig.ui.playLabel.text);
                if (rig.ui.subtitleText.text != rig.ui.idleHint) problems.Add("字幕区=" + Head(rig.ui.subtitleText.text));
                if (rig.ui.Progress > 0.001f) problems.Add("进度条=" + rig.ui.Progress.ToString("0.00"));
                if (rig.ui.timeText.text != Clock(0f) + " / " + Clock(secondData.narrationClip.length)) problems.Add("时间文字=" + rig.ui.timeText.text);
                if (!rig.ui.playButton.interactable || !rig.ui.replayButton.interactable) problems.Add("按钮是禁用态");
                report.Add(Line(problems.Count == 0, "地点切换（" + first.LandmarkName + " → " + second.LandmarkName + "）：旧讲解停止，面板重置为新地标", problems));

                problems = new List<string>();
                Click(rig.ui.playButton);
                yield return TourEditorRegression.Seconds(0.5);
                if (!rig.source.isPlaying || rig.source.clip != secondData.narrationClip) problems.Add("没有播放新地标的讲解");
                if (rig.source.time > 1.5f) problems.Add("进度=" + rig.source.time.ToString("0.00"));
                if (expected.Count > 0 && rig.ui.subtitleText.text != expected[0].text) problems.Add("字幕区=" + Head(rig.ui.subtitleText.text));
                report.Add(Line(problems.Count == 0, "地点切换后点「播放」：播放 " + second.LandmarkName + " 的讲解", problems));

                // ---- 没有可播放的讲解：模拟识别到一个没有讲解音频的地标（走 NarrationManager 的公开方法）
                problems = new List<string>();
                rig.manager.Stop();
                rig.manager.SetNarration("测试地标", null, "", false);
                yield return TourEditorRegression.Frames(3);
                if (rig.track.State != NarrationState.None) problems.Add("状态=" + rig.track.State);
                if (rig.ui.playButton.interactable) problems.Add("播放按钮可用");
                if (rig.ui.replayButton.interactable) problems.Add("重播按钮可用");
                if (rig.ui.titleText.text != rig.ui.noNarrationTitle) problems.Add("标题=" + rig.ui.titleText.text);
                if (rig.ui.subtitleText.text != rig.ui.noNarrationHint) problems.Add("字幕区=" + Head(rig.ui.subtitleText.text));
                if (rig.ui.timeText.text != Clock(0f) + " / " + Clock(0f)) problems.Add("时间文字=" + rig.ui.timeText.text);
                if (rig.ui.Progress > 0.001f) problems.Add("进度条=" + rig.ui.Progress.ToString("0.00"));
                Click(rig.ui.playButton);
                Click(rig.ui.replayButton);
                rig.ui.OnPlayClicked();   // 就算绕过按钮直接调用，也不应该出声
                rig.ui.OnReplayClicked();
                yield return TourEditorRegression.Seconds(0.3);
                if (rig.source.isPlaying) problems.Add("点了禁用的按钮后出声了");
                report.Add(Line(problems.Count == 0, "没有可播放的讲解：播放和重播按钮为禁用态，点了不出声", problems));
                TourEditorRegression.PanelShot("35_讲解面板_没有讲解");

                // ---- 重新识别到有讲解的地标：恢复
                problems = new List<string>();
                TourTargetSimulator.SetStatus(secondTarget, Status.NO_POSE, SimDistance, SimWidth);
                yield return TourEditorRegression.Seconds(0.3);
                TourTargetSimulator.SetStatus(secondTarget, Status.TRACKED, SimDistance, SimWidth);
                yield return TourEditorRegression.Seconds(0.4);
                if (!rig.ui.playButton.interactable || !rig.ui.replayButton.interactable) problems.Add("按钮没有恢复可用");
                if (rig.ui.titleText.text != second.LandmarkName) problems.Add("标题=" + rig.ui.titleText.text);
                if (rig.track.State != NarrationState.Ready) problems.Add("状态=" + rig.track.State);
                report.Add(Line(problems.Count == 0, "重新识别到 " + second.LandmarkName + "：按钮恢复可用", problems));

                // ---- "打开即播放"是面板上的一个选项（playOnOpen）：关掉后，打开面板只停在"播放"上
                problems = new List<string>();
                rig.Quiet();
                yield return TourEditorRegression.Seconds(0.5);
                rig.ui.playOnOpen = false;
                Click(rig.nav);
                yield return TourEditorRegression.Seconds(0.6);
                if (rig.panels.CurrentId != PanelManager.NarrationId) problems.Add("面板没有打开");
                if (rig.source.isPlaying) problems.Add("自动播放了");
                if (rig.ui.playLabel.text != rig.ui.playText) problems.Add("播放按钮文字=" + rig.ui.playLabel.text);
                Click(rig.ui.playButton);
                yield return TourEditorRegression.Seconds(0.4);
                if (!rig.source.isPlaying) problems.Add("点「播放」后没有播放");
                report.Add(Line(problems.Count == 0, "关掉 playOnOpen 时：打开面板不自动播放，点「播放」才开始", problems));
            }
            finally
            {
                rig.ui.playOnOpen = true;
                TourTargetSimulator.SetStatus(firstTarget, Status.NO_POSE, SimDistance, SimWidth);
                TourTargetSimulator.SetStatus(secondTarget, Status.NO_POSE, SimDistance, SimWidth);
                rig.Quiet();
            }
            yield return TourEditorRegression.Seconds(0.5);
        }

        /// <summary>
        /// "识别后自动讲解"开关：默认关闭；打开后识别到地标就开始播放（与 LandmarkNarration.autoPlayOnFound 走同一条路径）；
        /// 再关闭后恢复。检查前后保持用户自己保存的设置不变。
        /// </summary>
        static IEnumerator AutoNarrateSwitch(List<string> report)
        {
            var rig = Rig.Find(report, "识别后自动讲解开关");
            if (rig == null) yield break;
            var landmarks = TourLandmarkRules.Landmarks;
            var targets = landmarks.Select(rig.TargetOf).ToList();
            if (targets.Count < 3 || targets.Take(3).Any(t => t == null)) { report.Add(Line(false, "识别后自动讲解开关：启用的地标不足 3 个")); yield break; }
            var all = UnityEngine.Object.FindObjectsOfType<LandmarkNarration>(true);

            bool hadKey = PlayerPrefs.HasKey(TourSettings.AutoNarrateKey);
            bool saved = TourSettings.AutoNarrateOnFound;
            try
            {
                rig.Quiet();
                TourSettings.AutoNarrateOnFound = false;
                PlayerPrefs.DeleteKey(TourSettings.AutoNarrateKey);
                yield return TourEditorRegression.Seconds(0.4);

                // ---- 默认（没有保存过设置）：关闭
                var problems = new List<string>();
                if (TourSettings.AutoNarrateOnFound) problems.Add("没有保存过设置时开关是打开的");
                var on = all.Where(n => n.autoPlayOnFound).Select(n => TourLandmarkRules.PathOf(n.transform)).ToList();
                if (on.Count > 0) problems.Add("这些地标的 autoPlayOnFound 是 true：" + string.Join("、", on));
                TourTargetSimulator.SetStatus(targets[0], Status.TRACKED, SimDistance, SimWidth);
                yield return TourEditorRegression.Seconds(0.5);
                if (rig.source.isPlaying) problems.Add("开关关闭时识别后自动播放了");
                TourTargetSimulator.SetStatus(targets[0], Status.NO_POSE, SimDistance, SimWidth);
                yield return TourEditorRegression.Seconds(0.3);
                report.Add(Line(problems.Count == 0, "自动讲解开关默认关闭：识别 " + landmarks[0].LandmarkName + " 后不自动播放", problems));

                // ---- 打开：识别到就播放
                problems = new List<string>();
                TourSettings.AutoNarrateOnFound = true;
                yield return TourEditorRegression.Frames(2);
                if (!TourSettings.AutoNarrateOnFound || PlayerPrefs.GetInt(TourSettings.AutoNarrateKey, 0) != 1) problems.Add("设置没有保存到 PlayerPrefs");
                var off = all.Where(n => !n.autoPlayOnFound).Select(n => TourLandmarkRules.PathOf(n.transform)).ToList();
                if (off.Count > 0) problems.Add("这些地标的 autoPlayOnFound 仍是 false：" + string.Join("、", off));
                TourTargetSimulator.SetStatus(targets[1], Status.TRACKED, SimDistance, SimWidth);
                yield return TourEditorRegression.Seconds(0.5);
                var data = NarrationOf(targets[1]);
                if (!rig.source.isPlaying) problems.Add("识别后没有自动播放");
                else if (data == null || rig.source.clip != data.narrationClip) problems.Add("播放的不是该地标的讲解");
                if (rig.panels.CurrentId != "") problems.Add("自动讲解时弹出了面板：" + rig.panels.CurrentId);
                report.Add(Line(problems.Count == 0, "自动讲解开关打开：识别 " + landmarks[1].LandmarkName + " 后自动播放，不弹面板", problems));

                // ---- 再关闭：恢复
                problems = new List<string>();
                TourSettings.AutoNarrateOnFound = false;
                yield return TourEditorRegression.Frames(2);
                on = all.Where(n => n.autoPlayOnFound).Select(n => TourLandmarkRules.PathOf(n.transform)).ToList();
                if (on.Count > 0) problems.Add("关闭后 autoPlayOnFound 没有恢复：" + string.Join("、", on));
                TourTargetSimulator.SetStatus(targets[1], Status.NO_POSE, SimDistance, SimWidth);
                rig.manager.Stop();
                yield return TourEditorRegression.Seconds(0.3);
                TourTargetSimulator.SetStatus(targets[2], Status.TRACKED, SimDistance, SimWidth);
                yield return TourEditorRegression.Seconds(0.5);
                if (rig.source.isPlaying) problems.Add("关闭后识别仍然自动播放");
                report.Add(Line(problems.Count == 0, "自动讲解开关再关闭：识别 " + landmarks[2].LandmarkName + " 后不自动播放", problems));
            }
            finally
            {
                TourSettings.AutoNarrateOnFound = saved;
                if (!hadKey) PlayerPrefs.DeleteKey(TourSettings.AutoNarrateKey);
                PlayerPrefs.Save();
                foreach (var target in targets) if (target != null) TourTargetSimulator.SetStatus(target, Status.NO_POSE, SimDistance, SimWidth);
                rig.Quiet();
            }
            yield return TourEditorRegression.Seconds(0.5);
        }

        // ------------------------------------------------------------ Play Mode 小工具

        /// <summary>与 PicoRuntimeBridge.HandRay 最终发出的点击事件相同（右手 pointerId）。按钮不可交互时不会触发 onClick。</summary>
        static void Click(Button button)
        {
            ExecuteEvents.Execute(button.gameObject, new PointerEventData(EventSystem.current) { pointerId = UIFeedback.RightPointerId }, ExecuteEvents.pointerClickHandler);
        }

        static LandmarkNarration NarrationOf(ObserverBehaviour observer)
        {
            var binder = observer.GetComponent<VuforiaTargetNarrationBinder>();
            return binder != null && binder.data != null ? binder.data : observer.GetComponentInChildren<LandmarkNarration>(true);
        }

        /// <summary>这段讲解应有的字幕：与运行时相同的优先级（手工时间点文件 > 按字数比例）。</summary>
        static List<SubtitleCue> ExpectedCues(LandmarkNarration data)
        {
            var file = Resources.Load<TextAsset>(SubtitleTrack.ResourceFolder + "/" + data.locationId);
            bool manual;
            string warning;
            return SubtitleTrack.BuildCues(data.narrationText, data.narrationClip.length, file != null ? file.text : null, SubtitleTrack.DefaultDelimiters, out manual, out warning);
        }

        /// <summary>进度条、时间文字与 audioSource 的进度一致。界面在上一帧刷新，所以留一点余量。</summary>
        static List<string> Synced(Rig rig, AudioClip clip)
        {
            var problems = new List<string>();
            float time = rig.source.time;
            float progress = time / clip.length;
            if (Mathf.Abs(rig.ui.Progress - progress) > 0.03f) problems.Add("进度条=" + rig.ui.Progress.ToString("0.000") + "，音频进度=" + progress.ToString("0.000"));
            if (Mathf.Abs(rig.ui.progressFill.anchorMax.x - rig.ui.Progress) > 0.0001f) problems.Add("进度条的填充宽度（" + rig.ui.progressFill.anchorMax.x.ToString("0.000") + "）与 Progress 不一致");
            string total = " / " + Clock(clip.length);
            string shown = rig.ui.timeText.text;
            if (shown != Clock(time) + total && shown != Clock(Mathf.Max(0f, time - 0.3f)) + total) problems.Add("时间文字=" + shown + "，应为 " + Clock(time) + total);
            return problems;
        }

        /// <summary>"分:秒"，向下取整。</summary>
        static string Clock(float seconds)
        {
            int whole = Mathf.FloorToInt(Mathf.Max(0f, seconds));
            return (whole / 60) + ":" + (whole % 60).ToString("00");
        }

        /// <summary>字幕区当前的文字放得下：不溢出、不超过 3 行、字号不低于正文字号。放得下返回 null。</summary>
        static string Fits(TMP_Text text)
        {
            text.ForceMeshUpdate();
            if (text.isTextOverflowing) return "溢出字幕区";
            if (text.textInfo.lineCount > MaxSubtitleLines) return "占了 " + text.textInfo.lineCount + " 行";
            if (text.fontSize < 32f - 0.01f) return "字号缩到了 " + text.fontSize.ToString("0.#");
            return null;
        }

        static float OutputRms(AudioSource source)
        {
            var samples = new float[1024];
            source.GetOutputData(samples, 0);
            double sum = 0;
            foreach (float sample in samples) sum += sample * sample;
            return (float)Math.Sqrt(sum / samples.Length);
        }

        // ------------------------------------------------------------ 小工具

        static SubtitleCue Cue(float start, float end, string text)
        {
            return new SubtitleCue { start = start, end = end, text = text };
        }

        static string Split(string title, string text, params string[] expected)
        {
            var actual = SubtitleTrack.SplitSentences(text);
            return Line(actual.SequenceEqual(expected), title, new[] { "得到 [" + string.Join("|", actual) + "]，应为 [" + string.Join("|", expected) + "]" });
        }

        static string Timeline(string title, IList<SubtitleCue> actual, params SubtitleCue[] expected)
        {
            return Line(Same(actual, expected), title, new[] { "得到 " + Describe(actual) + "，应为 " + Describe(expected) });
        }

        static string Index(string title, IList<SubtitleCue> cues, float time, int expected)
        {
            int actual = SubtitleTrack.IndexAt(cues, time);
            return Line(actual == expected, title, new[] { "t=" + time + " 得到 " + actual + "，应为 " + expected });
        }

        static string Manual(string title, string json, IList<string> sentences, float length, params SubtitleCue[] expected)
        {
            List<SubtitleCue> cues;
            string error;
            bool ok = SubtitleTrack.TryBuildManual(json, sentences, length, out cues, out error);
            return Line(ok && Same(cues, expected), title, new[] { "ok=" + ok + " error=" + error + " 得到 " + Describe(cues) + "，应为 " + Describe(expected) });
        }

        static string ManualRejected(string title, string json, IList<string> sentences, float length)
        {
            List<SubtitleCue> cues;
            string error;
            bool ok = SubtitleTrack.TryBuildManual(json, sentences, length, out cues, out error);
            return Line(!ok && !string.IsNullOrEmpty(error), title + " → 拒绝并说明原因", new[] { "ok=" + ok + " error=" + error });
        }

        static bool Same(IList<SubtitleCue> actual, params SubtitleCue[] expected)
        {
            if (actual == null || actual.Count != expected.Length) return false;
            for (int i = 0; i < expected.Length; i++)
                if (Mathf.Abs(actual[i].start - expected[i].start) > 0.001f || Mathf.Abs(actual[i].end - expected[i].end) > 0.001f || actual[i].text != expected[i].text)
                    return false;
            return true;
        }

        static string Describe(IList<SubtitleCue> cues)
        {
            return cues == null ? "null" : "[" + string.Join(", ", cues.Select(c => c.start.ToString("0.###") + "-" + c.end.ToString("0.###") + " " + c.text)) + "]";
        }

        static string Compact(string text)
        {
            return new string((text ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray());
        }

        static string Head(string text)
        {
            return text.Length <= 10 ? text : text.Substring(0, 10) + "~";
        }
    }
}
#endif
