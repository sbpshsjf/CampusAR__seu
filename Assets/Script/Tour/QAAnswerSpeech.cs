using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SRTP.Tour.UI;
using TMPro;
using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 回答朗读（2026-10-12，用户确认）：问答拿到回答后，在头显本地用离线语音合成（sherpa-onnx，女声 matcha-icefall-zh-baker +
    /// vocos 声码器）把回答念出来。挂在问答面板 Question 上，用同一物体上的 2D AudioSource（场景里放好，与讲解 NarrationManager 的做法相同；
    /// 任务 12 规定导览脚本不自建声源）。
    ///
    /// - 订阅 QAPanelController.StateChanged：Answered 时读 LastAnswer，Sending / Failed / Rejected 时停止（失败和提示不读）；
    /// - 读的文字与回答区显示的相同（QAPanelView.Sanitize），按 。！？；!?; 和换行切句，长句在逗号后切，每句记下起点（跟读翻页用）；
    ///   每句先整理成模型读得出的样子（SpeakableText），一句一句合成，只提前 1 句，句间停顿 sentenceGap；
    /// - 停止：问答面板关闭（OnDisable）、开始语音输入、讲解在播、应用进后台、「停止」按钮；连续 3 句合成失败也停止；
    /// - 音量跟随设置里的「讲解音量」；
    /// - 模型全应用加载一次（Preload，打开问答面板时）。插件的两个坑在这里处理：规则文件逐个拼成绝对路径
    ///   （插件只给第一个拼目录，sherpa-onnx 会拒绝整个配置）；等识别模型加载结束再初始化（插件解包没有加锁，失败时会删掉整个目录）。
    /// IL2CPP 下插件的生成只能"软取消"：停止时正在合成的一句会合成完，结果丢弃。
    /// 编辑器里没有原生库，用 Simulation 模拟加载和合成（回归检查用）。
    ///
    /// 龙铃音色（2026-10-23，用户确认）：qa_config.json 里有阿里云 Key（dashscopeApiKey）时，每句先用龙铃在线合成（CosyVoiceClient，
    /// 一段回答一条连接，每句超时 OnlineTimeoutMs）。某句失败（超时、连不上、服务出错、连接断开、没有音频）时，这句用离线女声重合成，
    /// 本段剩下的句子都用离线；下一段重新先试龙铃。Key 被拒（401 / 403）后本次运行不再试龙铃。没有 Key 时与改动前完全一样。
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(AudioSource))]
    public sealed class QAAnswerSpeech : MonoBehaviour
    {
        public enum SpeechState { Idle, Waiting, Speaking }
        public enum Engine { None, Online, Offline }

        /// <summary>一句：在显示文字里的起点（第一个非空白字符）、长度，以及整理后交给模型的文字。</summary>
        public struct Segment
        {
            public int start;
            public int length;
            public string speech;
        }

        /// <summary>编辑器和回归检查用的模拟引擎：不加载原生库，"合成"出安静的正弦波，时长按字数。头显上为 null。</summary>
        public sealed class SimulatedEngine
        {
            public bool loadFails;
            public bool loading;
            public float secondsPerChar = 0.2f;
            /// <summary>接下来几次合成返回失败。</summary>
            public int failNext;
            /// <summary>
            /// 大于 0 时模拟头显上的引擎：一次只合成一句（排队），每句用这么多秒；排队时可以取消、合成中不能取消
            /// （与插件 TtsEngine 的 semaphore.WaitAsync(ct) 和 IL2CPP 下不能中途取消相同）。0 时下一帧就返回。
            /// </summary>
            public float synthSeconds;
            /// <summary>交给"模型"的每句文字（按调用顺序）。</summary>
            public readonly List<string> synthesized = new List<string>();
            // 龙铃音色：模拟在线合成。onlineEnabled 相当于配了 Key；先成功 onlineFailAfter 句，之后 onlineFailCount 句返回 onlineFailNext。
            public bool onlineEnabled;
            public CosyVoiceClient.Failure onlineFailNext;
            public int onlineFailCount;
            public int onlineFailAfter;
            /// <summary>每句在线合成用的秒数（0 时下一帧返回）；等待中可以取消。</summary>
            public float onlineSeconds;
            /// <summary>尝试在线合成的每句文字（含失败的，按调用顺序）。</summary>
            public readonly List<string> onlineSynthesized = new List<string>();
        }

        public static SimulatedEngine Simulation = Application.isEditor ? new SimulatedEngine() : null;

        /// <summary>龙铃一句的超时：这么久没收到任何数据（第一句含建立连接）就算失败；长句只要数据一直在来就不超时。</summary>
        public const int OnlineTimeoutMs = 3000;
        public const int MaxSentenceChars = 40, MinPieceChars = 10, HardCutChars = 80, MaxFailuresInRow = 3;
        public const string SpeakLabel = "朗读", StopLabel = "停止", SpeakIcon = "volume_up", StopIcon = "stop";
        public const string ReasonFinished = "读完", ReasonButton = "按钮", ReasonNewQuestion = "开始新的提问", ReasonPanelClosed = "面板关闭",
            ReasonVoiceInput = "语音输入", ReasonNarration = "讲解开始", ReasonPaused = "应用进入后台", ReasonEngine = "模型不可用",
            ReasonFailures = "连续 3 句合成失败", ReasonReplaced = "新的朗读";

        const string ProfileFolder = "tts-models/";
        const int SimulatedRate = 22050;

        public QAPanelController controller;
        public QALocalVoiceInput voiceInput;
        [Tooltip("只用它的字体：朗读的文字和回答区显示的文字用同一套整理（QAPanelView.Sanitize），句子起点才能对上页码")]
        public TMP_Text answerBody;
        [Tooltip("句间停顿（秒）")]
        public float sentenceGap = 0.15f;

        public SpeechState State { get; private set; }
        /// <summary>朗读中（含等模型、等第一句合成）。</summary>
        public bool Speaking { get { return State != SpeechState.Idle; } }
        /// <summary>正在读（或最近一次读）的显示文字。</summary>
        public string Text { get; private set; } = "";
        public IList<Segment> Segments { get { return segments.AsReadOnly(); } }
        /// <summary>正在播的句子在 Segments 里的下标；还没开始播、停止后为 -1。</summary>
        public int SegmentIndex { get; private set; } = -1;
        /// <summary>开始朗读的次数（回归检查、跟读翻页用）。</summary>
        public int StartCount { get; private set; }
        /// <summary>读完的次数。</summary>
        public int CompletedCount { get; private set; }
        public string LastStopReason { get; private set; } = "";
        /// <summary>这个组件建了、还没销毁的 AudioClip 数。</summary>
        public int LiveClips { get; private set; }
        /// <summary>每播一句记下它的朗读文字（回归检查用）。</summary>
        public readonly List<string> PlayedLog = new List<string>();
        public AudioSource Source { get; private set; }
        /// <summary>本段最近一次出声的句子用的引擎（还没出声时为 None）。</summary>
        public Engine SessionEngine { get; private set; }
        /// <summary>本段在线合成失败过、改用了离线。</summary>
        public bool FellBack { get; private set; }
        /// <summary>退回原因（CosyVoiceClient.Failure 的名字）；没有退回时为空串。</summary>
        public string FallbackReason { get; private set; } = "";
        /// <summary>本段开始时打算用的引擎：有 Key（且没判定 Key 无效）为 Online，否则 Offline。</summary>
        public Engine PlannedEngine { get; private set; }

        /// <summary>
        /// 研究记录用：本段实际用的声音 longling（全程龙铃）/ fallback（中途退回离线）/ offline（全程离线）/ none（第一句出声前就停了）。
        /// </summary>
        public string EngineLabel
        {
            get
            {
                if (FellBack) return "fallback";
                if (SessionEngine == Engine.Online) return "longling";
                return SessionEngine == Engine.Offline ? "offline" : "none";
            }
        }

        /// <summary>研究记录用：本段开始时打算用的声音 longling / offline。</summary>
        public string PlannedLabel { get { return PlannedEngine == Engine.Online ? "longling" : "offline"; } }

        public event Action<QAAnswerSpeech> Changed;

        /// <summary>有实例正在出声（数字人说话动作、背景音乐避让用）。</summary>
        public static bool AnySpeaking { get { return speakingNow != null && speakingNow.State == SpeechState.Speaking && speakingNow.isActiveAndEnabled; } }

        /// <summary>叮东吉祥物（2026-10-20）：正在出声的实例（AnySpeaking 为真时），没有时为 null；嘴型从它的 Source 取音量。</summary>
        public static QAAnswerSpeech SpeakingNow { get { return AnySpeaking ? speakingNow : null; } }

        static QAAnswerSpeech speakingNow;

        // ------------------------------------------------------------ 龙铃在线合成（全应用状态）

        static bool onlineUnauthorized;

        /// <summary>配了阿里云 Key、且本次运行没有被判定 Key 无效。</summary>
        public static bool OnlineAvailable
        {
            get
            {
                if (onlineUnauthorized) return false;
                if (Simulation != null) return Simulation.onlineEnabled;
                var config = QAServerConfig.Current;
                return config != null && !string.IsNullOrEmpty(config.dashscopeApiKey);
            }
        }

        /// <summary>阿里云拒绝了 Key（本次运行不再试龙铃，重启应用后再试）。</summary>
        public static bool OnlineUnauthorized { get { return onlineUnauthorized; } }

        /// <summary>龙铃或离线模型至少有一个可用（朗读按钮的显隐）。</summary>
        public static bool CanSpeak { get { return OnlineAvailable || !EngineFailed; } }

        /// <summary>当前开着的在线连接数（每段回答最多 1 条；回归检查用）。</summary>
        public static int OnlineOpenCount { get; private set; }

        /// <summary>回归检查用：清掉"Key 无效"的判定（相当于重启应用）。</summary>
        public static void ResetOnlineState()
        {
            onlineUnauthorized = false;
        }

        struct Ready
        {
            public int index;
            public AudioClip clip;
            public Engine engine;
        }

        struct OnlineOutcome
        {
            public Synth synth;
            public CosyVoiceClient.Failure failure;
            public string detail;
        }

        sealed class Synth
        {
            public float[] samples;
            public int rate;
            public long ms;
        }

        readonly List<Segment> segments = new List<Segment>();
        readonly Queue<Ready> ready = new Queue<Ready>();
        AudioClip current;
        int session;
        // 每个会话一个取消源：停止、换一段、读完时取消，引擎前面排队的合成请求随之取消（正在合成的那句仍会合成完，结果丢弃）。
        CancellationTokenSource sessionCts = new CancellationTokenSource();
        bool producing;
        int failuresInRow;
        float nextPlayAt;
        float startedAt;
        bool firstSoundLogged;
        // 本段改用了离线；本段的在线连接（模拟时只记"开着"）
        bool sessionOffline;
        CosyVoiceClient online;
        bool onlineOpen;

        // ------------------------------------------------------------ 合成模型（全应用一份）

        enum EngineState { NotStarted, Loading, Ready, Failed }

        static EngineState engine;
        static string engineError = "";

        public static bool EngineReady { get { return Simulation != null ? !Simulation.loadFails && !Simulation.loading : engine == EngineState.Ready; } }
        public static bool EngineFailed { get { return Simulation != null ? Simulation.loadFails : engine == EngineState.Failed; } }
        public static bool EngineLoading { get { return Simulation != null ? Simulation.loading && !Simulation.loadFails : engine == EngineState.Loading; } }
        public static string EngineError { get { return Simulation != null ? (Simulation.loadFails ? "编辑器模拟" : "") : engineError; } }

        /// <summary>服务器信息页「朗读」一行：用什么声音（龙铃 / 离线女声及原因）+ 离线模型的状态。</summary>
        public static string Description
        {
            get
            {
                string voice;
                if (onlineUnauthorized) voice = "离线女声（阿里云 Key 无效）";
                else if (Simulation != null) voice = Simulation.onlineEnabled ? "龙铃（在线）· 离线女声备用" : "离线女声（未设置阿里云 Key）";
                else voice = QAServerConfig.DescribeTts(QAServerConfig.Current);
                return voice + "；离线模型" + OfflineDescription;
            }
        }

        static string OfflineDescription
        {
            get
            {
                if (Simulation != null)
                    return Simulation.loadFails ? "不可用（编辑器模拟）" : Simulation.loading ? "加载中（编辑器模拟）" : "可用（编辑器模拟）";
                switch (engine)
                {
                    case EngineState.Ready: return "可用（模型已加载）";
                    case EngineState.Loading: return "加载中";
                    case EngineState.Failed: return "不可用（" + engineError + "）";
                    default: return "未加载";
                }
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static PonyuDev.SherpaOnnx.Tts.TtsService tts;
#endif

        /// <summary>开始在后台加载合成模型（整个应用只加载一次；打开问答面板时调用）。</summary>
        public static void Preload()
        {
            if (Simulation != null || engine != EngineState.NotStarted) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            LoadEngine();
#else
            engine = EngineState.Failed;
            engineError = "当前平台没有语音合成库";
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static async void LoadEngine()
        {
            engine = EngineState.Loading;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                // 插件解包没有加锁：等识别模型加载结束再开始，免得两边同时写同一批文件。
                while (QALocalVoiceInput.EngineLoading) await Task.Yield();
                long waited = watch.ElapsedMilliseconds;
                var settings = await PonyuDev.SherpaOnnx.Tts.Config.TtsSettingsLoader.LoadAsync();
                await Cysharp.Threading.Tasks.UniTask.SwitchToMainThread();
                var profile = PonyuDev.SherpaOnnx.Tts.Config.TtsSettingsLoader.GetActiveProfile(settings);
                if (profile == null) throw new InvalidOperationException("tts-settings.json 里没有可用的配置");
                bool extracted = await PonyuDev.SherpaOnnx.Common.Platform.StreamingAssetsCopier.EnsureProfileExtractedAsync(ProfileFolder + profile.profileName);
                await Cysharp.Threading.Tasks.UniTask.SwitchToMainThread();
                if (!extracted) throw new IOException("模型文件解包失败");
                string dir = PonyuDev.SherpaOnnx.Tts.Config.TtsModelPathResolver.GetModelDirectory(profile.profileName, profile.modelSource);
                profile.ruleFsts = AbsoluteRuleFsts(dir, profile.ruleFsts);
                var service = new PonyuDev.SherpaOnnx.Tts.TtsService();
                await Task.Run(() => service.LoadProfile(profile));
                if (!service.IsReady) throw new InvalidOperationException("合成引擎没有就绪");
                tts = service;
                engine = EngineState.Ready;
                Debug.Log("[QATTS] 模型加载完成，用时 " + watch.ElapsedMilliseconds + " ms（其中等识别模型 " + waited + " ms；" + profile.profileName + "，采样率 " + service.SampleRate + "）");
            }
            catch (Exception e)
            {
                engine = EngineState.Failed;
                engineError = e.GetType().Name;
                Debug.LogWarning("[QATTS] 模型加载失败：" + e);
            }
        }
#endif

        /// <summary>把逗号分隔的规则文件逐个拼成绝对路径；已是绝对路径的不变，去掉空白和空项。</summary>
        public static string AbsoluteRuleFsts(string modelDir, string ruleFsts)
        {
            if (string.IsNullOrEmpty(ruleFsts)) return "";
            var parts = new List<string>();
            foreach (string raw in ruleFsts.Split(','))
            {
                string part = raw.Trim();
                if (part.Length == 0) continue;
                parts.Add(Path.IsPathRooted(part) ? part : Path.Combine(modelDir ?? "", part));
            }
            return string.Join(",", parts.ToArray());
        }

        // ------------------------------------------------------------ 朗读

        /// <summary>从第一句开始读这段显示文字（先停止正在读的）。没有能读的字或模型不可用时返回 false。</summary>
        public bool Speak(string displayText)
        {
            if (Speaking) StopInternal(ReasonReplaced);
            NextSession();
            Text = displayText ?? "";
            segments.Clear();
            segments.AddRange(SpeechSegments(Text));
            SegmentIndex = -1;
            if (!isActiveAndEnabled) return false;
            if (segments.Count == 0)
            {
                Debug.Log("[QATTS] 没有可朗读的文字（" + Text.Length + " 字）");
                return false;
            }
            Preload();
            SessionEngine = Engine.None;
            FellBack = false;
            FallbackReason = "";
            sessionOffline = !OnlineAvailable;
            PlannedEngine = sessionOffline ? Engine.Offline : Engine.Online;
            if (!CanSpeak)
            {
                LastStopReason = ReasonEngine;
                Debug.Log("[QATTS] 龙铃和离线模型都不可用，不朗读（" + EngineError + "）");
                RaiseChanged();
                return false;
            }
            StartCount++;
            failuresInRow = 0;
            firstSoundLogged = false;
            startedAt = Time.realtimeSinceStartup;
            nextPlayAt = 0f;
            producing = true;
            SetState(SpeechState.Waiting);
            Debug.Log("[QATTS] 开始朗读：" + segments.Count + " 句，" + Text.Length + " 字，" + (sessionOffline ? "离线女声" : "先试龙铃"));
            Produce(session);
            return true;
        }

        /// <summary>停止朗读并丢弃还没播的句子。</summary>
        public void Stop(string reason)
        {
            if (Speaking) StopInternal(reason);
        }

        /// <summary>「停止 / 朗读」按钮：朗读中就停止，否则从头再读当前回答。</summary>
        public void OnButtonClicked()
        {
            if (Speaking)
            {
                Stop(ReasonButton);
                return;
            }
            if (controller != null && controller.State == QAPanelController.QaState.Answered) Speak(DisplayText(controller.LastAnswer));
        }

        string DisplayText(string answer)
        {
            return QAPanelView.Sanitize(answer, answerBody != null ? answerBody.font : null);
        }

        /// <summary>换一个会话：旧会话的合成结果一律丢弃，还在排队的合成请求取消。</summary>
        void NextSession()
        {
            session++;
            sessionCts.Cancel();
            sessionCts = new CancellationTokenSource();
            CloseOnline();
        }

        /// <summary>关掉本段的在线连接（正在合成的一句立即结束）。</summary>
        void CloseOnline()
        {
            if (online != null)
            {
                online.Dispose();
                online = null;
            }
            if (onlineOpen)
            {
                onlineOpen = false;
                OnlineOpenCount--;
            }
        }

        void StopInternal(string reason)
        {
            NextSession();
            producing = false;
            ClearQueue();
            if (Source != null)
            {
                Source.Stop();
                Source.clip = null;
            }
            ReleaseCurrent();
            SegmentIndex = -1;
            LastStopReason = reason;
            Debug.Log("[QATTS] 停止（" + reason + "）");
            SetState(SpeechState.Idle);
        }

        /// <summary>按顺序合成，最多提前 1 句；每次 await 之后核对会话号，停止或换了一段就丢弃结果。</summary>
        async void Produce(int id)
        {
            var token = sessionCts.Token;
            try
            {
                if (sessionOffline && !await OfflineReady(id)) return;
                for (int i = 0; i < segments.Count; i++)
                {
                    while (ready.Count >= 1)
                    {
                        await Task.Yield();
                        if (id != session) return;
                    }
                    Synth result = null;
                    Engine used = Engine.Offline;
                    if (!sessionOffline)
                    {
                        OnlineOutcome outcome;
                        try { outcome = await SynthesizeOnline(segments[i].speech, token); }
                        catch (OperationCanceledException) { return; }
                        if (id != session) return;
                        if (outcome.failure == CosyVoiceClient.Failure.None)
                        {
                            result = outcome.synth;
                            used = Engine.Online;
                        }
                        else
                        {
                            sessionOffline = true;
                            FellBack = true;
                            FallbackReason = outcome.failure.ToString();
                            if (outcome.failure == CosyVoiceClient.Failure.Unauthorized) onlineUnauthorized = true;
                            CloseOnline();
                            Debug.LogWarning("[QATTS] 第 " + (i + 1) + "/" + segments.Count + " 句龙铃合成失败（" + FallbackReason + " " + outcome.detail + "），本段改用离线女声"
                                + (onlineUnauthorized ? "；阿里云 Key 无效，本次运行不再试龙铃" : ""));
                            if (!await OfflineReady(id)) return;
                        }
                    }
                    if (result == null)
                    {
                        try { result = await Synthesize(segments[i].speech, token); }
                        catch (OperationCanceledException) { return; } // 停止或换了一段：排队的请求已取消
                        catch (Exception e)
                        {
                            result = null;
                            Debug.LogWarning("[QATTS] 合成出错：" + e.GetType().Name + " " + e.Message);
                        }
                    }
                    if (id != session) return;
                    if (result == null || result.samples == null || result.samples.Length == 0 || result.rate <= 0)
                    {
                        failuresInRow++;
                        Debug.LogWarning("[QATTS] 第 " + (i + 1) + "/" + segments.Count + " 句合成失败，跳过");
                        if (failuresInRow >= MaxFailuresInRow)
                        {
                            StopInternal(ReasonFailures);
                            return;
                        }
                        continue;
                    }
                    failuresInRow = 0;
                    var clip = AudioClip.Create("QATTS_" + i, result.samples.Length, 1, result.rate, false);
                    clip.SetData(result.samples, 0);
                    LiveClips++;
                    ready.Enqueue(new Ready { index = i, clip = clip, engine = used });
                    float seconds = result.samples.Length / (float)result.rate;
                    Debug.Log("[QATTS] 第 " + (i + 1) + "/" + segments.Count + " 句（" + (used == Engine.Online ? "龙铃" : "离线") + "）：合成 " + result.ms + " ms，音频 " + seconds.ToString("0.00") + " s，实时率 "
                        + (result.ms / 1000f / Mathf.Max(seconds, 0.001f)).ToString("0.000"));
                }
            }
            catch (Exception e)
            {
                if (id != session) return;
                Debug.LogWarning("[QATTS] 朗读出错：" + e);
                StopInternal(ReasonFailures);
            }
            finally
            {
                if (id == session) producing = false;
            }
        }

        /// <summary>等离线模型加载完；不可用时停止朗读。会话变了或已停止返回 false。</summary>
        async Task<bool> OfflineReady(int id)
        {
            while (EngineLoading)
            {
                await Task.Yield();
                if (id != session) return false;
            }
            if (id != session) return false;
            if (!EngineReady)
            {
                StopInternal(ReasonEngine);
                return false;
            }
            return true;
        }

        /// <summary>龙铃合成一句（本段第一次调用时建立连接）。失败在结果里返回；停止或换段时抛 OperationCanceledException。</summary>
        async Task<OnlineOutcome> SynthesizeOnline(string text, CancellationToken ct)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (!onlineOpen)
            {
                onlineOpen = true;
                OnlineOpenCount++;
            }
            if (Simulation != null)
            {
                Simulation.onlineSynthesized.Add(text);
                if (Simulation.onlineSeconds > 0f) await Task.Delay(Mathf.RoundToInt(Simulation.onlineSeconds * 1000f), ct);
                else await Task.Yield();
                ct.ThrowIfCancellationRequested();
                if (Simulation.onlineFailAfter > 0) Simulation.onlineFailAfter--;
                else if (Simulation.onlineFailCount > 0 && Simulation.onlineFailNext != CosyVoiceClient.Failure.None)
                {
                    Simulation.onlineFailCount--;
                    return new OnlineOutcome { failure = Simulation.onlineFailNext, detail = "编辑器模拟" };
                }
                int count = Mathf.Max(1, Mathf.RoundToInt(text.Length * Simulation.secondsPerChar * SimulatedRate));
                var samples = new float[count];
                for (int i = 0; i < count; i++) samples[i] = 0.02f * Mathf.Sin(2f * Mathf.PI * 330f * i / SimulatedRate);
                return new OnlineOutcome { synth = new Synth { samples = samples, rate = SimulatedRate, ms = watch.ElapsedMilliseconds } };
            }
            var config = QAServerConfig.Current;
            if (config == null || string.IsNullOrEmpty(config.dashscopeApiKey)) return new OnlineOutcome { failure = CosyVoiceClient.Failure.Connect, detail = "没有阿里云 Key" };
            if (online == null) online = new CosyVoiceClient(config.dashscopeWsUrl, config.dashscopeApiKey, config.ttsModel, config.ttsVoice);
            var r = await online.SynthesizeAsync(text, OnlineTimeoutMs, ct);
            ct.ThrowIfCancellationRequested();
            if (r.failure != CosyVoiceClient.Failure.None) return new OnlineOutcome { failure = r.failure, detail = r.detail };
            return new OnlineOutcome { synth = new Synth { samples = r.samples, rate = r.rate, ms = r.ms } };
        }

        static readonly System.Threading.SemaphoreSlim SimulatedEngineLock = new System.Threading.SemaphoreSlim(1, 1);

        static async Task<Synth> Synthesize(string text, CancellationToken ct)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            if (Simulation != null)
            {
                if (Simulation.synthSeconds > 0f)
                {
                    await SimulatedEngineLock.WaitAsync(ct);
                    try { await Task.Delay(Mathf.RoundToInt(Simulation.synthSeconds * 1000f)); }
                    finally { SimulatedEngineLock.Release(); }
                }
                else await Task.Yield(); // 模拟合成用掉的时间
                ct.ThrowIfCancellationRequested();
                if (Simulation.failNext > 0)
                {
                    Simulation.failNext--;
                    return null;
                }
                Simulation.synthesized.Add(text);
                int count = Mathf.Max(1, Mathf.RoundToInt(text.Length * Simulation.secondsPerChar * SimulatedRate));
                var samples = new float[count];
                for (int i = 0; i < count; i++) samples[i] = 0.02f * Mathf.Sin(2f * Mathf.PI * 220f * i / SimulatedRate);
                return new Synth { samples = samples, rate = SimulatedRate, ms = watch.ElapsedMilliseconds };
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            var result = await tts.GenerateAsync(text, ct);
            await Cysharp.Threading.Tasks.UniTask.SwitchToMainThread();
            if (result == null || !result.IsValid) return null;
            return new Synth { samples = result.Samples, rate = result.SampleRate, ms = watch.ElapsedMilliseconds };
#else
            return null;
#endif
        }

        /// <summary>上一句播完、停顿过后播下一句；生产者结束且没有剩下的句子就读完了。</summary>
        void Update()
        {
            if (State == SpeechState.Idle) return;
            if (NarrationPlayback.State == NarrationState.Playing)
            {
                Stop(ReasonNarration);
                return;
            }
            if (Source.isPlaying) return;
            float now = Time.unscaledTime;
            if (current != null)
            {
                ReleaseCurrent();
                nextPlayAt = now + sentenceGap;
            }
            if (now < nextPlayAt) return;
            if (ready.Count > 0)
            {
                var next = ready.Dequeue();
                current = next.clip;
                SegmentIndex = next.index;
                SessionEngine = next.engine;
                Source.clip = current;
                Source.volume = TourSettings.NarrationVolume;
                Source.Play();
                PlayedLog.Add(segments[next.index].speech);
                if (!firstSoundLogged)
                {
                    firstSoundLogged = true;
                    Debug.Log("[QATTS] 第一句出声：等待 " + Mathf.RoundToInt((Time.realtimeSinceStartup - startedAt) * 1000f) + " ms");
                }
                if (State != SpeechState.Speaking) SetState(SpeechState.Speaking);
                else RaiseChanged();
                return;
            }
            if (!producing) Finish();
        }

        void Finish()
        {
            NextSession();
            ReleaseCurrent();
            SegmentIndex = -1;
            CompletedCount++;
            LastStopReason = ReasonFinished;
            Debug.Log("[QATTS] 读完（" + segments.Count + " 句，用时 " + (Time.realtimeSinceStartup - startedAt).ToString("0.0") + " s）");
            SetState(SpeechState.Idle);
        }

        void ReleaseCurrent()
        {
            if (current == null) return;
            if (Source != null && Source.clip == current) Source.clip = null;
            Destroy(current);
            current = null;
            LiveClips--;
        }

        void ClearQueue()
        {
            while (ready.Count > 0)
            {
                var item = ready.Dequeue();
                if (item.clip == null) continue;
                Destroy(item.clip);
                LiveClips--;
            }
        }

        void SetState(SpeechState state)
        {
            State = state;
            if (state == SpeechState.Speaking) speakingNow = this;
            else if (speakingNow == this) speakingNow = null;
            RaiseChanged();
        }

        void RaiseChanged()
        {
            var handler = Changed;
            if (handler == null) return;
            try { handler(this); }
            catch (Exception e) { Debug.LogException(e); }
        }

        // ------------------------------------------------------------ 生命周期

        void Awake()
        {
            Source = GetComponent<AudioSource>();
            Source.playOnAwake = false;
            Source.loop = false;
            Source.spatialBlend = 0f;
            Source.volume = TourSettings.NarrationVolume;
        }

        void OnEnable()
        {
            QAPanelController.StateChanged += OnQaStateChanged;
            TourSettings.Changed += OnSettingsChanged;
            if (voiceInput != null) voiceInput.Changed += OnVoiceChanged;
            if (Source != null) Source.volume = TourSettings.NarrationVolume;
        }

        void OnDisable()
        {
            QAPanelController.StateChanged -= OnQaStateChanged;
            TourSettings.Changed -= OnSettingsChanged;
            if (voiceInput != null) voiceInput.Changed -= OnVoiceChanged;
            Stop(ReasonPanelClosed);
        }

        void OnDestroy()
        {
            ClearQueue();
            ReleaseCurrent();
            if (speakingNow == this) speakingNow = null;
        }

        void OnApplicationPause(bool paused)
        {
            if (paused) Stop(ReasonPaused);
        }

        void OnQaStateChanged(QAPanelController source)
        {
            if (controller == null || source != controller) return;
            if (source.State == QAPanelController.QaState.Answered) Speak(DisplayText(source.LastAnswer));
            else Stop(ReasonNewQuestion);
        }

        void OnSettingsChanged()
        {
            if (Source != null) Source.volume = TourSettings.NarrationVolume;
        }

        void OnVoiceChanged(QALocalVoiceInput source)
        {
            if (source.Busy) Stop(ReasonVoiceInput);
        }

        // ------------------------------------------------------------ 切句和整理（纯函数，回归检查直接调用）

        const string SentenceEnds = "。！？；!?;";
        const string Closers = "」』）)\"'”’》】";
        const string SoftBreaks = "，,、：:";
        const string Pauses = "，,、：:";
        // 这个模型跳过（读不出、也不停顿）的符号：换成停顿。
        const string PauseMarks = "；;—–…（()）【】[]-~～/\\|";
        // 不读也不停顿的符号：去掉。
        const string Dropped = "「」『』《》〈〉“”‘’\"'`*#>_";

        static readonly Regex ListNumber = new Regex(@"^\s*(\d{1,3})(?:[.．)）]\s+|、\s*)");
        static readonly Regex Bullet = new Regex(@"^\s*[-*•·+]\s+");
        // 区间后面跟着「年」时两头都补「年」：规则文件只把「1929年」读成「一九二九年」，单独的「1929」读成「一千九百二十九」（2026-10-14 头显实测）。
        // 千分位逗号（「10,700」会读成「十七百」）和时刻（「8:30」会读成「八三十」）：2026-10-14 整体审查后在 PC 上转写核实。
        static readonly Regex ThousandsSeparator = new Regex(@"(?<=\d)[,，](?=\d{3}(?!\d))");
        static readonly Regex ClockTime = new Regex(@"(?<!\d)([01]?\d|2[0-3])[:：]([0-5]\d)(?!\d)");
        static readonly Regex YearRangeWithNian = new Regex(@"(\d{4})年?\s*[-~～—–]+\s*(\d{2,4})(?=\s*年)");
        static readonly Regex YearRange = new Regex(@"(\d{4})\s*[-~～—–]+\s*(\d{2,4})");
        static readonly Regex Percent = new Regex(@"(\d+(?:\.\d+)?)\s*[%％]");
        static readonly Regex PauseRun = new Regex(@"[，,、：:](?:\s*[，,、：:])+");
        static readonly Regex PauseBeforeEnd = new Regex(@"[，,、：:]\s*([。！？!?.])");
        static readonly Regex LeadingPause = new Regex(@"^[\s，,、：:]+");
        static readonly Regex Spaces = new Regex(@"\s+");

        /// <summary>
        /// 切句：按 。！？；!?; 和换行切（句末标点后面紧跟的引号、括号归前一句）；超过 MaxSentenceChars 字的句子在逗号类标点后切
        /// （当前段 ≥ MaxSentenceChars / 2 字且剩余 ≥ MinPieceChars 字时）；仍超过 HardCutChars 字的按 HardCutChars 硬切。
        /// 每句的起点是它第一个非空白字符的下标；整理后读不出的句子跳过。
        /// </summary>
        public static List<Segment> SpeechSegments(string text)
        {
            var result = new List<Segment>();
            if (string.IsNullOrEmpty(text)) return result;
            int start = 0, i = 0, n = text.Length;
            while (i < n)
            {
                char c = text[i];
                if (c == '\n' || c == '\r')
                {
                    AddSentence(text, start, i, result);
                    start = ++i;
                    continue;
                }
                if (SentenceEnds.IndexOf(c) >= 0)
                {
                    int j = i + 1;
                    while (j < n && (SentenceEnds.IndexOf(text[j]) >= 0 || Closers.IndexOf(text[j]) >= 0)) j++;
                    AddSentence(text, start, j, result);
                    start = i = j;
                    continue;
                }
                i++;
            }
            AddSentence(text, start, n, result);
            return result;
        }

        static void AddSentence(string text, int start, int end, List<Segment> result)
        {
            Trim(text, ref start, ref end);
            if (start >= end) return;
            if (end - start <= MaxSentenceChars)
            {
                AddPiece(text, start, end, result);
                return;
            }
            int pieceStart = start;
            for (int i = start; i < end; i++)
            {
                if (SoftBreaks.IndexOf(text[i]) < 0) continue;
                if (i > start && i + 1 < end && char.IsDigit(text[i - 1]) && char.IsDigit(text[i + 1])) continue; // 不切在数字中间（10,700、22:00）
                int cut = i + 1;
                if (cut - pieceStart >= MaxSentenceChars / 2 && end - cut >= MinPieceChars)
                {
                    AddLong(text, pieceStart, cut, result);
                    pieceStart = cut;
                }
            }
            AddLong(text, pieceStart, end, result);
        }

        /// <summary>超过 HardCutChars 的按 HardCutChars 硬切，切点不落在两个数字、两个拉丁字母之间，也不切开代理对。</summary>
        static void AddLong(string text, int start, int end, List<Segment> result)
        {
            while (end - start > HardCutChars)
            {
                int cut = start + HardCutChars;
                while (cut > start + 1 && Joined(text[cut - 1], text[cut])) cut--;
                if (cut <= start + 1) cut = start + HardCutChars;
                AddPiece(text, start, cut, result);
                start = cut;
            }
            AddPiece(text, start, end, result);
        }

        static bool Joined(char a, char b)
        {
            return (char.IsDigit(a) && char.IsDigit(b)) || (IsLatin(a) && IsLatin(b)) || char.IsHighSurrogate(a);
        }

        static bool IsLatin(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
        }

        static void AddPiece(string text, int start, int end, List<Segment> result)
        {
            Trim(text, ref start, ref end);
            if (start >= end) return;
            string speech = SpeakableText(text.Substring(start, end - start));
            if (speech.Length == 0) return;
            result.Add(new Segment { start = start, length = end - start, speech = speech });
        }

        static void Trim(string text, ref int start, ref int end)
        {
            while (start < end && char.IsWhiteSpace(text[start])) start++;
            while (end > start && char.IsWhiteSpace(text[end - 1])) end--;
        }

        /// <summary>
        /// 把一句整理成模型读得出的样子（依据 2026-10-12 对 baker 模型的实测：它跳过 ；——…（）「」《》-~% 和英文）：
        /// 行首的列表序号「1.」→「1，」、去掉列表符号；年份区间「1929-1937年」→「1929年至1937年」（后面没有「年」时「1929至1937」）；「50%」→「百分之50」；
        /// 分号、破折号、省略号、括号等换成停顿，引号书名号去掉；合并连续停顿，句尾的停顿换成句号。
        /// 没有汉字也没有数字（这个模型读不出来）时返回空串。
        /// </summary>
        public static string SpeakableText(string sentence)
        {
            if (string.IsNullOrEmpty(sentence)) return "";
            string s = ListNumber.Replace(sentence, "$1，");
            s = Bullet.Replace(s, "");
            s = ThousandsSeparator.Replace(s, "");
            s = YearRangeWithNian.Replace(s, "$1年至$2");
            s = YearRange.Replace(s, "$1至$2");
            s = Percent.Replace(s, "百分之$1");
            s = ClockTime.Replace(s, m => int.Parse(m.Groups[1].Value) + "点" + (m.Groups[2].Value == "00" ? "" : m.Groups[2].Value + "分"));
            var sb = new StringBuilder(s.Length);
            foreach (char c in s)
            {
                if (PauseMarks.IndexOf(c) >= 0) sb.Append('，');
                else if (Dropped.IndexOf(c) < 0) sb.Append(c);
            }
            s = Spaces.Replace(sb.ToString(), " ");
            s = PauseRun.Replace(s, m => m.Value.Substring(0, 1));
            s = PauseBeforeEnd.Replace(s, "$1");
            s = LeadingPause.Replace(s, "").Trim();
            int end = s.Length;
            while (end > 0 && (Pauses.IndexOf(s[end - 1]) >= 0 || char.IsWhiteSpace(s[end - 1]))) end--;
            if (end < s.Length) s = end > 0 ? s.Substring(0, end) + "。" : "";
            return HasSpeakable(s) ? s : "";
        }

        static bool HasSpeakable(string s)
        {
            foreach (char c in s)
                if (char.IsDigit(c) || (c >= '一' && c <= '鿿') || (c >= '㐀' && c <= '䶿')) return true;
            return false;
        }
    }
}
