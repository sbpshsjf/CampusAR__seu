using SRTP.Tour.UI;
using UnityEngine;
using UnityEngine.Video;

namespace SRTP.Tour
{
    /// <summary>导览里的 8 种音效（任务 12 统一管理）。Back 是关闭、返回类按钮的点击声。</summary>
    public enum TourSound
    {
        Hover,
        Click,
        Back,
        PanelOpen,
        TargetFound,
        Correct,
        Wrong,
        Stamp,
    }

    /// <summary>音量分组：讲解（含视频）、音效、背景音乐。</summary>
    public enum TourAudioGroup
    {
        Narration,
        Effects,
        Music,
    }

    /// <summary>
    /// 统一的声音管理（任务 12）。全部是 2D 声音（spatialBlend = 0）：界面锁在头前，空间音频的方位会是错的（路线第 2.5 节）。
    ///
    /// - 音效：所有界面音效都从这里的一个 2D AudioSource 播放。音效和基础音量在主题文件里（TourUITheme），
    ///   实际音量 = 基础音量 × 设置里的「音效音量」；
    /// - 讲解：只设置 NarrationManager.audioSource 的音量（= 设置里的「讲解音量」），播放控制仍然走 NarrationManager；
    ///   视频（VideoPlayer）的声音也跟着「讲解音量」走（用户 2026-10-07 确认）；
    /// - 背景音乐：循环播放，默认 musicVolume（20%）；讲解或视频在播放时 duckSeconds 内降到 duckedMusicVolume（5%），
    ///   回答朗读（QAAnswerSpeech）和语音输入录音（QALocalVoiceInput）时降到 speechMusicVolume（2%，用户 2026-10-14 确认：5% 听着不够小，
    ///   录音时音乐还会被麦克风收进去）；停下、暂停或播完后恢复；设置里关掉时淡出并暂停。
    /// 设置改动立即生效（订阅 TourSettings.Changed，另外每帧核对一次，被别处改掉的音量也会改回来）。
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-50)]
    public sealed class AudioFeedback : MonoBehaviour
    {
        public UITheme theme;

        [Header("背景音乐")]
        [Tooltip("循环播放的背景音乐；留空则没有背景音乐（设置面板里的开关不可点）")]
        public AudioClip musicClip;
        [Range(0f, 1f)] public float musicVolume = 0.2f;
        [Tooltip("讲解或视频播放时降到这个音量")]
        [Range(0f, 1f)] public float duckedMusicVolume = 0.05f;
        [Tooltip("回答朗读、语音输入录音时降到这个音量")]
        [Range(0f, 1f)] public float speechMusicVolume = 0.02f;
        [Tooltip("降低 / 恢复所用的时间（秒）")]
        public float duckSeconds = 0.5f;
        [Tooltip("开关背景音乐时淡入淡出的时间（秒）")]
        public float musicFadeSeconds = 1f;

        public static AudioFeedback Instance { get; private set; }

        // 计数和最近一次播放，只给编辑器回归和排查用。
        public static int PlayCount { get; private set; }
        public static AudioClip LastClip { get; private set; }
        /// <summary>最近一次音效的实际音量（基础音量 × 音效音量）。</summary>
        public static float LastVolume { get; private set; }
        public static float LastBaseVolume { get; private set; }
        static readonly int[] soundCounts = new int[8];

        AudioSource effects;
        AudioSource music;
        AudioSource loop; // 互动展品（2026-10-19）的循环声，例如喷泉水声
        float loopBaseVolume = 1f;
        VideoPlayer[] videos = new VideoPlayer[0];

        /// <summary>界面音效用的 AudioSource。</summary>
        public AudioSource EffectsSource { get { return effects; } }
        public AudioSource MusicSource { get { return music; } }
        /// <summary>有背景音乐文件。</summary>
        public bool HasMusic { get { return musicClip != null; } }
        /// <summary>讲解或视频正在播放（背景音乐应当降低）。</summary>
        public bool IsDucking { get; private set; }
        /// <summary>背景音乐此刻要去的音量（开关关闭时为 0）。</summary>
        public float MusicTarget { get; private set; }
        public float MusicCurrentVolume { get { return music != null ? music.volume : 0f; } }
        public bool MusicPlaying { get { return music != null && music.isPlaying; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
            PlayCount = 0;
            LastClip = null;
            LastVolume = LastBaseVolume = 0f;
            ExhibitDucking = false;
            for (int i = 0; i < soundCounts.Length; i++) soundCounts[i] = 0;
        }

        public static int CountOf(TourSound sound) { return soundCounts[(int)sound]; }

        void Awake()
        {
            Init();
        }

        void Init()
        {
            if (effects != null) return;
            if (Instance != null && Instance != this) Debug.LogWarning("[AudioFeedback] 场景里有多个 AudioFeedback，使用最后一个。");
            Instance = this;
            effects = CreateSource("Effects", false, 128);
            music = CreateSource("Music", true, 200); // 优先级数值大 = 声道不够时先让出
            music.clip = musicClip;
            music.volume = 0f;
            loop = CreateSource("ExhibitLoop", true, 160);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnEnable()
        {
            TourSettings.Changed += OnSettingsChanged;
        }

        void OnDisable()
        {
            TourSettings.Changed -= OnSettingsChanged;
        }

        void Start()
        {
            videos = FindObjectsOfType<VideoPlayer>(true);
            ApplyContentVolume();
            UpdateMusic(0f);
        }

        void OnSettingsChanged()
        {
            ApplyContentVolume();
            UpdateMusic(0f);
        }

        void Update()
        {
            ApplyContentVolume();
            UpdateMusic(Time.unscaledDeltaTime);
        }

        AudioSource CreateSource(string label, bool loop, int priority)
        {
            var go = new GameObject(label);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0f;
            source.spatialize = false;
            source.dopplerLevel = 0f;
            source.priority = priority;
            source.ignoreListenerPause = !loop; // 界面音效在暂停时也要响（与原来的 UIFeedback 一致）
            return source;
        }

        // ------------------------------------------------------------ 音效

        /// <summary>播放一种音效。clip 为空（主题里没配）时返回 false；音效音量为 0 时照常算作播放过（声音为 0）。</summary>
        public static bool Play(TourSound sound)
        {
            var instance = EnsureInstance();
            AudioClip clip;
            float volume;
            Resolve(instance != null ? instance.theme : null, sound, out clip, out volume);
            if (!PlayClip(clip, volume)) return false;
            soundCounts[(int)sound]++;
            return true;
        }

        /// <summary>按基础音量播放任意一段 2D 音效（属于「音效」组）。clip 为空时返回 false。</summary>
        public static bool PlayClip(AudioClip clip, float baseVolume)
        {
            if (clip == null) return false;
            var instance = EnsureInstance();
            if (instance == null || instance.effects == null) return false;
            float volume = Mathf.Clamp01(baseVolume) * TourSettings.EffectsVolume;
            instance.effects.PlayOneShot(clip, volume);
            PlayCount++;
            LastClip = clip;
            LastBaseVolume = Mathf.Clamp01(baseVolume);
            LastVolume = volume;
            return true;
        }

        // ------------------------------------------------------------ 互动展品的循环声（2026-10-19）

        /// <summary>开始循环播放一段声音（属于「音效」组，音量 = 基础音量 × 音效音量）。clip 为空时返回 false。</summary>
        public static bool PlayLoop(AudioClip clip, float baseVolume)
        {
            if (clip == null) return false;
            var instance = EnsureInstance();
            if (instance == null || instance.loop == null) return false;
            instance.loopBaseVolume = Mathf.Clamp01(baseVolume);
            instance.loop.clip = clip;
            instance.loop.volume = instance.loopBaseVolume * TourSettings.EffectsVolume;
            instance.loop.Play();
            return true;
        }

        public static void StopLoop()
        {
            var instance = Instance;
            if (instance != null && instance.loop != null) instance.loop.Stop();
        }

        /// <summary>暂停 / 继续循环声（展品暂停、App 进后台）。</summary>
        public static void PauseLoop(bool paused)
        {
            var instance = Instance;
            if (instance == null || instance.loop == null || instance.loop.clip == null) return;
            if (paused) instance.loop.Pause();
            else instance.loop.UnPause();
        }

        public static bool LoopPlaying
        {
            get { var instance = Instance; return instance != null && instance.loop != null && instance.loop.isPlaying; }
        }

        /// <summary>展台开着：背景音乐像讲解时一样压低到 duckedMusicVolume。由 ExhibitPanel 设置。</summary>
        public static bool ExhibitDucking { get; set; }

        /// <summary>主题里某种音效的音频和基础音量。</summary>
        public static void Resolve(UITheme theme, TourSound sound, out AudioClip clip, out float volume)
        {
            clip = null;
            volume = 0f;
            if (theme == null) return;
            switch (sound)
            {
                case TourSound.Hover: clip = theme.hoverClip; volume = theme.hoverVolume; break;
                case TourSound.Click: clip = theme.clickClip; volume = theme.clickVolume; break;
                case TourSound.Back: clip = theme.backClip; volume = theme.clickVolume; break;
                case TourSound.PanelOpen: clip = theme.panelOpenClip; volume = theme.panelOpenVolume; break;
                case TourSound.TargetFound: clip = theme.targetFoundClip; volume = theme.targetFoundVolume; break;
                case TourSound.Correct: clip = theme.successClip; volume = theme.successVolume; break;
                case TourSound.Wrong: clip = theme.errorClip; volume = theme.errorVolume; break;
                case TourSound.Stamp: clip = theme.stampClip; volume = theme.stampVolume; break;
            }
        }

        static AudioFeedback EnsureInstance()
        {
            if (Instance != null) return Instance;
            var found = FindObjectOfType<AudioFeedback>();
            if (found != null)
            {
                found.Init(); // 它的 Awake 可能还没执行（例如别的物体的 Awake 先调用到这里）
                return found;
            }
            if (!Application.isPlaying) return null;
            // 场景里没有放 TourAudio（例如单独测试某个界面）：临时建一个，没有主题时只能播放直接给出的音频。
            var go = new GameObject("Tour Audio (auto)");
            DontDestroyOnLoad(go);
            return go.AddComponent<AudioFeedback>();
        }

        // ------------------------------------------------------------ 讲解与视频的音量

        /// <summary>某一组当前的设置音量（0～1）。音乐组返回背景音乐此刻的目标音量。</summary>
        public float GroupVolume(TourAudioGroup group)
        {
            switch (group)
            {
                case TourAudioGroup.Narration: return TourSettings.NarrationVolume;
                case TourAudioGroup.Effects: return TourSettings.EffectsVolume;
                default: return MusicTarget;
            }
        }

        void ApplyContentVolume()
        {
            if (loop != null && loop.isPlaying && !Mathf.Approximately(loop.volume, loopBaseVolume * TourSettings.EffectsVolume))
                loop.volume = loopBaseVolume * TourSettings.EffectsVolume; // 循环声跟着「音效音量」
            float volume = TourSettings.NarrationVolume;
            var manager = NarrationManager.Instance;
            if (manager != null && manager.audioSource != null && !Mathf.Approximately(manager.audioSource.volume, volume))
                manager.audioSource.volume = volume;

            for (int i = 0; i < videos.Length; i++)
            {
                var video = videos[i];
                if (video == null) continue;
                ushort tracks = (ushort)Mathf.Max(1, (int)video.controlledAudioTrackCount);
                for (ushort t = 0; t < tracks; t++)
                {
                    if (video.audioOutputMode == VideoAudioOutputMode.Direct)
                    {
                        if (!Mathf.Approximately(video.GetDirectAudioVolume(t), volume)) video.SetDirectAudioVolume(t, volume);
                    }
                    else if (video.audioOutputMode == VideoAudioOutputMode.AudioSource)
                    {
                        var source = video.GetTargetAudioSource(t);
                        if (source != null && !Mathf.Approximately(source.volume, volume)) source.volume = volume;
                    }
                }
            }
        }

        // ------------------------------------------------------------ 背景音乐

        bool ContentPlaying()
        {
            var manager = NarrationManager.Instance;
            if (manager != null && manager.audioSource != null && manager.audioSource.isPlaying) return true;
            for (int i = 0; i < videos.Length; i++)
                if (videos[i] != null && videos[i].isPlaying && !videos[i].isPaused) return true;
            return false;
        }

        void UpdateMusic(float deltaTime)
        {
            if (music == null) return;
            if (music.clip != musicClip)
            {
                music.Stop();
                music.clip = musicClip;
                music.volume = 0f;
            }
            bool speech = QAAnswerSpeech.AnySpeaking || QALocalVoiceInput.AnyListening;
            IsDucking = speech || ContentPlaying() || ExhibitDucking;
            bool on = TourSettings.MusicOn && musicClip != null;
            MusicTarget = !on ? 0f : speech ? speechMusicVolume : IsDucking ? duckedMusicVolume : musicVolume;

            if (MusicTarget > 0f && !music.isPlaying)
            {
                music.volume = 0f;
                if (music.time > 0f) music.UnPause();
                if (!music.isPlaying) music.Play();
            }

            float current = music.volume;
            if (!Mathf.Approximately(current, MusicTarget))
            {
                // 开关：按 musicFadeSeconds 淡入淡出；讲解 / 视频：按 duckSeconds 在 20% 和 5% 之间过渡。
                bool switching = MusicTarget <= 0f || current <= 0f;
                float span = switching ? Mathf.Max(musicVolume, 0.01f) : Mathf.Max(Mathf.Abs(musicVolume - Mathf.Min(duckedMusicVolume, speechMusicVolume)), 0.01f);
                float seconds = switching ? musicFadeSeconds : duckSeconds;
                float step = seconds > 0f ? span / seconds * deltaTime : 1f;
                music.volume = Mathf.MoveTowards(current, MusicTarget, step);
            }

            if (MusicTarget <= 0f && music.isPlaying && music.volume <= 0f) music.Pause();
        }
    }
}
