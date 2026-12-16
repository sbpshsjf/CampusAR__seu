using UnityEngine;

namespace SRTP.Tour.Recognition
{
    /// <summary>
    /// 描边的距离估计与坐标换算（方案 §6.3、§3）。坐标系：
    /// - 头部坐标：抓拍那一帧的头部（Unity 约定 x 右、y 上、z 前）；
    /// - 世界：XR 跟踪空间（HeadPose 读到的位姿所在的空间）；
    /// - 画面：Camera.main 不随头动（停在原点、视图由运行时头锁定），所以世界点按「当前头部的相对位置」挂到 Camera.main 上，
    ///   与 PicoRuntimeBridge 手柄射线的 ToCameraSpace 同一公式：camera · inverse(head) · world。
    /// </summary>
    public static class OutlineProjection
    {
        public const float MinDistance = 2f, MaxDistance = 60f;

        /// <summary>Z = 实际宽度 × fx ÷ 相机原图像素宽，夹在 2–60 m；forced > 0 时直接用它。</summary>
        public static float EstimateDistance(float realWidthM, float sourcePixelWidth, float fx, float forced)
        {
            if (forced > 0f) return forced;
            if (!(sourcePixelWidth > 0f)) return MaxDistance;
            return Mathf.Clamp(realWidthM * fx / sourcePixelWidth, MinDistance, MaxDistance);
        }

        public static Vector3 SourcePixelToHead(Vector2 px, CameraModel cam, float distance)
        {
            return cam.PixelToHead(px, distance);
        }

        public static Vector3 HeadToWorld(Vector3 p, Vector3 headPos, Quaternion headRot)
        {
            return headPos + headRot * p;
        }

        public static Vector3 WorldToCameraSpace(Vector3 w, Vector3 headNowPos, Quaternion headNowRot, Transform mainCamera)
        {
            return mainCamera.TransformPoint(Quaternion.Inverse(headNowRot) * (w - headNowPos));
        }
    }
}
