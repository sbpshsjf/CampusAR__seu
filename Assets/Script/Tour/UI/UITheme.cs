using System;
using TMPro;
using UnityEngine;

namespace SRTP.Tour.UI
{
    /// <summary>
    /// 界面主题：集中定义颜色、字号、贴图、音效和动效参数。
    /// 数值以开发日志"视觉规范"一节为准；场景里的静态样式由编辑器工具 ApplyTourTheme 写入，
    /// 运行时组件（UIFeedback、UIPanelAnimator）从这里读取音效和动效参数。
    /// </summary>
    [CreateAssetMenu(menuName = "SRTP/Tour UI Theme", fileName = "TourUITheme")]
    public sealed class UITheme : ScriptableObject
    {
        [Serializable]
        public struct ButtonColors
        {
            public Color normal;
            public Color hover;
            public Color pressed;
            public Color disabled;
            public Color label;
        }

        [Serializable]
        public struct Icon
        {
            public string name;
            public Sprite sprite;
        }

        [Header("色板（四牌楼）")]
        public Color panelColor = new Color32(0x0F, 0x1E, 0x33, 217);       // 深蓝 #0F1E33，85%
        public Color cardColor = new Color32(0x1B, 0x31, 0x52, 255);        // 面板内的卡片
        public Color accentColor = new Color32(0xD9, 0xA4, 0x41, 255);      // 金色
        public Color textColor = new Color32(0xF4, 0xEF, 0xE6, 255);        // 米白
        public Color secondaryTextColor = new Color32(0xA9, 0xB8, 0xC9, 255);
        public Color onAccentTextColor = new Color32(0x0F, 0x1E, 0x33, 255); // 金色底上的文字
        public Color successColor = new Color32(0x4C, 0xAF, 0x7A, 255);
        public Color errorColor = new Color32(0xE0, 0x60, 0x5A, 255);
        public Color inputColor = new Color32(0xF4, 0xEF, 0xE6, 255);
        public Color inputTextColor = new Color32(0x0F, 0x1E, 0x33, 255);
        public Color placeholderColor = new Color32(0x6B, 0x7A, 0x8C, 255);

        [Header("按钮四态")]
        public ButtonColors primaryButton = new ButtonColors
        {
            normal = new Color32(0xD9, 0xA4, 0x41, 255),
            hover = new Color32(0xF0, 0xBF, 0x5E, 255),
            pressed = new Color32(0xB8, 0x86, 0x2E, 255),
            disabled = new Color32(0x6E, 0x6A, 0x5E, 128),
            label = new Color32(0x0F, 0x1E, 0x33, 255),
        };
        public ButtonColors secondaryButton = new ButtonColors
        {
            normal = new Color32(0x24, 0x40, 0x6A, 255),
            hover = new Color32(0x35, 0x5C, 0x94, 255),
            pressed = new Color32(0x1A, 0x30, 0x52, 255),
            disabled = new Color32(0x2A, 0x36, 0x48, 128),
            label = new Color32(0xF4, 0xEF, 0xE6, 255),
        };
        public float buttonFadeDuration = 0.08f;

        [Header("字号层级（Canvas 上 1 单位 = 1 mm）")]
        public float displaySize = 64f;
        public float titleSize = 48f;
        public float subtitleSize = 40f;
        public float bodySize = 32f;
        public float buttonLabelSize = 32f;

        [Header("尺寸")]
        public float minButtonHeight = 64f;
        public float minButtonWidth = 160f;
        public float minButtonGap = 16f;

        [Header("字体")]
        public TMP_FontAsset bodyFont;
        public TMP_FontAsset titleFont;
        [Tooltip("没有底板、直接浮在画面上的标题用这份带深色描边的材质")]
        public Material titleOutlineMaterial;

        [Header("贴图（圆角 9-slice）")]
        public Sprite roundSprite;       // 白色圆角，运行时着色：按钮、卡片、输入框
        public Sprite ringSprite;        // 白色圆角描边：高亮框
        public Sprite headerSprite;      // 白色、只有上面两个圆角：面板标题条
        public Sprite panelSprite;       // 深蓝 85% + 金色细边
        public Sprite panelSolidSprite;  // 深蓝不透明 + 金色细边：需要盖住下层内容的面板

        [Header("图标（白色 96 px，运行时用 Image.color 着色）")]
        public Icon[] icons = new Icon[0];

        [Header("音效")]
        public AudioClip hoverClip;
        public AudioClip clickClip;
        public AudioClip backClip;
        public AudioClip successClip;
        public AudioClip errorClip;
        public AudioClip panelOpenClip;
        public AudioClip panelCloseClip;
        [Tooltip("识别到地标时的提示音（任务 6，TargetFoundFeedback）")]
        public AudioClip targetFoundClip;
        [Tooltip("集章：到访提示和挑战结算盖章（任务 8、9；任务 12 起统一放在主题里）")]
        public AudioClip stampClip;
        // 基础音量（任务 12 按实测响度统一过，见开发日志"视觉规范 · 音效与震动"）。实际音量再乘设置里的「音效音量」，由 AudioFeedback 播放。
        [Range(0f, 1f)] public float hoverVolume = 0.25f;
        [Range(0f, 1f)] public float clickVolume = 0.7f;      // 点击、关闭 / 返回
        [Tooltip("面板关闭音效（UIPanelAnimator.playSounds，目前没有面板启用）")]
        [Range(0f, 1f)] public float feedbackVolume = 0.7f;
        [Range(0f, 1f)] public float panelOpenVolume = 0.3f;
        [Range(0f, 1f)] public float targetFoundVolume = 0.45f;
        [Range(0f, 1f)] public float successVolume = 0.4f;
        [Range(0f, 1f)] public float errorVolume = 0.85f;
        [Range(0f, 1f)] public float stampVolume = 0.5f;

        [Header("动效")]
        public float panelDuration = 0.2f;
        public float panelStartScale = 0.92f;
        public float hoverScale = 1.05f;
        public float pressScale = 0.97f;
        public float hoverDuration = 0.1f;

        [Header("震动")]
        [Range(0f, 1f)] public float hapticAmplitude = 0.3f;
        public float hapticDuration = 0.04f;

        /// <summary>把一组按钮颜色写进 ColorBlock；其余字段（过渡时间等）沿用 template。</summary>
        public UnityEngine.UI.ColorBlock MakeColorBlock(ButtonColors colors, UnityEngine.UI.ColorBlock template)
        {
            template.normalColor = colors.normal;
            template.highlightedColor = colors.hover;
            template.pressedColor = colors.pressed;
            template.selectedColor = colors.normal;
            template.disabledColor = colors.disabled;
            template.colorMultiplier = 1f;
            template.fadeDuration = buttonFadeDuration;
            return template;
        }

        public Sprite FindIcon(string iconName)
        {
            if (icons == null) return null;
            for (int i = 0; i < icons.Length; i++)
                if (icons[i].name == iconName) return icons[i].sprite;
            return null;
        }
    }
}
