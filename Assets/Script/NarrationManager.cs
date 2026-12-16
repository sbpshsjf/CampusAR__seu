using System.Collections;
using System.Collections.Generic;
using UnityEngine;
public class NarrationManager : MonoBehaviour
{
    public static NarrationManager Instance { get; private set; }
    [Header("Audio Output")]
    public AudioSource audioSource;

    [Header("Current Narration")]
    public AudioClip currentClip;
    [TextArea] public string currentText;
    public string currentLandmarkName;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        if (audioSource == null)
            audioSource = GetComponent<AudioSource>();
    }

public void SetNarration(string landmarkName, AudioClip clip, string text, bool autoPlay = false)
    {
        currentLandmarkName = landmarkName;
        currentClip = clip;
        currentText = text;

        if (audioSource != null && clip != null)
            audioSource.clip = clip;

        GuideQuizFeedback.PulseByName("Location_Intro", "PlayMediaPanel");
        Debug.Log($"[Narration] Set => {landmarkName}, clip={(clip ? clip.name : "null")}");
        Raise("set"); // A/C 实验：换了讲解（换音频会让正在播的停下）

        if (autoPlay) Play();
    }

public void Play()
    {
        if (audioSource == null || audioSource.clip == null)
        {
            Debug.LogWarning("[Narration] Play failed: AudioSource or clip is null.");
            Raise("play_failed"); // A/C 实验
            return;
        }

        if (audioSource.isPlaying)
        {
            Debug.Log("[Narration] Already playing, ignore Play()");
            return;
        }

        bool fresh = audioSource.time <= 0.05f; // A/C 实验：从头开始，而不是接着暂停处
        audioSource.Play();
        GuideQuizFeedback.PulseByName("Location_Intro", "PlayMediaPanel");
        GuideAvatarController.OnNarrationStarted();
        if (fresh) PlaybackSerial++; // A/C 实验
        Raise("play");
    }

public void Restart()
    {
        if (audioSource == null || audioSource.clip == null)
            return;

        audioSource.Stop();
        audioSource.time = 0f;
        audioSource.Play();
        GuideQuizFeedback.PulseByName("Location_Intro", "PlayMediaPanel");
        GuideAvatarController.OnNarrationStarted();
        PlaybackSerial++; // A/C 实验
        Raise("restart");
    }


    public void Pause() { audioSource?.Pause(); Raise("pause"); } // A/C 实验：多发一个事件，行为不变
    public void Resume() { audioSource?.UnPause(); Raise("resume"); } // A/C 实验：同上

    public void Stop()
    {
        if (audioSource == null) return;
        audioSource.Stop();
        audioSource.time = 0f;
        Raise("stop"); // A/C 实验
    }

    // ---------------- A/C 实验（2026-10-16）新增：播放序号和带原因的事件。原有方法的行为和时序不变，只在执行处多发一个事件 ----------------

    /// <summary>换讲解、开始、暂停、继续、停止时触发：(管理器, 种类, 原因)。种类：set / play / restart / pause / resume / stop / play_failed。订阅方的异常只记日志。</summary>
    public static event System.Action<NarrationManager, string, string> Transition;

    /// <summary>从头开始播放的次数：Play() 从开头播、Restart() 时加一；接着暂停处播放的不加。</summary>
    public int PlaybackSerial { get; private set; }

    private string pendingReason;

    public void Play(string reason) { pendingReason = reason; Play(); pendingReason = null; }
    public void Pause(string reason) { pendingReason = reason; Pause(); pendingReason = null; }
    public void Resume(string reason) { pendingReason = reason; Resume(); pendingReason = null; }
    public void Stop(string reason) { pendingReason = reason; Stop(); pendingReason = null; }
    public void Restart(string reason) { pendingReason = reason; Restart(); pendingReason = null; }

    private void Raise(string kind)
    {
        string reason = pendingReason ?? "";
        pendingReason = null;
        var handler = Transition;
        if (handler == null) return;
        try { handler(this, kind, reason); }
        catch (System.Exception e) { Debug.LogException(e); }
    }
}
