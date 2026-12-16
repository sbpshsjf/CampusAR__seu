using UnityEngine;

namespace SRTP.Tour.Recognition
{
    /// <summary>
    /// 相机的一帧（PicoVuforiaRgbaBridge.RequestFrame 复制出来的）。
    /// Rgba 是紧凑的 Width×Height×4；PICO 的缓冲区自下而上存放（BottomUp=true，第 0 行是画面最下面一行）。
    /// ReceivedAt 是 ResearchClock.Now；头部位姿是收到帧那一帧读到的。
    /// </summary>
    public struct CameraFrame
    {
        public byte[] Rgba;
        public int Width, Height;
        public bool BottomUp;
        public long CaptureTimeNs;
        public double ReceivedAt;
        public Vector3 HeadPosition;
        public Quaternion HeadRotation;
    }
}
