using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// D2 追加（2026-10-10，用户确认）：问答面板的「语音输入」。在头显本地把语音转成文字（sherpa-onnx 离线识别 +
    /// 中文 Paraformer 小模型，不联网、不需要 PICO 平台授权），不弹 PICO 键盘；点输入框仍是 PICO 键盘手动输入。
    ///
    /// 点「语音输入」开始录音（按钮变「结束说话」），点「结束说话」停止并识别，识别出的文字填进输入框，
    /// 用户确认后再点「发送」（走原来的 QAPanelController.SendQuestion，和手打的问题一样）。
    /// - 最长 maxSeconds 秒自动结束并识别；太短、太小声或没识别出字时提示"没听清"，不动输入框；
    /// - 问答面板关闭、应用进后台时停止录音并丢弃；
    /// - 识别模型第一次打开问答面板时后台加载（约 2 s）；没加载完也可以先录，结束时等它加载好再识别；
    /// - 录音时插件把 Android 音频切到通话模式，结束时切回普通模式（androidReturnToNormalOnStop），以免影响讲解声音；
    /// - 识别结果里字体显示不了的字去掉（免得显示成 □）。
    /// 编辑器里没有识别库：用 Simulation 模拟麦克风和识别结果（回归检查、在编辑器里试用）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class QALocalVoiceInput : MonoBehaviour
    {
        public enum VoiceState { Idle, Starting, Listening, Recognizing, Recognized, NoSpeech, PermissionDenied, Failed }

        public TMP_InputField questionInput;
        [Tooltip("最长录音秒数，到时自动结束并识别")]
        public float maxSeconds = 20f;
        [Tooltip("短于这个秒数按\"没听清\"处理")]
        public float minSeconds = 0.5f;
        [Tooltip("整段录音的峰值低于这个值按\"没听清\"处理（0～1）")]
        public float minPeak = 0.03f;

        /// <summary>编辑器和回归检查用的模拟：不开麦克风、不加载识别库。头显上为 null。</summary>
        public sealed class SimulatedInput
        {
            /// <summary>"识别"出的文字；空串表示没识别出字。</summary>
            public string text = "大礼堂是什么时候建的";
            /// <summary>模拟录音的音量峰值（0～1）。</summary>
            public float peak = 0.5f;
            public bool permissionDenied;
            public bool engineFails;
        }

        public static SimulatedInput Simulation = Application.isEditor ? new SimulatedInput() : null;

        public const int SampleRate = 16000;

        public VoiceState State { get; private set; }
        /// <summary>最近一次识别出、填进输入框的文字。</summary>
        public string LastText { get; private set; } = "";
        /// <summary>出错时给用户看的说明。</summary>
        public string FailureMessage { get; private set; } = "";
        /// <summary>当前音量（0～1，已平滑），驱动「正在听」的圆点。</summary>
        public float Level { get; private set; }
        public float LastSeconds { get; private set; }
        public float LastPeak { get; private set; }
        public long LastRecognizeMs { get; private set; }
        /// <summary>开始录音的次数（回归检查用）。</summary>
        public int StartCount { get; private set; }

        /// <summary>正在打开麦克风、录音或识别：这时「发送」和输入框暂时不可点。</summary>
        public bool Busy { get { return State == VoiceState.Starting || State == VoiceState.Listening || State == VoiceState.Recognizing; } }
        /// <summary>「语音输入 / 结束说话」按钮能不能点（打开麦克风和识别的那一小会儿不能点）。</summary>
        public bool CanClick { get { return State != VoiceState.Starting && State != VoiceState.Recognizing; } }
        /// <summary>问答卡片要显示语音的状态（不是空闲）。</summary>
        public bool ShowsCard { get { return State != VoiceState.Idle; } }
        /// <summary>已经录了几秒（录音中实时变化）。</summary>
        public float ListenSeconds { get { return State == VoiceState.Listening ? Time.unscaledTime - listenStart : LastSeconds; } }

        public event Action<QALocalVoiceInput> Changed;

        int session;
        float listenStart;
        float peak;
        float simulatedPhase;
        readonly List<float> samples = new List<float>();

        // ------------------------------------------------------------ 识别模型（全应用共用一份）

        enum EngineState { NotStarted, Loading, Ready, Failed }

        static EngineState engine;
        static string engineError = "";

        public static bool EngineReady { get { return Simulation != null ? !Simulation.engineFails : engine == EngineState.Ready; } }
        public static bool EngineFailed { get { return Simulation != null ? Simulation.engineFails : engine == EngineState.Failed; } }
        public static string EngineError { get { return Simulation != null ? (Simulation.engineFails ? "模拟：加载失败" : "") : engineError; } }
        /// <summary>回答朗读（2026-10-12）：识别模型正在加载。合成模型等它结束再初始化（插件解包没有加锁）。模拟时为 false。</summary>
        public static bool EngineLoading { get { return Simulation == null && engine == EngineState.Loading; } }
        /// <summary>回答朗读（2026-10-14，用户确认）：有实例正在打开麦克风或录音（AudioFeedback 据此把背景音乐降到 2%）。</summary>
        public static bool AnyListening
        {
            get { return listeningNow != null && listeningNow.isActiveAndEnabled && (listeningNow.State == VoiceState.Starting || listeningNow.State == VoiceState.Listening); }
        }

        static QALocalVoiceInput listeningNow;

#if UNITY_ANDROID && !UNITY_EDITOR
        static PonyuDev.SherpaOnnx.Asr.Offline.AsrService asr;
        PonyuDev.SherpaOnnx.Common.Audio.MicrophoneSource mic;
        int micRate = SampleRate;
#endif

        /// <summary>开始在后台加载识别模型（整个应用只加载一次；打开问答面板时调用）。</summary>
        public static void Preload()
        {
            if (Simulation != null || engine != EngineState.NotStarted) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            LoadEngine();
#else
            engine = EngineState.Failed;
            engineError = "当前平台没有离线识别库";
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static async void LoadEngine()
        {
            engine = EngineState.Loading;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var service = new PonyuDev.SherpaOnnx.Asr.Offline.AsrService();
                await service.InitializeAsync();
                if (!service.IsReady) throw new InvalidOperationException("识别器没有就绪");
                asr = service;
                engine = EngineState.Ready;
                Debug.Log("[QAVoice] 离线识别模型加载完成，用时 " + watch.ElapsedMilliseconds + " ms（" + (service.ActiveProfile != null ? service.ActiveProfile.profileName : "?") + "）");
            }
            catch (Exception e)
            {
                engine = EngineState.Failed;
                engineError = e.GetType().Name;
                Debug.LogWarning("[QAVoice] 离线识别模型加载失败：" + e);
            }
        }
#endif

        // ------------------------------------------------------------ 按钮

        /// <summary>「语音输入 / 结束说话」按钮。</summary>
        public void OnVoiceButtonClicked()
        {
            if (State == VoiceState.Listening) Finish();
            else if (CanClick) Begin();
        }

        /// <summary>停止录音并丢弃（问答面板关闭、应用进后台）；识别中的结果也丢弃。</summary>
        public void Cancel()
        {
            bool busy = Busy;
            session++;
            StopMicrophone();
            samples.Clear();
            Level = 0f;
            if (busy) Debug.Log("[QAVoice] 语音输入已取消（" + State + "）");
            SetState(VoiceState.Idle);
        }

        /// <summary>提问状态变了（点了「发送」等）：语音的提示卡片让位；正在录音时不打断。</summary>
        public void Dismiss()
        {
            if (!Busy) SetState(VoiceState.Idle);
        }

        // ------------------------------------------------------------ 录音

        async void Begin()
        {
            Preload();
            int id = ++session;
            StartCount++;
            samples.Clear();
            peak = 0f;
            Level = 0f;
            FailureMessage = "";
            SetState(VoiceState.Starting);

            bool started;
            if (Simulation != null)
            {
                await Task.Yield(); // 模拟打开麦克风的那一小会儿
                started = !Simulation.permissionDenied;
            }
            else started = await StartMicrophone(id);
            if (id != session) return; // 期间被取消

            if (!started)
            {
                bool denied = Simulation != null ? Simulation.permissionDenied : !MicrophoneGranted();
                FailureMessage = denied ? "" : "麦克风没有启动";
                Debug.LogWarning("[QAVoice] " + (denied ? "没有麦克风权限" : "麦克风没有启动"));
                SetState(denied ? VoiceState.PermissionDenied : VoiceState.Failed);
                return;
            }
            listenStart = Time.unscaledTime;
            Debug.Log("[QAVoice] 开始录音（最长 " + maxSeconds + " 秒）");
            SetState(VoiceState.Listening);
        }

        static bool MicrophoneGranted()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Microphone);
