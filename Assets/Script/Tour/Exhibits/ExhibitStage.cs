using System.Collections.Generic;
using UnityEngine;

namespace SRTP.Tour.Exhibits
{
    /// <summary>
    /// 展台舞台（2026-10-19，spec §5.2）：场景根对象，只在展台打开时显示当前地标的展品。
    /// - 位姿：每帧按 ExhibitLayout 对齐 Canvas 上的 PanelArea（展台面板中心 = PanelArea 中心 + PanelRaise），模型 −Z 朝向相机、前倾 20°；
    /// - 只显示一站：Show 时其他站隐藏；每站的实例第一次用到时才生成，之后复用；
    /// - 转动：Rotate(±1) 每次 30°、0.35 s 缓动，限 ±60°；Hide 时回正；
    /// - 灯光：自带一盏只照第 29 层的软阴影主光，显示时 ExhibitLighting.Enter()，收起时 Exit()；
    /// - 进后台（摘头显）时当前展品暂停（动画和循环声），回来接着走。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ExhibitStage : MonoBehaviour
    {
        public static ExhibitStage Instance { get; private set; }

        public ExhibitCatalog catalog;
        public const float StepDegrees = 30f, MaxYaw = 60f, RotateSeconds = 0.35f;
        public const string PanelAreaName = "PanelArea";

        public TourExhibit Current { get; private set; }
        /// <summary>目标朝向（度），转动缓动时也已是新值。</summary>
        public float Yaw { get; private set; }

        readonly Dictionary<string, TourExhibit> instances = new Dictionary<string, TourExhibit>();
        Transform turntable;
        Light key;
        float shownYaw;
        Transform panelArea;
        Canvas canvas;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
        }

        void Awake()
        {
            if (Instance != null && Instance != this) Debug.LogWarning("[Exhibit] 场景里有多个 ExhibitStage，使用最后一个。");
            Instance = this;
            EnsureRig();
            // 展品只由舞台自己的主光照亮：运行时让场景里别的灯不照第 29 层（场景文件不改，原平行光在保护审计清单里）。
            foreach (var light in FindObjectsOfType<Light>(true))
                if (light != key) light.cullingMask &= ~ExhibitLighting.LayerMask;
        }

        void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                foreach (var other in FindObjectsOfType<ExhibitStage>(true)) if (other != this) { Instance = other; break; } // 交回场景里的舞台
            }
            if (Current != null) ExhibitLighting.Exit();
        }

        void EnsureRig()
        {
            if (turntable == null)
            {
                turntable = transform.Find("Turntable");
                if (turntable == null)
                {
                    turntable = new GameObject("Turntable").transform;
                    turntable.SetParent(transform, false);
                }
            }
            if (key == null)
            {
                var keyTransform = transform.Find("KeyLight");
                if (keyTransform == null)
                {
                    keyTransform = new GameObject("KeyLight").transform;
                    keyTransform.SetParent(transform, false);
                }
                key = keyTransform.GetComponent<Light>();
                if (key == null) key = keyTransform.gameObject.AddComponent<Light>();
                keyTransform.localRotation = Quaternion.Euler(ExhibitLighting.KeyEuler);
                ExhibitLighting.Configure(key);
                key.enabled = false;
            }
        }

        /// <summary>显示一站的展品并返回它；目录里没有、或预制体上没有 TourExhibit 时返回 null（当前展品不变）。</summary>
        public TourExhibit Show(string locationId)
        {
            EnsureRig();
            var entry = catalog != null ? catalog.Find(locationId) : null;
            if (entry == null || entry.prefab == null) return null;
            TourExhibit exhibit;
            if (!instances.TryGetValue(locationId, out exhibit) || exhibit == null)
            {
                var go = Instantiate(entry.prefab, turntable, false);
                go.name = entry.prefab.name;
                ExhibitLighting.SetLayerRecursively(go);
                exhibit = go.GetComponent<TourExhibit>();
                if (exhibit == null)
                {
                    Debug.LogWarning("[Exhibit] " + entry.prefab.name + " 上没有 TourExhibit。");
                    Destroy(go);
                    return null;
                }
                exhibit.locationId = locationId;
                instances[locationId] = exhibit;
            }
            if (Current != null && Current != exhibit) HideCurrent();
            exhibit.transform.localPosition = Vector3.zero;
            exhibit.transform.localRotation = Quaternion.identity;
            exhibit.gameObject.SetActive(true);
            Current = exhibit;
            key.enabled = true;
            ExhibitLighting.Enter();
            UpdatePose();
            Debug.Log("[Exhibit] 展台显示 " + locationId);
            return exhibit;
        }

        /// <summary>收起：当前展品复位并隐藏、朝向回正、阴影设置还原。重复调用无副作用。</summary>
        public void Hide()
        {
            if (Current == null) return;
            HideCurrent();
            Current = null;
            if (key != null) key.enabled = false;
            ExhibitLighting.Exit();
        }

        void HideCurrent()
        {
            Current.ResetExhibit();
            Current.gameObject.SetActive(false);
            Yaw = shownYaw = 0f;
            if (turntable != null) turntable.localRotation = Quaternion.identity;
        }

        public bool Rotate(int direction)
        {
            if (Current == null || direction == 0) return false;
            float target = Yaw + Mathf.Sign(direction) * StepDegrees;
            if (Mathf.Abs(target) > MaxYaw + 0.01f) return false;
            Yaw = target;
            return true;
        }

        /// <summary>App 进后台 / 回前台（OnApplicationPause 转过来；检查里直接调用）。</summary>
        public void ApplicationPaused(bool paused)
        {
            if (Current != null) Current.SetPaused(paused);
        }

        void OnApplicationPause(bool paused)
        {
            ApplicationPaused(paused);
        }

        void LateUpdate()
        {
            if (Current == null) return;
            UpdatePose();
            float step = StepDegrees / RotateSeconds * Time.unscaledDeltaTime;
            shownYaw = Mathf.MoveTowards(shownYaw, Yaw, step);
            turntable.localRotation = Quaternion.Euler(0f, shownYaw, 0f);
        }

        void UpdatePose()
        {
            if (canvas == null || panelArea == null)
            {
                canvas = FindObjectOfType<Canvas>();
                panelArea = canvas != null ? canvas.transform.Find(PanelAreaName) : null;
            }
            var cam = Camera.main;
            if (cam == null || panelArea == null) return;
            var up = canvas.transform.up;
            Vector3 position;
            Quaternion rotation;
            ExhibitLayout.Pose(cam.transform.position, panelArea.position + up * ExhibitLayout.PanelRaise, up, out position, out rotation);
            transform.SetPositionAndRotation(position, rotation);
            transform.localScale = Vector3.one * ExhibitLayout.Scale;
        }
    }
}
