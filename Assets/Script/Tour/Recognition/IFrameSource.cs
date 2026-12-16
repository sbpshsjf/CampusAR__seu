using System;
using System.Threading;

namespace SRTP.Tour.Recognition
{
    /// <summary>识别用的取帧来源。RequestFrame 的回调在主线程；回归检查换成照片（PhotoFrameSource）。</summary>
    public interface IFrameSource
    {
        bool Available { get; }
        void RequestFrame(Action<FrameSnapshot> onFrame);
        /// <summary>相机长时间不出帧时（RecognitionRules.ShouldRestartCamera）丢掉当前相机、下次要帧时重新打开。</summary>
        void Restart();
    }

    /// <summary>
    /// 头显相机：受保护桥接的只取帧模式（PicoRuntimeBridge.EnsureRecognitionCapture，第一次用到时启动）。
    /// 2048×1536 的原帧在后台线程缩成 640 的快照，再经 post 回到主线程。编辑器里没有相机，Available 一直为 false。
    /// Restart（2026-10-31）：销毁桥接对象（OnDestroy → StopCapture 关掉相机、注销暂停钩子），下次 Available 时由
    /// EnsureRecognitionCapture 新建一个，相当于重开软件时的相机启动；用来救回待机 / 后台后一直不出帧、或启动检查失败停掉的相机。
    /// </summary>
    public sealed class BridgeFrameSource : IFrameSource
    {
        readonly Action<Action> post;
        PicoVuforiaRgbaBridge bridge;
        /// <summary>Restart 销毁的旧桥接：Destroy 在帧末才生效，这之前 EnsureRecognitionCapture 还会返回它，不能再用。</summary>
        PicoVuforiaRgbaBridge retired;

        public BridgeFrameSource(Action<Action> postToMainThread)
        {
            post = postToMainThread;
        }

        public bool Available
        {
            get
            {
                if (bridge == null)
                {
                    var current = PicoRuntimeBridge.EnsureRecognitionCapture();
                    if (current != null && ReferenceEquals(current, retired)) return false;
                    bridge = current;
                }
                return bridge != null && bridge.CaptureRunning;
            }
        }

        /// <summary>桥接对象当前是否在取帧（日志用；不会新建桥接）。</summary>
        public bool CaptureRunning { get { return bridge != null && bridge.CaptureRunning; } }

        public void Restart()
        {
            var old = bridge;
            bridge = null;
            if (old == null) return;
            retired = old;
            UnityEngine.Object.Destroy(old.gameObject);
        }

        public void RequestFrame(Action<FrameSnapshot> onFrame)
        {
            if (!Available) return;
            bridge.RequestFrame(frame => ThreadPool.QueueUserWorkItem(_ =>
            {
                FrameSnapshot snapshot = null;
                try { snapshot = FrameSnapshot.From(frame, 640); }
                catch (Exception ex) { UnityEngine.Debug.LogError("[Recognition] snapshot failed: " + ex); }
                if (snapshot != null) post(() => onFrame(snapshot));
            }));
        }
    }
}
