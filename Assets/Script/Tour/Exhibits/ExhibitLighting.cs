using UnityEngine;

namespace SRTP.Tour.Exhibits
{
    /// <summary>
    /// 互动展品（2026-10-19）的灯光约定，运行时舞台和编辑器效果图共用，保证效果图与头显里一致。
    /// - 展品放在第 29 层（项目里没有命名、没有别的用途；第 30 层留给检查里的临时测量）；
    /// - 一盏只照第 29 层的主光，带软阴影（场景原有平行光由 ApplyExhibitPanel 设为不照第 29 层，避免重复照亮）；
    /// - 展台显示时把阴影距离临时设为 4 m、不分级联（场景里别的东西都不投影），收起时还原；
    /// - 终审 I1（2026-10-20）：头显的 Android 默认画质档「PICO」把阴影总开关关了（shadows = 0），展台显示时临时打开（All，
    ///   与用户确认的软阴影效果一致），收起时还原；编辑器默认 Ultra 档本来就开着。
    /// </summary>
    public static class ExhibitLighting
    {
        public const int Layer = 29;
        public const int LayerMask = 1 << Layer;
        /// <summary>主光相对舞台（舞台 -Z 朝向观看者）的朝向：从左上前方照下来。</summary>
        public static readonly Vector3 KeyEuler = new Vector3(42f, 32f, 0f);
        public static readonly Color KeyColor = new Color(1f, 0.957f, 0.88f);
        public const float KeyIntensity = 1.05f;
        public const float ShadowStrength = 0.72f;
        public const float ShadowDistance = 4f;

        /// <summary>把一盏灯设成展品主光（朝向由调用方按 KeyEuler 放在舞台下）。</summary>
        public static void Configure(Light key)
        {
            key.type = LightType.Directional;
            key.color = KeyColor;
            key.intensity = KeyIntensity;
            key.shadows = LightShadows.Soft;
            key.shadowStrength = ShadowStrength;
            key.shadowResolution = UnityEngine.Rendering.LightShadowResolution.High;
            key.shadowBias = 0.02f;
            key.shadowNormalBias = 0.25f;
            key.cullingMask = LayerMask;
            key.renderMode = LightRenderMode.ForcePixel;
        }

        static bool entered;
        static float savedDistance;
        static int savedCascades;
        static ShadowQuality savedShadows;

        /// <summary>展台显示时调用：阴影距离 4 m、单级联。重复调用无副作用。</summary>
        public static void Enter()
        {
            if (entered) return;
            entered = true;
            savedDistance = QualitySettings.shadowDistance;
            savedCascades = QualitySettings.shadowCascades;
            savedShadows = QualitySettings.shadows;
            if (QualitySettings.shadows == ShadowQuality.Disable) QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowDistance = ShadowDistance;
            QualitySettings.shadowCascades = 1;
        }

        /// <summary>展台收起时调用：还原 Enter 之前的阴影设置。</summary>
        public static void Exit()
        {
            if (!entered) return;
            entered = false;
            QualitySettings.shadowDistance = savedDistance;
            QualitySettings.shadowCascades = savedCascades;
            QualitySettings.shadows = savedShadows;
        }

        public static bool Entered { get { return entered; } }

        public static void SetLayerRecursively(GameObject root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
        }
    }
}
