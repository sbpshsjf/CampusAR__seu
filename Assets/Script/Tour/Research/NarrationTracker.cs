using System;
using UnityEngine;

namespace SRTP.Tour.Research
{
    /// <summary>
    /// 固定语音的播放跟踪（A/C 实验，2026-10-16）：给每次从头开始的播放分配 playbackId，区分开始、暂停、继续、自然结束、停止和失败。
    /// 依据 NarrationManager.Transition 事件（带原因）；声源在没有任何事件的情况下停下时，看停下前最后一帧的播放位置：
    /// 离片尾不到 EndToleranceSeconds 算自然结束，否则算失败（例如声道被系统回收、有代码绕过 NarrationManager 直接停了声源）。
    /// 只有真正播完才是合法事件「固定语音自然结束」的来源；暂停后继续再播完，仍是同一个 playbackId 的自然结束。
    /// MP3/Vorbis 片尾的精度要在真机上再核对一次（计划任务 14）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class NarrationTracker : MonoBehaviour
    {
        public const string StateIdle = "idle", StatePlaying = "playing", StatePaused = "paused";
        public const float EndToleranceSeconds = 0.5f;

        public static NarrationTracker Instance { get; private set; }

        public int PlaybackId { get; private set; }
        public string State { get; private set; } = StateIdle;
        /// <summary>暂停的原因（qa_panel、voice_input、app_paused…）；没在暂停时为空。</summary>
        public string PausedBy { get; private set; } = "";
        /// <summary>停下前最后看到的播放位置（秒）。</summary>
        public float LastTime { get; private set; }

        public event Action<int> Started;
        public event Action<int, string> Paused;
        public event Action<int, string> Resumed;
        public event Action<int> NaturalEnd;
        public event Action<int, string> Stopped;
        public event Action<int, string> Failed;

        int lastEventFrame = -1;

        void Awake()
        {
            if (Instance != null && Instance != this) Debug.LogWarning("[Research] 场景里有多个 NarrationTracker，使用最后一个。");
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnEnable()
        {
            NarrationManager.Transition += OnTransition;
        }

        void OnDisable()
        {
            NarrationManager.Transition -= OnTransition;
        }

        // ------------------------------------------------------------ 控制

        /// <summary>从头播放当前地点的讲解，返回 playbackId；没有讲解音频时记一次失败、返回 0。</summary>
        public int PlayFromStart(string reason)
        {
            var manager = NarrationManager.Instance;
            if (manager == null || manager.audioSource == null || manager.currentClip == null)
            {
                RaiseFailed(0, "no_clip");
                return 0;
            }
            manager.Restart(reason);
            return State == StatePlaying ? PlaybackId : 0;
        }

        /// <summary>只在播放中生效：暂停并记下原因。</summary>
        public bool PauseFor(string reason)
        {
            var manager = NarrationManager.Instance;
            if (State != StatePlaying || manager == null) return false;
            manager.Pause(reason);
            return State == StatePaused;
        }

        /// <summary>只在暂停中生效：从暂停处继续。</summary>
        public bool ResumeFrom(string reason)
        {
            var manager = NarrationManager.Instance;
            if (State != StatePaused || manager == null) return false;
            manager.Resume(reason);
            if (manager.audioSource != null && !manager.audioSource.isPlaying) manager.Play(reason); // 暂停的声道被系统回收后 UnPause 不起作用
            return State == StatePlaying;
        }

        public void Stop(string reason)
        {
            var manager = NarrationManager.Instance;
            if (manager == null) return;
            if (State == StateIdle)
            {
                manager.Stop(reason); // 没在跟踪的播放也停掉（不会发停止事件）
                return;
            }
            manager.Stop(reason);
        }

        // ------------------------------------------------------------ 事件

        void OnTransition(NarrationManager manager, string kind, string reason)
        {
            lastEventFrame = Time.frameCount;
            switch (kind)
            {
                case "play":
                case "restart":
                    bool fresh = manager.PlaybackSerial != PlaybackId || State == StateIdle || kind == "restart";
                    if (!fresh && State == StatePaused)
                    {
                        SetPlaying();
                        ResearchLog.Write("narration_resume", "playbackId", PlaybackId.ToString(), "reason", reason);
                        RaiseResumed(reason);
                        break;
                    }
                    if (State != StateIdle) EndPlayback("narration_stop", "replaced");
                    PlaybackId = manager.PlaybackSerial;
                    SetPlaying();
                    LastTime = 0f;
                    ResearchLog.Write("narration_start", "playbackId", PlaybackId.ToString(), "clip", manager.currentClip != null ? manager.currentClip.name : "",
                        "lengthMs", manager.currentClip != null ? Mathf.RoundToInt(manager.currentClip.length * 1000f).ToString() : "0", "reason", reason);
                    if (Started != null) Safe(() => Started(PlaybackId));
                    break;
                case "resume":
                    if (State != StatePaused) break;
                    SetPlaying();
                    ResearchLog.Write("narration_resume", "playbackId", PlaybackId.ToString(), "reason", reason);
                    RaiseResumed(reason);
                    break;
                case "pause":
                    if (State != StatePlaying) break;
                    State = StatePaused;
                    PausedBy = reason ?? "";
                    ResearchLog.Write("narration_pause", "playbackId", PlaybackId.ToString(), "reason", PausedBy, "atMs", Mathf.RoundToInt(LastTime * 1000f).ToString());
                    if (Paused != null) Safe(() => Paused(PlaybackId, PausedBy));
                    break;
                case "stop":
                    if (State == StateIdle) break;
                    EndPlayback("narration_stop", string.IsNullOrEmpty(reason) ? "stop" : reason);
                    break;
                case "set":
                    if (State == StateIdle) break;
                    EndPlayback("narration_stop", "narration_replaced");
                    break;
                case "play_failed":
                    RaiseFailed(0, "play_failed");
                    break;
            }
        }

        void SetPlaying()
        {
            State = StatePlaying;
            PausedBy = "";
        }

        void EndPlayback(string logType, string reason)
        {
            int id = PlaybackId;
            State = StateIdle;
            PausedBy = "";
            ResearchLog.Write(logType, "playbackId", id.ToString(), "reason", reason, "atMs", Mathf.RoundToInt(LastTime * 1000f).ToString());
            if (Stopped != null) Safe(() => Stopped(id, reason));
        }

        void RaiseResumed(string reason)
        {
            if (Resumed != null) Safe(() => Resumed(PlaybackId, reason));
        }

        void RaiseFailed(int id, string reason)
        {
            ResearchLog.Write("narration_fail", "playbackId", id.ToString(), "reason", reason);
            if (Failed != null) Safe(() => Failed(id, reason));
        }

        void Update()
        {
            if (State != StatePlaying) return;
            var manager = NarrationManager.Instance;
            var source = manager != null ? manager.audioSource : null;
            if (source == null) return;
            if (source.isPlaying)
            {
                LastTime = source.time;
                return;
            }
            if (lastEventFrame == Time.frameCount) return; // 本帧有事件，已经处理过
            int id = PlaybackId;
            var clip = source.clip;
            State = StateIdle;
            if (clip != null && LastTime >= clip.length - EndToleranceSeconds)
            {
                ResearchLog.Write("narration_natural_end", "playbackId", id.ToString(), "lengthMs", Mathf.RoundToInt(clip.length * 1000f).ToString(),
                    "lastTimeMs", Mathf.RoundToInt(LastTime * 1000f).ToString());
                Debug.Log("[NarrationTracker] 讲解自然结束（playback " + id + "，片长 " + clip.length.ToString("0.00") + " s，最后位置 " + LastTime.ToString("0.00") + " s）");
                if (NaturalEnd != null) Safe(() => NaturalEnd(id));
            }
            else
            {
                Debug.Log("[NarrationTracker] 讲解没有经过 NarrationManager 就停了（playback " + id + "，位置 " + LastTime.ToString("0.00") + " s），记为失败");
                RaiseFailed(id, "stopped_without_event");
            }
        }

        static void Safe(Action action)
        {
            try { action(); }
            catch (Exception e) { Debug.LogException(e); }
        }
    }
}
