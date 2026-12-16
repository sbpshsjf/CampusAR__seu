using System;
using System.Collections.Generic;
using System.Globalization;
using SRTP.Tour.UI;
using UnityEngine;
using UnityEngine.XR;

namespace SRTP.Tour.Research
{
    /// <summary>
    /// 用户活动和设备状态记录（A/B/C 实验，2026-10-17 晚，三组相同；普通导览不记）。只记匿名的汇总量，不存摄像头画面、录音和逐帧轨迹：
    /// - 面板：panel_open（面板）/ panel_close（面板、关闭原因、停留毫秒）；
    /// - 按钮：ui_click（按钮名）；
    /// - 语音输入：voice_input_result（结果 recognized / no_speech / failed / permission_denied / cancelled、录音秒数、音量峰值、识别耗时、文字长度）；
    /// - 头部活动：每 0.2 s 取一次头显位姿（XR 跟踪空间），按水平速度和偏航角速度分成 走动（≥ 0.35 m/s）/ 转头张望（≥ 25°/s）/ 静止，
    ///   离开地点时写本次访问的 activity_summary（scope=visit），结束参观时写整个会话的（scope=session）：各状态秒数、跟踪丢失秒数、
    ///   水平移动距离、累计转头角度、点击数、扳机按下次数、打开过的面板、语音输入次数；C 组卡片出现时 SupportController 带上当时的头部状态；
    /// - 设备：device_status（开始、每 60 s、结束）：电量、是否充电、电池温度、这段时间的平均帧率、最低 5 s 窗口帧率、超过 50 ms 的卡顿帧数。
    /// 挂在场景根物体 TourResearch 上（ApplyResearchUI 加）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ActivityLogger : MonoBehaviour
    {
        public const string StateMoving = "moving", StateLooking = "looking", StateStill = "still", StateUnknown = "unknown";
        public const float SampleInterval = 0.2f;
        public const float MovingSpeed = 0.35f;      // m/s：正常步行约 1～1.4 m/s，站着时头部晃动约 0.05～0.1 m/s
        public const float LookingYawRate = 25f;     // °/s：原地转头张望
        public const float RecentSeconds = 2f;       // HeadState：最近 2 s 的平均
        public const float JumpMeters = 2f;          // 一个样本里移动超过 2 m 当作重新定位，不计距离
        public const float DeviceInterval = 60f;
        public const float HitchSeconds = 0.05f;

        public static ActivityLogger Instance { get; private set; }

        /// <summary>回归检查：false 时 Update 不读头显位姿（样本由检查调用 Sample 喂）。ResearchTestKit.ResetAll 复原为 true。</summary>
        public static bool AutoSample = true;

        /// <summary>最近 2 s 的头部状态（moving / looking / still；没有跟踪数据时 unknown）。</summary>
        public string HeadState { get; private set; } = StateUnknown;
        public float HeadSpeed { get; private set; }
        public float HeadYawRate { get; private set; }

        sealed class Bucket
        {
            public string PlaceId = "";
            public float Moving, Looking, Still, Untracked, Path, Yaw;
            public int Clicks, Triggers, VoiceInputs;
            public readonly List<string> Panels = new List<string>();
        }

        struct Recent { public float Dt, Distance, Yaw; }

        Bucket session, visit;
        readonly Queue<Recent> recent = new Queue<Recent>();
        bool havePrevious;
        Vector3 previousPosition;
        float previousYaw;
        float sampleTimer;
        readonly Dictionary<string, double> openedAt = new Dictionary<string, double>();
        QALocalVoiceInput voice;
        bool voiceWasBusy;
        bool leftWasPressed, rightWasPressed;
        // 设备状态窗口
        float windowSeconds, windowFiveSeconds, minFiveFps = float.PositiveInfinity, nextDevice;
        int windowFrames, fiveFrames, hitches;
        bool paused;

        static bool Logging { get { return ResearchSession.Logging; } }

        void Awake()
        {
            if (Instance != null && Instance != this) Debug.LogWarning("[Research] 有多个 ActivityLogger，使用最后一个。");
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnEnable()
        {
            PanelManager.PanelOpened += OnPanelOpened;
            PanelManager.PanelClosed += OnPanelClosed;
            UIFeedback.Clicked += OnClicked;
            ResearchSession.Started += OnSessionStarted;
            ResearchSession.Ending += OnSessionEnding;
            if (voice == null) voice = FindObjectOfType<QALocalVoiceInput>(true);
            if (voice != null)
            {
                voice.Changed += OnVoiceChanged;
                voiceWasBusy = voice.Busy;
            }
        }

        void Start()
        {
            if (RegionController.Instance != null)
            {
                RegionController.Instance.Activated += OnActivated;
                RegionController.Instance.Leaving += OnLeaving;
            }
        }

        void OnDisable()
        {
            PanelManager.PanelOpened -= OnPanelOpened;
            PanelManager.PanelClosed -= OnPanelClosed;
            UIFeedback.Clicked -= OnClicked;
            ResearchSession.Started -= OnSessionStarted;
            ResearchSession.Ending -= OnSessionEnding;
            if (voice != null) voice.Changed -= OnVoiceChanged;
            if (RegionController.Instance != null)
            {
                RegionController.Instance.Activated -= OnActivated;
                RegionController.Instance.Leaving -= OnLeaving;
            }
        }

        // ------------------------------------------------------------ 会话、地点

        void OnSessionStarted(ResearchSession s)
        {
            session = new Bucket();
            visit = null;
            openedAt.Clear();
            ResetHead();
            ResetDeviceWindow();
            WriteDeviceStatus("start");
        }

        void OnActivated(string placeId, int visitId, bool revisit)
        {
            if (session == null) return;
            visit = new Bucket { PlaceId = placeId ?? "" };
        }

        void OnLeaving(string placeId, string reason)
        {
            FlushVisit();
        }

        void OnSessionEnding(ResearchSession s)
        {
            if (session == null) return;
            FlushVisit();
            Write("activity_summary", session, "session");
            WriteDeviceStatus("end");
            session = null;
        }

        void FlushVisit()
        {
            if (visit == null) return;
            Write("activity_summary", visit, "visit");
            visit = null;
        }

        void Write(string type, Bucket b, string scope)
        {
            ResearchLog.Write(type, "scope", scope, "placeOf", b.PlaceId,
                "movingSec", F1(b.Moving), "lookingSec", F1(b.Looking), "stillSec", F1(b.Still), "untrackedSec", F1(b.Untracked),
                "pathM", F1(b.Path), "yawDeg", Mathf.RoundToInt(b.Yaw).ToString(CultureInfo.InvariantCulture),
                "clicks", b.Clicks.ToString(), "triggers", b.Triggers.ToString(), "voiceInputs", b.VoiceInputs.ToString(),
                "panels", string.Join("|", b.Panels.ToArray()));
        }

        static string F1(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }
        static string F2(float v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

        IEnumerable<Bucket> Buckets()
        {
            if (session != null) yield return session;
            if (visit != null) yield return visit;
        }

        // ------------------------------------------------------------ 面板、按钮、语音

        void OnPanelOpened(string id)
        {
            if (!Logging) return;
            openedAt[id ?? ""] = ResearchClock.Now;
            foreach (var b in Buckets()) if (!b.Panels.Contains(id)) b.Panels.Add(id);
            ResearchLog.Write("panel_open", "panel", id ?? "");
        }

        void OnPanelClosed(string id, string reason)
        {
            if (!Logging) return;
            double at;
            string ms = openedAt.TryGetValue(id ?? "", out at) ? ((long)Math.Round((ResearchClock.Now - at) * 1000.0)).ToString(CultureInfo.InvariantCulture) : "";
            openedAt.Remove(id ?? "");
            ResearchLog.Write("panel_close", "panel", id ?? "", "reason", reason ?? "", "durationMs", ms);
        }

        void OnClicked(string button)
        {
            if (!Logging) return;
            foreach (var b in Buckets()) b.Clicks++;
            ResearchLog.Write("ui_click", "button", button ?? "");
        }

        void OnVoiceChanged(QALocalVoiceInput source)
        {
            bool busy = source.Busy;
            if (voiceWasBusy && !busy && Logging)
            {
                string outcome;
                switch (source.State)
                {
                    case QALocalVoiceInput.VoiceState.Recognized: outcome = "recognized"; break;
                    case QALocalVoiceInput.VoiceState.NoSpeech: outcome = "no_speech"; break;
                    case QALocalVoiceInput.VoiceState.PermissionDenied: outcome = "permission_denied"; break;
                    case QALocalVoiceInput.VoiceState.Failed: outcome = "failed"; break;
                    default: outcome = "cancelled"; break;
                }
                foreach (var b in Buckets()) b.VoiceInputs++;
                ResearchLog.Write("voice_input_result", "outcome", outcome, "seconds", F1(source.LastSeconds), "peak", F2(source.LastPeak),
                    "recognizeMs", source.LastRecognizeMs.ToString(CultureInfo.InvariantCulture),
                    "textLen", outcome == "recognized" ? (source.LastText ?? "").Length.ToString() : "0");
            }
            voiceWasBusy = busy;
        }

        // ------------------------------------------------------------ 头部活动

        void ResetHead()
        {
            recent.Clear();
            havePrevious = false;
            HeadState = StateUnknown;
            HeadSpeed = 0f;
            HeadYawRate = 0f;
        }

        /// <summary>一个头部样本（Update 每 0.2 s 用头显位姿调用；回归检查直接喂合成样本）。tracked=false 表示这段时间没有跟踪数据。</summary>
        public void Sample(float dt, bool tracked, Vector3 position, Quaternion rotation)
        {
            if (dt <= 0f) return;
            if (!tracked)
            {
                foreach (var b in Buckets()) b.Untracked += dt;
                havePrevious = false;
                return;
            }
            float yaw = rotation.eulerAngles.y;
            if (!havePrevious)
            {
                havePrevious = true;
                previousPosition = position;
                previousYaw = yaw;
                return;
            }
            var delta = position - previousPosition;
            float distance = new Vector2(delta.x, delta.z).magnitude;
            if (distance > JumpMeters) distance = 0f; // 重新定位
            float turn = Mathf.Abs(Mathf.DeltaAngle(previousYaw, yaw));
            previousPosition = position;
            previousYaw = yaw;

            string state = distance / dt >= MovingSpeed ? StateMoving : turn / dt >= LookingYawRate ? StateLooking : StateStill;
            foreach (var b in Buckets())
            {
                if (state == StateMoving) b.Moving += dt;
                else if (state == StateLooking) b.Looking += dt;
                else b.Still += dt;
                b.Path += distance;
                b.Yaw += turn;
            }
            recent.Enqueue(new Recent { Dt = dt, Distance = distance, Yaw = turn });
            float span = 0f, dist = 0f, yawSum = 0f;
            foreach (var r in recent) { span += r.Dt; dist += r.Distance; yawSum += r.Yaw; }
            while (recent.Count > 1 && span - recent.Peek().Dt >= RecentSeconds - 1e-4f)
            {
                var old = recent.Dequeue();
                span -= old.Dt; dist -= old.Distance; yawSum -= old.Yaw;
            }
            HeadSpeed = span > 0f ? dist / span : 0f;
            HeadYawRate = span > 0f ? yawSum / span : 0f;
            HeadState = HeadSpeed >= MovingSpeed ? StateMoving : HeadYawRate >= LookingYawRate ? StateLooking : StateStill;
        }

        /// <summary>卡片显示时附带的字段（SupportController 写 invitation_shown 时用）。</summary>
        public string[] HeadFields()
        {
            return new[] { "headState", HeadState, "headSpeed", F2(HeadSpeed), "headYawRate", Mathf.RoundToInt(HeadYawRate).ToString(CultureInfo.InvariantCulture) };
        }

        static bool TryGetHeadPose(out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            var head = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
            if (head.isValid && head.TryGetFeatureValue(CommonUsages.centerEyePosition, out position) && head.TryGetFeatureValue(CommonUsages.centerEyeRotation, out rotation))
                return true;
            head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            return head.isValid && head.TryGetFeatureValue(CommonUsages.devicePosition, out position) && head.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation);
        }

        static bool TriggerPressed(XRNode node)
        {
            var device = InputDevices.GetDeviceAtXRNode(node);
            if (!device.isValid) return false;
            bool button;
            if (device.TryGetFeatureValue(CommonUsages.triggerButton, out button) && button) return true;
            float axis;
            return device.TryGetFeatureValue(CommonUsages.trigger, out axis) && axis > 0.6f;
        }

        // ------------------------------------------------------------ 设备状态

        void ResetDeviceWindow()
        {
            windowSeconds = 0f;
            windowFrames = 0;
            windowFiveSeconds = 0f;
            fiveFrames = 0;
            minFiveFps = float.PositiveInfinity;
            hitches = 0;
            nextDevice = Time.unscaledTime + DeviceInterval;
        }

        /// <summary>写一行 device_status（reason：start / interval / end），然后重新开始统计窗口。</summary>
        public void WriteDeviceStatus(string reason)
        {
            if (!Logging) return;
            float level = SystemInfo.batteryLevel;
            string temperature = "";
#if UNITY_ANDROID && !UNITY_EDITOR
            temperature = PerfStats.ReadAndroidBatteryTemperature();
            if (temperature == "n/a") temperature = "";
#endif
            float fps = windowSeconds > 0f ? windowFrames / windowSeconds : 0f;
            ResearchLog.Write("device_status", "reason", reason ?? "",
                "battery", level < 0f ? "" : Mathf.RoundToInt(level * 100f).ToString(CultureInfo.InvariantCulture),
                "charging", SystemInfo.batteryStatus == BatteryStatus.Charging ? "true" : "false",
                "tempC", temperature,
                "fps", F1(fps),
                "minFps5s", float.IsPositiveInfinity(minFiveFps) ? "" : F1(minFiveFps),
                "hitches", hitches.ToString(CultureInfo.InvariantCulture),
                "windowSec", F1(windowSeconds));
            ResetDeviceWindow();
        }

        void OnApplicationPause(bool pause)
        {
            paused = pause;
            if (pause) havePrevious = false; // 回来后从新位置开始算，不把摘头显期间的移动算进去
        }

        void Update()
        {
            if (session == null || !Logging) return;
            float dt = Time.unscaledDeltaTime;
            if (!paused && dt > 0f && dt < 1f)
            {
                windowSeconds += dt;
                windowFrames++;
                windowFiveSeconds += dt;
                fiveFrames++;
                if (dt > HitchSeconds) hitches++;
                if (windowFiveSeconds >= 5f)
                {
                    minFiveFps = Mathf.Min(minFiveFps, fiveFrames / windowFiveSeconds);
                    windowFiveSeconds = 0f;
                    fiveFrames = 0;
                }
            }
            if (Time.unscaledTime >= nextDevice) WriteDeviceStatus("interval");

            bool left = TriggerPressed(XRNode.LeftHand), right = TriggerPressed(XRNode.RightHand);
            if ((left && !leftWasPressed) || (right && !rightWasPressed))
                foreach (var b in Buckets()) b.Triggers++;
            leftWasPressed = left;
            rightWasPressed = right;

            if (!AutoSample || paused) return;
            sampleTimer += dt;
            if (sampleTimer < SampleInterval) return;
            float step = Mathf.Min(sampleTimer, 1f);
            sampleTimer = 0f;
            Vector3 position;
            Quaternion rotation;
            bool tracked = TryGetHeadPose(out position, out rotation);
            Sample(step, tracked, position, rotation);
        }
    }
}
