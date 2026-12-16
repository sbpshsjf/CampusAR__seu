using UnityEngine;
using UnityEngine.XR;

namespace SRTP.Tour.Recognition
{
    /// <summary>头显在 XR 跟踪空间里的位姿（与 PicoRuntimeBridge 手柄射线用的是同一来源：CenterEye，取不到用 Head）。</summary>
    public static class HeadPose
    {
        public static bool TryGet(out Vector3 position, out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            var head = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
            if (head.isValid &&
                head.TryGetFeatureValue(CommonUsages.centerEyePosition, out position) &&
                head.TryGetFeatureValue(CommonUsages.centerEyeRotation, out rotation))
                return true;
            head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            position = Vector3.zero;
            rotation = Quaternion.identity;
            return head.isValid &&
                   head.TryGetFeatureValue(CommonUsages.devicePosition, out position) &&
                   head.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation);
        }
    }
}
