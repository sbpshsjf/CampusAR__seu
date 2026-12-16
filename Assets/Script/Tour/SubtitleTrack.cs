using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>一条字幕：在讲解音频的 [start, end) 这段时间里显示 text。</summary>
    [Serializable]
    public struct SubtitleCue
    {
        public float start;
        public float end;
        public string text;
    }

    /// <summary>
    /// 讲解字幕。挂在常驻物体上（讲解面板关着时也要运行）。
    ///
    /// 文字来自 NarrationManager.currentText（识别到地标时由 LandmarkNarration.narrationText 填入）：
    /// 按句界标点分句，再按字数比例把音频时长分给每一句；
    /// 如果 Assets/Resources/Subtitles/&lt;locationId&gt;.json 提供了手工时间点，优先使用它。
    ///
    /// 只读取 NarrationManager 的公开成员，每帧轮询 audioSource 的进度，不改讲解的播放逻辑。
    /// 对外提供两个事件：SentenceChanged（当前句变化，任务 7 的数字人气泡用）、StateChanged（播放状态变化，
    /// "讲解结束"就是 Playing → Ready）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SubtitleTrack : MonoBehaviour
    {
        /// <summary>句界标点。逗号、顿号、冒号不算；换行总是句界。</summary>
        public const string DefaultDelimiters = "。！？；!?;";

        /// <summary>手工时间点文件所在的 Resources 子目录：Assets/Resources/Subtitles/&lt;locationId&gt;.json。</summary>
        public const string ResourceFolder = "Subtitles";

        /// <summary>句界标点后面紧跟的这些符号仍然属于上一句（引号、括号的后半边）。</summary>
        const string Closers = "」』）)”’》】〉\"'";

        [Serializable]
        sealed class ManualFile { public ManualCue[] cues; }

        [Serializable]
        sealed class ManualCue { public float start; public float end; public string text; }

        // ------------------------------------------------------------ 运行时

        public static SubtitleTrack Instance { get; private set; }

        [Tooltip("句界标点；换行总是句界")]
        public string delimiters = DefaultDelimiters;

        readonly List<SubtitleCue> cues = new List<SubtitleCue>();
        LandmarkNarration[] landmarks;
        AudioClip trackedClip;
        string trackedText;
        string trackedName;

        /// <summary>当前讲解的全部字幕。没有讲解或讲解稿为空时是空列表。</summary>
        public IReadOnlyList<SubtitleCue> Cues { get { return cues; } }

        /// <summary>正在显示的字幕下标；讲解没在播（也没暂停）时为 -1。</summary>
        public int CurrentIndex { get; private set; }

        /// <summary>正在显示的字幕文字；没有时为空字符串。</summary>
        public string CurrentText { get { return CurrentIndex >= 0 && CurrentIndex < cues.Count ? cues[CurrentIndex].text : ""; } }

        /// <summary>最近一次轮询得到的播放状态。</summary>
        public NarrationState State { get; private set; }

        /// <summary>当前讲解所属地标的 locationId。</summary>
        public string LocationId { get; private set; }

        /// <summary>当前字幕用的是手工时间点（否则是按字数比例）。</summary>
        public bool UsingManualTimings { get; private set; }

        /// <summary>当前句变化：参数是下标和文字；下标 -1、文字为空表示现在没有字幕。</summary>
        public event Action<int, string> SentenceChanged;

        /// <summary>播放状态变化：参数是旧状态、新状态。讲解播完或被停止时是 Playing → Ready。</summary>
        public event Action<NarrationState, NarrationState> StateChanged;

        void Awake()
        {
            if (Instance != null && Instance != this) Debug.LogWarning("[Subtitle] 场景里有多个 SubtitleTrack，使用最后一个。");
            Instance = this;
            CurrentIndex = -1;
            LocationId = "";
            landmarks = FindObjectsOfType<LandmarkNarration>(true);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            Refresh();
        }

        /// <summary>
        /// 与 NarrationManager 同步：讲解换了就重建字幕，再按当前进度更新状态和当前句。
        /// 每帧由 Update 调用；界面在读取之前也可以调用一次，保证同一帧里读到的是最新的。
        /// </summary>
        public void Refresh()
        {
            var manager = NarrationManager.Instance;
            var clip = manager != null ? manager.currentClip : null;
            string text = manager != null ? manager.currentText : null;
            string landmarkName = manager != null ? manager.currentLandmarkName : null;
            if (clip != trackedClip || text != trackedText || landmarkName != trackedName) Rebuild(clip, text, landmarkName);

            var state = NarrationPlayback.GetState(manager);
            int index = state == NarrationState.Playing || state == NarrationState.Paused ? IndexAt(cues, manager.audioSource.time) : -1;

            if (state != State)
            {
                var previous = State;
                State = state;
                if (StateChanged != null) StateChanged(previous, state);
            }
            SetCurrent(index);
        }

        void SetCurrent(int index)
        {
            if (index == CurrentIndex) return;
            CurrentIndex = index;
            if (SentenceChanged != null) SentenceChanged(index, CurrentText);
        }

        void Rebuild(AudioClip clip, string text, string landmarkName)
        {
            trackedClip = clip;
            trackedText = text;
            trackedName = landmarkName;

            SetCurrent(-1); // 旧讲解的字幕先收掉，免得下标相同的新句子不触发事件
            cues.Clear();
            UsingManualTimings = false;
            LocationId = clip != null ? FindLocationId(clip, landmarkName) : "";
            if (clip == null) return;

            var file = LocationId.Length > 0 ? Resources.Load<TextAsset>(ResourceFolder + "/" + LocationId) : null;
            bool manual;
            string warning;
            cues.AddRange(BuildCues(text, clip.length, file != null ? file.text : null, delimiters, out manual, out warning));
            UsingManualTimings = manual;
            if (!string.IsNullOrEmpty(warning))
                Debug.LogWarning("[Subtitle] " + ResourceFolder + "/" + LocationId + ".json 不合法，改用按字数比例的时间轴：" + warning);
            Debug.Log("[Subtitle] " + landmarkName + "（" + LocationId + "）：" + cues.Count + " 句，" + (manual ? "手工时间点" : "按字数比例") + "，音频 " + clip.length.ToString("0.0") + " s");
        }

        /// <summary>
        /// 这段讲解属于哪个地标。目标丢失后 AppContext 里的地点会被清掉，而讲解还在播，
        /// 所以先按音频和名称在场景的地标数据里找，找不到再用 AppContext 的当前地点。
        /// </summary>
        string FindLocationId(AudioClip clip, string landmarkName)
        {
            foreach (var landmark in landmarks)
                if (landmark != null && landmark.narrationClip == clip && landmark.landmarkName == landmarkName && !string.IsNullOrEmpty(landmark.locationId))
                    return landmark.locationId;
            return AppContext.I != null ? AppContext.I.CurrentLocationId ?? "" : "";
        }

        // ------------------------------------------------------------ 分句与时间轴（纯函数）

        /// <summary>按句界标点和换行把讲解稿切成句子。标点留在句尾，首尾空白去掉，空句丢掉。</summary>
        public static List<string> SplitSentences(string text, string delimiters = DefaultDelimiters)
        {
            var result = new List<string>();
            if (string.IsNullOrEmpty(text)) return result;
            if (delimiters == null) delimiters = DefaultDelimiters;

            var current = new StringBuilder();
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i++];
                if (c == '\n' || c == '\r')
                {
                    Flush(current, result);
                    continue;
                }
                current.Append(c);
                if (delimiters.IndexOf(c) < 0) continue;
                // 连续的句末标点（？！）和紧跟的引号、括号都留在这一句里。
                while (i < text.Length && (delimiters.IndexOf(text[i]) >= 0 || Closers.IndexOf(text[i]) >= 0)) current.Append(text[i++]);
                Flush(current, result);
            }
            Flush(current, result);
            return result;
        }

        static void Flush(StringBuilder current, List<string> result)
        {
            string sentence = current.ToString().Trim();
            current.Length = 0;
            if (sentence.Length > 0) result.Add(sentence);
        }

        /// <summary>一句话里要读出来的字符数：汉字、字母、数字各算 1 个，标点和空白不算。</summary>
        public static int SpokenLength(string sentence)
        {
            if (string.IsNullOrEmpty(sentence)) return 0;
            int count = 0;
            for (int i = 0; i < sentence.Length; i++)
            {
                if (char.IsLetterOrDigit(sentence, i)) count++;
                if (char.IsHighSurrogate(sentence[i])) i++;
            }
            return count;
        }

        /// <summary>
        /// 按字数比例把音频时长分给每一句：第 i 句从"前面各句的字数 ÷ 总字数 × 片长"开始，到下一句开始为止。
        /// 没有可读字符的句子按 1 个字计，保证时间轴严格递增。
        /// </summary>
        public static List<SubtitleCue> BuildProportional(IList<string> sentences, float clipLength)
        {
            var result = new List<SubtitleCue>();
            if (sentences == null || sentences.Count == 0) return result;

            var weights = new int[sentences.Count];
            int total = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                weights[i] = Mathf.Max(1, SpokenLength(sentences[i]));
                total += weights[i];
            }

            float length = Mathf.Max(0f, clipLength);
            int before = 0;
            for (int i = 0; i < weights.Length; i++)
            {
                float start = length * before / total;
                before += weights[i];
                float end = i == weights.Length - 1 ? length : length * before / total;
                result.Add(new SubtitleCue { start = start, end = end, text = sentences[i] });
            }
            return result;
        }

        /// <summary>
        /// 解析手工时间点（Assets/Resources/Subtitles/&lt;locationId&gt;.json）：
        /// {"cues":[{"start":0.0,"end":4.8,"text":"第一句。"},{"start":5.2}, ...]}
        /// start 必填，单位秒，逐条递增；end 省略时取下一条的 start（最后一条取片长）；
        /// text 省略时沿用自动分句的第 i 句，这时条数必须与自动分句数相同。
        /// 不合法时返回 false，error 里是原因。
        /// </summary>
        public static bool TryBuildManual(string json, IList<string> sentences, float clipLength, out List<SubtitleCue> cues, out string error)
        {
            cues = new List<SubtitleCue>();
            error = "";

            ManualFile file;
            try { file = JsonUtility.FromJson<ManualFile>(json); }
            catch (Exception e)
            {
                error = "JSON 解析失败：" + e.Message;
                return false;
            }
            if (file == null || file.cues == null || file.cues.Length == 0)
            {
                error = "没有 cues 条目";
                return false;
            }

            var items = file.cues;
            int sentenceCount = sentences != null ? sentences.Count : 0;
            for (int i = 0; i < items.Length; i++)
            {
                string place = "第 " + (i + 1) + " 条";
                if (string.IsNullOrWhiteSpace(items[i].text) && items.Length != sentenceCount)
                    error = place + "没有 text，而条数（" + items.Length + "）与自动分句数（" + sentenceCount + "）不一致";
                else if (items[i].start < 0f)
                    error = place + "的 start 为负";
                else if (i > 0 && items[i].start <= items[i - 1].start)
                    error = place + "的 start 没有比上一条大";
                else if (clipLength > 0f && items[i].start >= clipLength)
                    error = place + "的 start 超出音频长度 " + clipLength.ToString("0.00") + " s";
                if (error.Length > 0) return false;
            }

            for (int i = 0; i < items.Length; i++)
            {
                float next = i + 1 < items.Length ? items[i + 1].start : Mathf.Max(clipLength, items[i].start);
                float end = items[i].end > items[i].start ? Mathf.Min(items[i].end, next) : next;
                string text = string.IsNullOrWhiteSpace(items[i].text) ? sentences[i] : items[i].text.Trim();
                cues.Add(new SubtitleCue { start = items[i].start, end = end, text = text });
            }
            return true;
        }

        /// <summary>
        /// 生成一段讲解的字幕：有合法的手工时间点就用它，否则分句后按字数比例分配。
        /// 手工时间点不合法时回退到比例法，原因放在 warning 里。
        /// </summary>
        public static List<SubtitleCue> BuildCues(string text, float clipLength, string manualJson, string delimiters, out bool manual, out string warning)
        {
            manual = false;
            warning = "";
            var sentences = SplitSentences(text, delimiters);
            if (!string.IsNullOrWhiteSpace(manualJson))
            {
                List<SubtitleCue> manualCues;
                if (TryBuildManual(manualJson, sentences, clipLength, out manualCues, out warning))
                {
                    manual = true;
                    return manualCues;
                }
            }
            return BuildProportional(sentences, clipLength);
        }

        /// <summary>time 时刻正在显示的字幕下标；不在任何一条的 [start, end) 之内时返回 -1。</summary>
        public static int IndexAt(IList<SubtitleCue> cues, float time)
        {
            if (cues == null) return -1;
            int found = -1;
            for (int i = 0; i < cues.Count && cues[i].start <= time; i++) found = i; // 一段讲解只有几条字幕，顺序找就够
            return found >= 0 && time < cues[found].end ? found : -1;
        }
    }
}
