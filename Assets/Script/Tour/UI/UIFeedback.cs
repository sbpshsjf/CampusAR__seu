using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 按钮反馈：悬停音效和放大、点击音效、震动发出点击的那只手柄。
    /// 挂在 Button 所在的物体上。只做反馈，不参与点击逻辑：Button.onClick 照常由 Button 自己触发。
    /// 缩放与 ImmersiveUIButton 二选一：套用主题时会把同一物体上的 ImmersiveUIButton 停用。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UIFeedback : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        /// <summary>PicoRuntimeBridge.HandRay 给左右手射线事件用的 pointerId。</summary>
        public const int LeftPointerId = 1001;
        public const int RightPointerId = 1002;
        const float MinHoverSoundInterval = 0.06f;

        public UITheme theme;
        [Tooltip("悬停放大、按下缩小。关掉后只保留音效和震动")]
        public bool scaleOnHover = true;
        [Tooltip("留空时用主题的点击音效；关闭、返回类按钮可以换成别的")]
        public AudioClip clickClipOverride;

        // 计数只用于编辑器回归和排查，不参与逻辑。
        /// <summary>A/B/C 数据采集（2026-10-17）：按钮被点击（参数是按钮物体名）。研究日志的 ui_click 用它，不影响点击逻辑。</summary>
        public static event System.Action<string> Clicked;

        public static int HoverSoundCount { get; private set; }
        public static int ClickSoundCount { get; private set; }
        public static int HapticSentCount { get; private set; }
        public static int HapticSkippedCount { get; private set; }
        public static XRNode LastHapticNode { get; private set; }

        static float lastHoverSoundTime = -1f;

        Button button;
        Vector3 baseScale = Vector3.one;
        bool hovered;
        bool pressed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            HoverSoundCount = ClickSoundCount = HapticSentCount = HapticSkippedCount = 0;
            lastHoverSoundTime = -1f;
        }

        void Awake()
        {
            button = GetComponent<Button>();
            baseScale = transform.localScale;
        }

        void OnDisable()
        {
            hovered = pressed = false;
            transform.DOKill();
            transform.localScale = baseScale;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!IsInteractable()) return;
            hovered = true;
            ScaleTo(theme != null ? theme.hoverScale : 1.05f);
            if (theme != null && Time.unscaledTime - lastHoverSoundTime >= MinHoverSoundInterval && AudioFeedback.Play(TourSound.Hover))
            {
                lastHoverSoundTime = Time.unscaledTime;
                HoverSoundCount++;
            }
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            hovered = pressed = false;
            ScaleTo(1f);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (!IsInteractable()) return;
            pressed = true;
            ScaleTo(theme != null ? theme.pressScale : 0.97f);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!pressed) return;
            pressed = false;
            ScaleTo(hovered && theme != null ? theme.hoverScale : 1f);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (!IsInteractable()) return;
            var clicked = Clicked;
            if (clicked != null)
            {
                try { clicked(gameObject.name); }
                catch (System.Exception e) { Debug.LogException(e); }
            }
            // 任务 12：音效统一由 AudioFeedback 播放。关闭、返回类按钮的 clickClipOverride 就是主题里的 backClip（ApplyTourTheme 写入）。
            if (theme != null && (clickClipOverride == null ? AudioFeedback.Play(TourSound.Click)
                : clickClipOverride == theme.backClip ? AudioFeedback.Play(TourSound.Back)
                : AudioFeedback.PlayClip(clickClipOverride, theme.clickVolume))) ClickSoundCount++;
            Haptic(eventData != null ? eventData.pointerId : -1);
        }

        bool IsInteractable()
        {
            return isActiveAndEnabled && (button == null || button.IsInteractable());
        }

        void ScaleTo(float factor)
        {
            if (!scaleOnHover) return;
            transform.DOKill();
            transform.DOScale(baseScale * factor, theme != null ? theme.hoverDuration : 0.1f).SetEase(Ease.OutQuad).SetUpdate(true);
        }

        void Haptic(int pointerId)
        {
            XRNode node;
            if (pointerId == LeftPointerId) node = XRNode.LeftHand;
            else if (pointerId == RightPointerId) node = XRNode.RightHand;
            else return; // 鼠标等其他指针没有对应的手柄

            LastHapticNode = node;
            var device = InputDevices.GetDeviceAtXRNode(node);
            float amplitude = theme != null ? theme.hapticAmplitude : 0.3f;
            float duration = theme != null ? theme.hapticDuration : 0.04f;
            if (!device.isValid || !device.SendHapticImpulse(0, amplitude, duration))
            {
                HapticSkippedCount++;
                Debug.Log("[UIFeedback] 没有可震动的设备，跳过：node=" + node + " pointerId=" + pointerId + " valid=" + device.isValid);
                return;
            }
            HapticSentCount++;
        }

        /// <summary>
        /// 用界面音效通道播放一段 2D 音效。clip 为空时返回 false。
        /// 任务 12 起转给 AudioFeedback（属于「音效」组，实际音量再乘设置里的音效音量）；保留这个入口给旧代码用。
        /// </summary>
        public static bool Play(AudioClip clip, float volume)
        {
            return AudioFeedback.PlayClip(clip, volume);
        }
    }
}