#else
            return true;
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        async Task<bool> StartMicrophone(int id)
        {
            var settings = new PonyuDev.SherpaOnnx.Common.Audio.Config.MicrophoneSettingsData();
            settings.sampleRate = SampleRate;
            settings.clipLengthSec = Mathf.CeilToInt(maxSeconds) + 5; // 循环缓冲比最长录音长，按到达顺序累积，不会绕回覆盖
            settings.androidReturnToNormalOnStop = true;
            var source = new PonyuDev.SherpaOnnx.Common.Audio.MicrophoneSource(settings);
            bool ok = false;
            try { ok = await source.StartRecordingAsync(); }
            catch (Exception e) { Debug.LogWarning("[QAVoice] 打开麦克风出错：" + e); }
            if (!ok || id != session)
            {
                source.Dispose();
                return false;
            }
            mic = source;
            micRate = source.SampleRate;
            source.SamplesAvailable += OnSamples;
            return true;
        }
#else
        Task<bool> StartMicrophone(int id)
        {
            return Task.FromResult(false);
        }
#endif

        void StopMicrophone()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (mic == null) return;
            mic.SamplesAvailable -= OnSamples;
            mic.Dispose(); // 停止录音，并把音频切回普通模式
            mic = null;
#endif
        }

        void OnSamples(float[] batch)
        {
            if (State != VoiceState.Listening || batch == null || batch.Length == 0) return;
            int room = Mathf.CeilToInt(maxSeconds * SampleRate) - samples.Count;
            if (room > 0) samples.AddRange(room >= batch.Length ? batch : SubArray(batch, room));
            float sum = 0f, batchPeak = 0f;
            for (int i = 0; i < batch.Length; i++)
            {
                float a = Mathf.Abs(batch[i]);
                sum += batch[i] * batch[i];
                if (a > batchPeak) batchPeak = a;
            }
            peak = Mathf.Max(peak, batchPeak);
            float rms = Mathf.Sqrt(sum / batch.Length);
            Level = Mathf.Max(Mathf.Clamp01(rms * 8f), Level * 0.8f);
        }

        static float[] SubArray(float[] source, int count)
        {
            var result = new float[count];
            Array.Copy(source, result, count);
            return result;
        }

        void Update()
        {
            if (State != VoiceState.Listening) return;
            if (Simulation != null)
            {
                // 模拟麦克风：按真实时间送正弦波，音量按 Simulation.peak
                int count = Mathf.Clamp(Mathf.RoundToInt(Time.unscaledDeltaTime * SampleRate), 1, SampleRate);
                var batch = new float[count];
                for (int i = 0; i < count; i++)
                {
                    simulatedPhase = (simulatedPhase + 2f * Mathf.PI * 220f / SampleRate) % (2f * Mathf.PI);
                    batch[i] = Simulation.peak * Mathf.Sin(simulatedPhase);
                }
                OnSamples(batch);
            }
            else Level *= 0.95f;
            if (ListenSeconds >= maxSeconds)
            {
                Debug.Log("[QAVoice] 已录满 " + maxSeconds + " 秒，自动结束");
                Finish();
            }
        }

        // ------------------------------------------------------------ 识别

        async void Finish()
        {
            if (State != VoiceState.Listening) return;
            int id = session;
            LastSeconds = Time.unscaledTime - listenStart;
            StopMicrophone();
            var data = samples.ToArray();
            samples.Clear();
            LastPeak = peak;
            Level = 0f;
            int rate = SampleRate;
#if UNITY_ANDROID && !UNITY_EDITOR
            rate = micRate;
#endif
            if (LastSeconds < minSeconds || LastPeak < minPeak || data.Length == 0)
            {
                Debug.Log("[QAVoice] 没听清：录音 " + LastSeconds.ToString("0.0") + " 秒，峰值 " + LastPeak.ToString("0.000"));
                SetState(VoiceState.NoSpeech);
                return;
            }
            SetState(VoiceState.Recognizing);

            string text;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try { text = await Recognize(data, rate); }
            catch (Exception e)
            {
                if (id != session) return;
                Debug.LogWarning("[QAVoice] 识别出错：" + e);
                FailureMessage = "识别没有成功（" + e.GetType().Name + "）";
                SetState(VoiceState.Failed);
                return;
            }
            if (id != session) return; // 识别期间面板被关掉
            LastRecognizeMs = watch.ElapsedMilliseconds;
            text = Clean(text, questionInput != null && questionInput.textComponent != null ? questionInput.textComponent.font : null);
            Debug.Log("[QAVoice] 结束说话：录音 " + LastSeconds.ToString("0.0") + " 秒，峰值 " + LastPeak.ToString("0.000") + "，识别 " + LastRecognizeMs + " ms：「" + text + "」");
            if (text.Length == 0)
            {
                SetState(VoiceState.NoSpeech);
                return;
            }
            LastText = text;
            if (questionInput != null) questionInput.text = text;
            SetState(VoiceState.Recognized);
        }

        async Task<string> Recognize(float[] data, int rate)
        {
            if (Simulation != null)
            {
                await Task.Yield(); // 模拟识别用掉的时间
                if (Simulation.engineFails) throw new InvalidOperationException("模拟：识别模型加载失败");
                return Simulation.text;
            }
#if UNITY_ANDROID && !UNITY_EDITOR
            Preload();
            while (engine == EngineState.Loading) await Task.Yield();
            if (engine != EngineState.Ready) throw new InvalidOperationException("识别模型没有加载：" + engineError);
            var result = await asr.RecognizeAsync(data, rate);
            return result != null && result.IsValid ? result.Text : "";
#else
            throw new InvalidOperationException("当前平台没有离线识别库");
#endif
        }

        /// <summary>整理识别结果：去掉首尾空白、合并连续空白，去掉字体（含后备字体）里没有的字。</summary>
        public static string Clean(string text, TMP_FontAsset font)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(text.Length);
            bool space = false;
            foreach (char c in text.Trim())
            {
                if (char.IsWhiteSpace(c))
                {
                    space = true;
                    continue;
                }
                if (char.IsSurrogate(c) || char.IsControl(c)) continue;
                if (font != null && !font.HasCharacter(c, true)) continue;
                if (space && sb.Length > 0) sb.Append(' ');
                space = false;
                sb.Append(c);
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------ 生命周期

        void SetState(VoiceState state)
        {
            State = state;
            if (state == VoiceState.Starting || state == VoiceState.Listening) listeningNow = this;
            else if (listeningNow == this) listeningNow = null;
            if (Changed != null) Changed(this);
        }

        void OnDisable()
        {
            if (State != VoiceState.Idle) Cancel();
        }

        void OnApplicationPause(bool paused)
        {
            // 打开麦克风时系统弹权限框也可能让应用暂停，那时不取消
            if (paused && (State == VoiceState.Listening || State == VoiceState.Recognizing)) Cancel();
        }
    }
}
