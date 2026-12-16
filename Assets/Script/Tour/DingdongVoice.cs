using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 叮东说话的声音（2026-10-24，用户要求：头顶冒出对话框就要有声音）。由 DingdongInteraction 加到同一物体上。
    /// - 用阿里云 CosyVoice（qa_config.json 的 dashscopeApiKey，音色、模型与问答朗读相同，默认龙铃）合成；
    ///   叮东的台词都是固定的，启动后在后台按顺序先合成一遍、缓存起来，说的时候气泡和声音同时出现，气泡至少显示到声音播完；
    /// - 还没缓存的句子：先合成（最多等 MaxWaitSeconds），好了再同时出气泡和声音；合成失败或没有 Key 时照常出气泡（没有声音），只打日志；
    /// - 新的一句打断上一句；回归时（DingdongInteraction.SuppressForTests）不联网，直接出气泡。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))] // 与 QAAnswerSpeech 相同：说话用自己的 AudioSource，音效仍只经 AudioFeedback
    public sealed class DingdongVoice : MonoBehaviour
    {
        const string Tag = "[DingdongVoice]";
        public const float MaxWaitSeconds = 4f, TailSeconds = 0.4f;
        const int TimeoutMs = 4000;

        public AvatarSpeechBubble bubble;

        /// <summary>叮东正在出声的实例（嘴型、说话动作用）；没有时为 null。</summary>
        public static DingdongVoice SpeakingNow { get; private set; }
        public static bool AnySpeaking { get { return SpeakingNow != null && SpeakingNow.Speaking; } }

        public AudioSource Source { get; private set; }
        public bool Speaking { get { return Source != null && Source.isPlaying; } }
        public int SpokenCount { get; private set; }
        public int SilentCount { get; private set; }

        readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();
        readonly Dictionary<string, Task<AudioClip>> inFlight = new Dictionary<string, Task<AudioClip>>();
        readonly CancellationTokenSource alive = new CancellationTokenSource();
        readonly SemaphoreSlim one = new SemaphoreSlim(1, 1); // 一个连接一次只合成一句
        CosyVoiceClient client;
        int sayId;

        void Awake()
        {
            Source = GetComponent<AudioSource>();
            Source.playOnAwake = false;
            Source.loop = false;
            Source.spatialBlend = 0f;
            Source.volume = TourSettings.NarrationVolume;
        }

        void OnEnable() { TourSettings.Changed += OnSettingsChanged; }
        void OnDisable() { TourSettings.Changed -= OnSettingsChanged; }
        void OnSettingsChanged() { if (Source != null) Source.volume = TourSettings.NarrationVolume; }

        void OnDestroy()
        {
            alive.Cancel();
            if (client != null) client.Dispose();
            if (SpeakingNow == this) SpeakingNow = null;
            foreach (var clip in cache.Values) if (clip != null) Destroy(clip);
        }

        static bool KeyPresent
        {
            get { var c = QAServerConfig.Current; return c != null && !string.IsNullOrEmpty(c.dashscopeApiKey); }
        }

        /// <summary>启动后把固定台词按顺序先合成一遍（失败的下次说时再试）。</summary>
        public async void Prewarm(IEnumerable<string> lines)
        {
            if (DingdongInteraction.SuppressForTests || !KeyPresent) return;
            foreach (string line in lines)
            {
                if (alive.IsCancellationRequested) return;
                try { await ClipFor(line); }
                catch (Exception e) { Debug.LogWarning(Tag + " prewarm failed: " + e.Message); }
            }
            Debug.Log(Tag + " prewarmed " + cache.Count + " lines");
        }

        /// <summary>说一句：气泡和声音同时出现，气泡至少显示 seconds 秒、并显示到声音播完。</summary>
        public void Say(string line, float seconds)
        {
            Say(line, seconds, true);
        }

        /// <summary>同上；showBubble 为 false 时只有声音（叮东对话问答：对话中的台词写在回答气泡里，头顶不再冒气泡）。</summary>
        public async void Say(string line, float seconds, bool showBubble)
        {
            int id = ++sayId;
            if (Source != null && Source.isPlaying) Source.Stop();
            if (string.IsNullOrEmpty(line)) { if (showBubble) Show(line, seconds); return; }
            AudioClip clip = null;
            if (!cache.TryGetValue(line, out clip) && !DingdongInteraction.SuppressForTests && KeyPresent)
            {
                var task = ClipFor(line);
                var done = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(MaxWaitSeconds)));
                if (id != sayId || this == null) return; // 等的时候又说了别的
                if (done == task && task.Status == TaskStatus.RanToCompletion) clip = task.Result;
            }
            if (id != sayId) return;
            if (clip == null)
            {
                SilentCount++;
                Debug.LogWarning(Tag + " no voice for line (shown without sound): " + line);
                if (showBubble) Show(line, seconds);
                return;
            }
            if (showBubble) Show(line, Mathf.Max(seconds, clip.length + TailSeconds));
            Source.volume = TourSettings.NarrationVolume;
            Source.clip = clip;
            Source.Play();
            SpeakingNow = this;
            SpokenCount++;
        }

        /// <summary>收回正在说的话（声音和气泡）。</summary>
        public void Hush()
        {
            sayId++;
            if (Source != null && Source.isPlaying) Source.Stop();
            if (bubble != null) bubble.Say("", 0f);
        }

        void Show(string line, float seconds)
        {
            if (bubble != null) bubble.Say(line, seconds);
        }

        Task<AudioClip> ClipFor(string line)
        {
            AudioClip cached;
            if (cache.TryGetValue(line, out cached)) return Task.FromResult(cached);
            Task<AudioClip> running;
            if (inFlight.TryGetValue(line, out running)) return running;
            var task = Synthesize(line);
            inFlight[line] = task;
            return task;
        }

        async Task<AudioClip> Synthesize(string line)
        {
            try
            {
                await one.WaitAsync(alive.Token);
                try
                {
                    var config = QAServerConfig.Current;
                    if (config == null || string.IsNullOrEmpty(config.dashscopeApiKey)) return null;
                    if (client == null) client = new CosyVoiceClient(config.dashscopeWsUrl, config.dashscopeApiKey, config.ttsModel, config.ttsVoice);
                    var r = await client.SynthesizeAsync(QAAnswerSpeech.SpeakableText(line), TimeoutMs, alive.Token);
                    if (r.failure != CosyVoiceClient.Failure.None || r.samples == null || r.samples.Length == 0)
                    {
                        Debug.LogWarning(Tag + " synth failed " + r.failure + " " + r.detail);
                        if (r.failure == CosyVoiceClient.Failure.Closed || r.failure == CosyVoiceClient.Failure.Connect) { client.Dispose(); client = null; }
                        return null;
                    }
                    var clip = AudioClip.Create("Dingdong_" + cache.Count, r.samples.Length, 1, r.rate, false);
                    clip.SetData(r.samples, 0);
                    cache[line] = clip;
                    return clip;
                }
                finally { one.Release(); }
            }
            catch (OperationCanceledException) { return null; }
            finally { inFlight.Remove(line); }
        }
    }
}
