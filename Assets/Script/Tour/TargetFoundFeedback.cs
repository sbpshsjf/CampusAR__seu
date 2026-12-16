using System;
using System.Collections.Generic;
using SRTP.Tour.UI;
using UnityEngine;
using UnityEngine.XR;
using Vuforia;

namespace SRTP.Tour
{
    /// <summary>
    /// 识别成功反馈（任务 6）：目标从"看不见"变成 TRACKED 时，各播放一次特效、提示音，并让两个手柄同时轻震。
    ///
    /// - 同一个地标（按 locationId，例如 door8 和 Door2 都是四牌楼大门）在 cooldownSeconds（10 s）内不重复播放；
    ///   任务 D1（2026-10-10）起只挡"连续两次都是这个地标"：中间识别过别的地标再回来，照常播放
    ///   （真机上快速切换 A → B → A 时，回到 A 没有特效和提示音，用户以为没识别到）；
    /// - 任务 D1：TourTargetFocus 让仍在识别的目标接管另一个地标时，也按同样的规则播放（PlayForTakeover）；
    /// - EXTENDED_TRACKED → TRACKED 不算"首次进入"：内容一直显示着，用户没有感觉到"重新识别"；
    /// - 目标丢失（NO_POSE）时停掉还没播完的特效。
    ///
    /// 挂在每个启用的 ImageTarget 上，只订阅 ObserverBehaviour.OnTargetStatusChanged，
    /// 不改 DefaultObserverEventHandler，也不参与导览逻辑。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TargetFoundFeedback : MonoBehaviour
    {
        public UITheme theme;
        [Tooltip("目标下停用的特效子物体")]
        public TargetFoundEffect effect;
        [Tooltip("同一个地标在这段时间内不重复播放（秒）")]
        public float cooldownSeconds = 10f;
        [Range(0f, 1f)] public float hapticAmplitude = 0.3f;
        public float hapticDuration = 0.06f;

        // 计数只用于编辑器回归和排查，不参与逻辑。
        public static int PlayCount { get; private set; }
        public static int SuppressedCount { get; private set; }
        public static int SoundCount { get; private set; }
        public static int HapticSentCount { get; private set; }
        public static int HapticSkippedCount { get; private set; }

        /// <summary>每次真正播放反馈之后触发（被冷却挡掉的不触发）。</summary>
        public static event Action<TargetFoundFeedback> Played;

        static readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
        static string lastPlayedKey; // 任务 D1：最近一次真正播放的地标

        ObserverBehaviour observer;
        Status previous = Status.NO_POSE;
        string landmarkKey;
        string landmarkName;

        /// <summary>冷却按这个键计算：地标的 locationId；取不到时用目标名。</summary>
        public string LandmarkKey { get { return landmarkKey; } }

        public string TargetName { get { return observer != null ? observer.TargetName : name; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            PlayCount = SuppressedCount = SoundCount = HapticSentCount = HapticSkippedCount = 0;
            Played = null;
            lastPlayed.Clear();
            lastPlayedKey = null;
        }

        /// <summary>清空所有地标的冷却记录（编辑器回归用；以后"重新开始游览"也可以调用）。</summary>
        public static void ResetCooldowns()
        {
            lastPlayed.Clear();
            lastPlayedKey = null;
        }

        /// <summary>这个地标上一次播放反馈到现在的秒数；没有播放过时返回 -1。</summary>
        public static float SecondsSinceLastPlay(string key)
        {
            float last;
            return key != null && lastPlayed.TryGetValue(key, out last) ? Time.realtimeSinceStartup - last : -1f;
        }

        void Awake()
        {
            observer = GetComponent<ObserverBehaviour>();
            // 与 VuforiaTargetNarrationBinder 取数据的顺序相同：手动赋值 > 自身 > 子物体。
            var binder = GetComponent<VuforiaTargetNarrationBinder>();
            var data = binder != null && binder.data != null ? binder.data : GetComponent<LandmarkNarration>();
            if (data == null) data = GetComponentInChildren<LandmarkNarration>(true);
            landmarkKey = data != null && !string.IsNullOrEmpty(data.locationId) ? data.locationId : TargetName;
            landmarkName = data != null && !string.IsNullOrEmpty(data.landmarkName) ? data.landmarkName : landmarkKey;
            if (effect != null && effect.gameObject.activeSelf) effect.gameObject.SetActive(false);
        }

        void OnEnable()
        {
            if (observer != null) observer.OnTargetStatusChanged += OnTargetStatusChanged;
        }

        void OnDisable()
        {
            if (observer != null) observer.OnTargetStatusChanged -= OnTargetStatusChanged;
        }

        void OnTargetStatusChanged(ObserverBehaviour behaviour, TargetStatus status)
        {
            var now = status.Status;
            bool wasVisible = previous == Status.TRACKED || previous == Status.EXTENDED_TRACKED || previous == Status.LIMITED;
            previous = now;

            if (now == Status.NO_POSE)
            {
                if (effect != null) effect.Stop();
                return;
            }
            if (now != Status.TRACKED || wasVisible) return;
            TryPlay();
        }

        /// <summary>
        /// 任务 D1：TourTargetFocus 让本目标接管另一个地标时调用（目标一直在识别中，状态事件不会再来一次）。
        /// 与首次识别相同的冷却规则；返回是否真的播放了。
        /// </summary>
        public bool PlayForTakeover()
        {
            return isActiveAndEnabled && TryPlay();
        }

        bool TryPlay()
        {
            float since = SecondsSinceLastPlay(landmarkKey);
            if (since >= 0f && since < cooldownSeconds && lastPlayedKey == landmarkKey)
            {
                SuppressedCount++;
                Debug.Log("[TargetFoundFeedback] " + TargetName + "（" + landmarkName + "）" + since.ToString("0.0") + " s 前刚播放过，" + cooldownSeconds.ToString("0") + " s 内不重复");
                return false;
            }
            lastPlayed[landmarkKey] = Time.realtimeSinceStartup;
            lastPlayedKey = landmarkKey;
            PlayCount++;

            var image = observer as ImageTargetBehaviour;
            if (effect != null) effect.Play(image != null ? image.GetSize() : Vector2.one);
            if (theme != null && AudioFeedback.Play(TourSound.TargetFound)) SoundCount++; // 任务 12：统一由 AudioFeedback 播放
            int sent = Haptic(XRNode.LeftHand) + Haptic(XRNode.RightHand);
            Debug.Log("[TargetFoundFeedback] " + TargetName + "（" + landmarkName + "）识别成功：特效 " + (effect != null ? "是" : "无")
                + "，提示音 " + (theme != null && theme.targetFoundClip != null ? theme.targetFoundClip.name : "无") + "，震动 " + sent + "/2 个手柄");
            var handler = Played;
            if (handler != null) handler(this);
            return true;
        }

        /// <summary>震动一只手柄；成功返回 1。编辑器里没有手柄时安全跳过并记一行日志。</summary>
        int Haptic(XRNode node)
        {
            var device = InputDevices.GetDeviceAtXRNode(node);
            if (device.isValid && device.SendHapticImpulse(0, hapticAmplitude, hapticDuration))
            {
                HapticSentCount++;
                return 1;
            }
            HapticSkippedCount++;
            Debug.Log("[TargetFoundFeedback] 没有可震动的设备，跳过：node=" + node + " valid=" + device.isValid);
            return 0;
        }
    }
}
