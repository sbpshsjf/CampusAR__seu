using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 叮东对话问答（2026-10-25，设计 §5）：叮东从地标旁走到画面中间（或走回）时的插值，纯函数。
    /// 位置用视角表示（方位角、仰角、距离、看起来的高度，单位度 / 米），与 AvatarPresenter 的站位写法相同。
    /// </summary>
    public static class ChatWalk
    {
        public struct Pose
        {
            public float azimuth, elevation, distance, height;
        }

        /// <summary>smoothstep，t 夹到 0～1：起步和停下都是慢的。</summary>
        public static float Ease(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        public static Pose Lerp(Pose a, Pose b, float t)
        {
            float k = Ease(t);
            return new Pose
            {
                azimuth = Mathf.Lerp(a.azimuth, b.azimuth, k),
                elevation = Mathf.Lerp(a.elevation, b.elevation, k),
                distance = Mathf.Lerp(a.distance, b.distance, k),
                height = Mathf.Lerp(a.height, b.height, k),
            };
        }

        /// <summary>走路时身体相对「面向游客」再转的角度（度）：前 20% 转向前进方向（±75°），最后 20% 转回来；dirSign 为前进方向（+1 往右）。</summary>
        public static float FacingYaw(float t, float dirSign)
        {
            float into = Smooth(0f, 0.2f, t), back = 1f - Smooth(0.8f, 1f, t);
            return 75f * Mathf.Sign(dirSign == 0f ? 1f : dirSign) * into * back;
        }

        static float Smooth(float from, float to, float t)
        {
            return Ease((t - from) / (to - from));
        }
    }
}
