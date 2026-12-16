using TMPro;
using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 数字人头顶的字幕气泡（任务 7）：半透明圆角底板 + 朝下的小尖角 + 3D 文字（TextMeshPro，不用 Canvas）。
    /// 显示任务 5 字幕（SubtitleTrack）的当前句；没有当前句（讲解没在播也没暂停）或数字人隐藏时整个物体停用。
    ///
    /// 由 AvatarPresenter 每帧调用 Place：
    /// - 尺寸与标题牌相同的做法：设计单位 = designDistance 外的 1 mm（与 Canvas 相同），运行时按距离缩放，
    ///   所以 32 号字看起来与 Canvas 上的正文一样大；宽度随句子长短变化（minWidth～maxWidth），高度按排版行数；
    /// - 尖角对准数字人头顶，底板在头顶上方 gapDegrees；与中央面板区、顶部状态条重叠时，横向挪开（远离视野中心），
    ///   尖角仍尽量指向数字人；
    /// - 正对相机；出现时 fadeSeconds 淡入。
    /// 停用状态下 DefaultObserverEventHandler 开关不到它的显示效果；重新显示时由这里把渲染器打开。
    /// 任务 12：设置里关掉字幕时不显示；字号「大」时字放大 largeTextScale 倍（32 → 40 号），最大宽度放宽到 largeMaxWidth。
    /// 任务 D1（2026-10-10，用户要求）：只在讲解面板打开时显示。关掉讲解面板后讲解照常继续，但气泡不再跟着显示
    /// （以前讲解在后台播着，打开别的面板或什么都不开时，数字人头顶一直有字幕）。
    /// A/C 实验（2026-10-16，O2，两组相同）：导览会话里选中地点就在后台播讲解，讲解正在播放时气泡也显示字幕，
    /// 游客不必为看字幕去开讲解面板；设置里关掉字幕时照旧不显示。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AvatarSpeechBubble : MonoBehaviour
    {
        public const float UnitsPerMeter = 1000f;

        [Header("内容（由 ApplyTourGuideAvatar 生成）")]
        public SpriteRenderer plate;
        public SpriteRenderer tail;
        public TMP_Text text;

        [Header("版式（设计单位：designDistance 外的 1 mm）")]
        public float designDistance = 2f;
        public float maxWidth = 560f;
        public float minWidth = 200f;
        public Vector2 padding = new Vector2(24f, 18f);
        [Tooltip("尖角的宽、高")]
        public Vector2 tailSize = new Vector2(40f, 26f);
        [Tooltip("尖角离底板左右边缘至少这么远（圆角处不放尖角）")]
        public float tailInset = 36f;
        [Tooltip("文字比底板靠近相机，透明排序时画在底板之后")]
        public float textLift = 30f;
        public float tailLift = 10f;

        [Header("位置")]
        [Tooltip("尖角尖端在数字人头顶上方多少度")]
        public float gapDegrees = 0.5f;
        [Tooltip("挪开界面区域时留出的视角（度）")]
        public float zoneMarginDegrees = 0.8f;
        public float fadeSeconds = 0.2f;

        [Header("任务 12：大字号")]
        public float largeTextScale = 1.25f;
        public float largeMaxWidth = 640f;

        // 给编辑器回归和排查用
        public string ShownText { get { return shown ?? ""; } }
        public Vector2 BodySize { get { return body; } }
        public bool Visible { get { return gameObject.activeSelf && plate != null && plate.enabled; } }
        public float LastAzimuth { get; private set; }
        public float LastBottom { get; private set; }
        public float LastTop { get; private set; }
        public float LastLeft { get; private set; }
        public float LastRight { get; private set; }
        public float LastTailOffsetDegrees { get; private set; }
        public int LineCount { get; private set; }

        string shown;
        string said = "";
        float saidUntil = -1f;
        Vector2 body;
        float fadeStart = -1f;
        Color plateColor = Color.white, tailColor = Color.white;
        bool colorsKnown;
        float standardFontSize = -1f, standardMaxWidth = -1f;
        int appliedLarge = -1;

        void RememberColors()
        {
            if (colorsKnown) return;
            if (plate != null) plateColor = plate.color;
            if (tail != null) tailColor = tail.color;
            colorsKnown = true;
        }

        /// <summary>
        /// 叮东互动（2026-10-24）：叮东自己说一句话，显示 seconds 秒；这段时间里盖过字幕（之后字幕照常）。
        /// 设置里关掉字幕时也显示（这是叮东在说话，不是讲解字幕）。空串 = 立刻收回这句话。
        /// </summary>
        public void Say(string line, float seconds)
        {
            said = line ?? "";
            saidUntil = said.Length > 0 ? Time.unscaledTime + Mathf.Max(0.5f, seconds) : -1f;
        }

        /// <summary>叮东说的话还在显示（还没到时间）。</summary>
        public bool Saying { get { return said.Length > 0 && Time.unscaledTime < saidUntil; } }

        /// <summary>隐藏（数字人隐藏、讲解没在播）。</summary>
        public void Hide()
        {
            fadeStart = -1f;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        /// <summary>
        /// 摆放并刷新气泡。avatarAzimuth / avatarTop 是数字人中心的方位角和头顶的仰角（相机坐标系，度），distance 是数字人到相机的距离。
        /// </summary>
        public void Place(Transform head, float avatarAzimuth, float avatarTop, float distance, bool hostVisible)
        {
            var track = SubtitleTrack.Instance;
            string current = Saying ? said : track != null && TourSettings.SubtitlesOn && (NarrationPanelOpen() || BackgroundNarration()) ? track.CurrentText : "";
            ApplyTextSize();
            if (!hostVisible || string.IsNullOrEmpty(current) || text == null || plate == null)
            {
                Hide();
                return;
            }
            RememberColors();
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            if (fadeStart < 0f) fadeStart = Time.unscaledTime;
            if (current != shown) Layout(current);
            SetRenderers(true);

            float scaleBase = designDistance * UnitsPerMeter;
            float halfWidth = Mathf.Atan(body.x * 0.5f / scaleBase) * Mathf.Rad2Deg;
            float height = Mathf.Atan(body.y / scaleBase) * Mathf.Rad2Deg;
            float tailHeight = Mathf.Atan(tailSize.y / scaleBase) * Mathf.Rad2Deg;
            float bottom = avatarTop + gapDegrees + tailHeight;

            // 横向挪开中央面板区和状态条：数字人在视野左半边就往左挪，右半边往右挪。
            float azimuth = avatarAzimuth;
            float direction = avatarAzimuth <= 0f ? -1f : 1f;
            for (int pass = 0; pass < 2; pass++)
            {
                Rect zone;
                if (TourViewZones.PanelArea(head, out zone)) azimuth = AvoidZone(azimuth, halfWidth, bottom, bottom + height, zone, direction, zoneMarginDegrees);
                if (TourViewZones.StatusBar(head, out zone)) azimuth = AvoidZone(azimuth, halfWidth, bottom, bottom + height, zone, direction, zoneMarginDegrees);
            }

            var dir = new Vector3(Mathf.Tan(azimuth * Mathf.Deg2Rad), Mathf.Tan(bottom * Mathf.Deg2Rad), 1f).normalized;
            Vector3 position = head.TransformPoint(dir * distance);
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(position - head.position, head.up));
            float unit = Vector3.Distance(position, head.position) / scaleBase;
            float parentScale = transform.parent != null ? transform.parent.lossyScale.x : 1f;
            if (parentScale > 1e-6f) transform.localScale = Vector3.one * (unit / parentScale);

            // 尖角指向数字人头顶：在底板下沿上横向移动，不进圆角。
            float offsetDegrees = avatarAzimuth - azimuth;
            float maxOffset = Mathf.Max(0f, body.x * 0.5f - tailInset);
            float offsetUnits = Mathf.Clamp(Mathf.Tan(offsetDegrees * Mathf.Deg2Rad) * scaleBase, -maxOffset, maxOffset);
            if (tail != null) tail.transform.localPosition = new Vector3(offsetUnits, -tailSize.y * 0.5f + 1f, -tailLift);

            float alpha = fadeSeconds > 0f ? Mathf.Clamp01((Time.unscaledTime - fadeStart) / fadeSeconds) : 1f;
            SetAlpha(alpha);

            LastAzimuth = azimuth;
            LastBottom = bottom;
            LastTop = bottom + height;
            LastLeft = azimuth - halfWidth;
            LastRight = azimuth + halfWidth;
            LastTailOffsetDegrees = Mathf.Atan(offsetUnits / scaleBase) * Mathf.Rad2Deg;
        }

        /// <summary>任务 D1：讲解面板是否打开（场景里没有 PanelManager 时按打开处理，与以前相同）。</summary>
        static bool NarrationPanelOpen()
        {
            var manager = SRTP.Tour.UI.PanelManager.Instance;
            return manager == null || manager.CurrentId == SRTP.Tour.UI.PanelManager.NarrationId;
        }

        /// <summary>A/C 实验（O2）：导览会话里讲解正在播放（暂停时不显示，免得问答面板旁边一直挂着一句字幕）。</summary>
        static bool BackgroundNarration()
        {
            return SRTP.Tour.Research.ResearchSession.TourRulesActive && NarrationPlayback.State == NarrationState.Playing;
        }

        /// <summary>按设置里的字号换字号和最大宽度；变了就重新排版。</summary>
        void ApplyTextSize()
        {
            if (text == null) return;
            int large = TourSettings.LargeText ? 1 : 0;
            if (large == appliedLarge) return;
            if (standardFontSize < 0f)
            {
                standardFontSize = text.fontSize;
                standardMaxWidth = maxWidth;
            }
            appliedLarge = large;
            text.fontSize = large == 1 ? standardFontSize * largeTextScale : standardFontSize;
            maxWidth = large == 1 ? Mathf.Max(standardMaxWidth, largeMaxWidth) : standardMaxWidth;
            shown = null; // 下一次 Place 重新排版
        }

        static float AvoidZone(float azimuth, float halfWidth, float bottom, float top, Rect zone, float direction, float margin)
        {
            bool overlaps = azimuth + halfWidth > zone.xMin - margin && azimuth - halfWidth < zone.xMax + margin && top > zone.yMin - margin && bottom < zone.yMax + margin;
            if (!overlaps) return azimuth;
            return direction < 0f ? zone.xMin - margin - halfWidth : zone.xMax + margin + halfWidth;
        }

        /// <summary>按句子排版：一行放得下就收窄到一行的宽度并居中，否则按 maxWidth 折行、左对齐。</summary>
        void Layout(string sentence)
        {
            shown = sentence;
            float inner = maxWidth - 2f * padding.x;
            text.text = sentence;
            Vector2 single = text.GetPreferredValues(sentence, 100000f, 0f);
            bool oneLine = single.x <= inner;
            Vector2 preferred = oneLine ? single : text.GetPreferredValues(sentence, inner, 0f);
            float width = Mathf.Clamp(Mathf.Ceil((oneLine ? single.x : inner) + 2f * padding.x), minWidth, maxWidth);
            float height = Mathf.Ceil(preferred.y + 2f * padding.y);
            body = new Vector2(width, height);

            text.alignment = oneLine ? TextAlignmentOptions.Center : TextAlignmentOptions.Left;
            var rect = text.rectTransform;
            rect.sizeDelta = new Vector2(width - 2f * padding.x, preferred.y);
            rect.localPosition = new Vector3(0f, height * 0.5f, -textLift);
            plate.size = body;
            plate.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
            text.ForceMeshUpdate();
            LineCount = text.textInfo != null ? text.textInfo.lineCount : 0;
        }

        void SetRenderers(bool on)
        {
            if (plate != null && plate.enabled != on) plate.enabled = on;
            if (tail != null && tail.enabled != on) tail.enabled = on;
            var r = text != null ? text.GetComponent<Renderer>() : null;
            if (r != null && r.enabled != on) r.enabled = on;
        }

        void SetAlpha(float value)
        {
            if (plate != null) { var c = plateColor; c.a *= value; plate.color = c; }
            if (tail != null) { var c = tailColor; c.a *= value; tail.color = c; }
            if (text != null) text.alpha = value;
        }
    }
}
