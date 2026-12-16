using UnityEngine;

namespace SRTP.Tour.Exhibits
{
    /// <summary>
    /// 展台舞台的摆放（2026-10-19，spec §5.2），运行时舞台和编辑器效果图共用。
    /// 展台面板比其他面板高：PanelSize 1100×880 设计单位，中心比 PanelArea 中心高 PanelRaise（= Canvas 中心），
    /// 上 0.08 m 是标题条、下 0.20 m 是提示语和按钮，中间 0.60 m 给模型（模型在 Canvas 前面，会挡住它后面的按钮）。
    /// 模型在相机到展台面板中心的连线上距相机 Distance，底座顶面比面板中心低 BaseBelowPanel；
    /// 整个模型绕底座中心向观看者前倾 Tilt 度，让游客像看桌上的微缩模型一样略微俯视（头部锁定，没法低头看）。
    /// </summary>
    public static class ExhibitLayout
    {
        public const float Distance = 1.9f;
        public const float BaseBelowPanel = 0.06f;
        /// <summary>
        /// 舞台整体缩放：模型原大约 0.6 m 高（含前倾），要放进标题条（上沿下 0.08 m）和提示语 + 两行按钮（下沿上 0.25 m）之间的 0.55 m，
        /// 所以缩到 0.88、底座顶面放在面板中心下 0.06 m（2026-10-19 任务 9 按面板布局算出）。
        /// </summary>
        public const float Scale = 0.88f;
        public static readonly Vector2 PanelSize = new Vector2(1100f, 880f);
        public const float PanelRaise = 0.1f;
        public const float Tilt = 20f;

        /// <summary>给定相机位置和展台面板中心，求舞台（底座顶面中心）的世界位姿；模型本地 -Z 朝向相机。</summary>
        public static void Pose(Vector3 camera, Vector3 panelCenter, Vector3 up, out Vector3 position, out Quaternion rotation)
        {
            var toPanel = panelCenter - camera;
            if (toPanel.sqrMagnitude < 1e-6f) toPanel = Vector3.forward;
            var dir = toPanel.normalized;
            position = camera + dir * Distance - up.normalized * BaseBelowPanel;
            var facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(dir, up).sqrMagnitude > 1e-6f ? Vector3.ProjectOnPlane(dir, up) : dir, up);
            rotation = facing * Quaternion.Euler(-Tilt, 0f, 0f); // 绕 X 负转：后沿抬高、前沿压低，露出台面
        }
    }
}
