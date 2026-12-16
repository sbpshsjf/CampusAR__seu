using System;
using Unity.XR.PXR;
using UnityEngine;

namespace SRTP.Tour.Recognition
{
    /// <summary>
    /// RGB 相机的针孔模型（相机原图分辨率下的像素焦距与主点）和相机相对头部的位姿（Unity 坐标：x 右、y 上、z 前）。
    /// 先读 PXR_CameraImage 的内外参；读不到用头显实测值（2026-09-28 诊断日志 item3，左 RGB 相机，2048×1536）。
    /// </summary>
    public sealed class CameraModel
    {
        public float Fx, Fy, Cx, Cy;
        public int Width, Height;
        public Vector3 Offset;
        public Quaternion Rotation;
        public string Source;

        public const int FallbackWidth = 2048, FallbackHeight = 1536;
        public const float FallbackFx = 1302.441f, FallbackFy = 1302.505f, FallbackCx = 1023.5f, FallbackCy = 767.5f;
        public static readonly Vector3 FallbackOffset = new Vector3(-0.0325f, -0.0019f, 0.0686f);

        public static CameraModel Fallback()
        {
            return new CameraModel
            {
                Fx = FallbackFx, Fy = FallbackFy, Cx = FallbackCx, Cy = FallbackCy,
                Width = FallbackWidth, Height = FallbackHeight,
                Offset = FallbackOffset, Rotation = Quaternion.identity, Source = "fallback",
            };
        }

        public static CameraModel Load(XrCameraIdPICO id)
        {
            try
            {
                PxrResult ri = PXR_CameraImage.GetCameraIntrinsics(id, out XrCameraIntrinsics intrinsics);
                PxrResult re = PXR_CameraImage.GetCameraExtrinsics(id, out XrCameraExtrinsics extrinsics);
                if (ri == PxrResult.SUCCESS && re == PxrResult.SUCCESS && intrinsics.focalLength.X > 0f && intrinsics.focalLength.Y > 0f)
                {
                    var p = extrinsics.pose.Position;
                    var o = extrinsics.pose.Orientation;
                    return FromPxr(intrinsics.focalLength.X, intrinsics.focalLength.Y, intrinsics.principalPoint.X, intrinsics.principalPoint.Y,
                        new Vector3(p.X, p.Y, p.Z), new Quaternion(o.X, o.Y, o.Z, o.W), FallbackWidth, FallbackHeight);
                }
                Debug.LogWarning("[Recognition] camera calibration unavailable (intrinsics=" + ri + " extrinsics=" + re + "), using measured fallback");
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[Recognition] camera calibration failed, using measured fallback: " + ex.Message);
            }
            return Fallback();
        }

        /// <summary>
        /// PXR 外参：位置是 OpenXR 头部坐标（x 右、y 上、z 后），旋转把 OpenCV 相机坐标（x 右、y 下、z 前）转到该头部坐标
        /// （实测约为绕 x 轴 180°）。换成 Unity 头部坐标里 Unity 相机坐标（x 右、y 上、z 前）的位姿：R = Sz·R_pxr·Sy。
        /// </summary>
        public static CameraModel FromPxr(float fx, float fy, float cx, float cy, Vector3 xrPosition, Quaternion xrRotation, int width, int height)
        {
            var sz = Matrix4x4.Scale(new Vector3(1f, 1f, -1f));
            var sy = Matrix4x4.Scale(new Vector3(1f, -1f, 1f));
            var m = sz * Matrix4x4.Rotate(xrRotation) * sy;
            var rotation = Quaternion.LookRotation(m.GetColumn(2), m.GetColumn(1));
            return new CameraModel
            {
                Fx = fx, Fy = fy, Cx = cx, Cy = cy, Width = width, Height = height,
                Offset = new Vector3(xrPosition.x, xrPosition.y, -xrPosition.z), Rotation = rotation, Source = "pxr",
            };
        }

        /// <summary>相机原图像素（左上原点）在 distance 米深处（相机 z）对应的头部坐标点。</summary>
        public Vector3 PixelToHead(Vector2 pixel, float distance)
        {
            var ray = new Vector3((pixel.x - Cx) / Fx, -(pixel.y - Cy) / Fy, 1f);
            return Offset + Rotation * (ray * distance);
        }

        public override string ToString()
        {
            return string.Format("source={0} {1}x{2} fx={3:0.###} fy={4:0.###} cx={5:0.###} cy={6:0.###} offset=({7:0.####},{8:0.####},{9:0.####}) rotation=({10:0.####},{11:0.####},{12:0.####},{13:0.####})",
                Source, Width, Height, Fx, Fy, Cx, Cy, Offset.x, Offset.y, Offset.z, Rotation.x, Rotation.y, Rotation.z, Rotation.w);
        }
    }
}
