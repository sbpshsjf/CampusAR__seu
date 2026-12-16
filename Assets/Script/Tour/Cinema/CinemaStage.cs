using SRTP.Tour.Recognition;
using SRTP.Tour.UI;
using UnityEngine;

namespace SRTP.Tour.Cinema
{
    /// <summary>
    /// VR 影院放映厅舞台（v2 拟真影院质感版）：
    /// - 前方 6.8 m 处架设 R=15 m 微弧形 8.80×4.95 m（16:9，水平视角约 66°）IMAX 级巨幕；
    /// - 巨幕贴图同步送入影厅材质（_ScreenTex），实时驱动全场墙面/座椅/吊顶色彩漫反射（Ambilight）与舞台胡桃木地板模糊倒影；
    /// - 空间锁定在进入时的水平视线正前方，转头可环顾木格栅壁灯、弧形阶梯丝绒座椅与头顶放映机光束；退出时彻底清空贴图引用恢复 AR。
    /// </summary>
    [DefaultExecutionOrder(1050)]
    [DisallowMultipleComponent]
    public sealed class CinemaStage : MonoBehaviour
    {
        public const float ScreenDistance = 6.8f;
        public const float ScreenWidth = 8.80f;
        public const float ScreenHeight = 4.95f;
        public const float ScreenCenterY = 1.18f;
        public const float ScreenCurveRadius = 15.0f;
        public const float ScreenAspect = ScreenWidth / ScreenHeight;
        public static float ScreenChordWidth
        {
            get { return 2f * ScreenCurveRadius * Mathf.Sin(ScreenWidth / (2f * ScreenCurveRadius)); }
        }

        public const float MaxSeatOffset = 0.8f;
        public const float HouseLightGallery = 0.96f;
        public const float HouseLightVideo = 0.30f;
        public const float LightLerpSpeed = 2.8f;

        static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        static readonly int ScreenTexId = Shader.PropertyToID("_ScreenTex");
        static readonly int ScreenActiveId = Shader.PropertyToID("_ScreenActive");
        static readonly int ScreenAspectId = Shader.PropertyToID("_ScreenAspect");
        static readonly int ContentAspectId = Shader.PropertyToID("_ContentAspect");
        static readonly int ActiveId = Shader.PropertyToID("_Active");
        static readonly int HouseLightId = Shader.PropertyToID("_HouseLight");
        static readonly int ScreenGlowId = Shader.PropertyToID("_ScreenGlow");
        static readonly int BeamIntensityId = Shader.PropertyToID("_Intensity");

        public static CinemaStage Instance { get; private set; }

        [Header("由 BuildCinemaStage 接线")]
        public MeshRenderer hallRenderer;
        public MeshRenderer screenRenderer;
        public MeshRenderer beamRenderer;
        [Tooltip("进入影院时临时隐藏的 AR 界面（顶部状态条、提示行、到访提示等）")]
        public GameObject[] hideWhileOpen = new GameObject[0];

        /// <summary>编辑器回归用：模拟头显位姿以验证空间锁定与「回正视角」。</summary>
        public Pose? HeadOverride;

        public bool Active { get; private set; }
        public bool Passthrough { get; private set; }
        public bool ScreenActive { get; private set; }
        public Texture CurrentTexture { get; private set; }
        public float CurrentContentAspect { get; private set; } = ScreenAspect;
        public float HouseLight { get; private set; } = HouseLightGallery;
        public int RecenterCount { get; private set; }
        public Quaternion AnchorRotation { get { return anchorRotation; } }

        Material screenMatInstance;
        Material hallMatInstance;
        Material beamMatInstance;
        bool hasAnchor;
        Vector3 anchorPosition;
        Quaternion anchorRotation = Quaternion.identity;
        bool videoPlaying;

        Camera savedCamera;
        CameraClearFlags savedClearFlags;
        Color savedBgColor;
        float savedFarClip;
        bool cameraSaved;

        readonly System.Collections.Generic.List<Renderer> hiddenArRenderers = new System.Collections.Generic.List<Renderer>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Instance = null;
        }

        void Awake()
        {
            Instance = this;
            EnsureMaterials();
        }

        void OnDestroy()
        {
            if (Active) RestoreEnvironment();
            ClearScreen();
            if (screenMatInstance != null) Destroy(screenMatInstance);
            if (hallMatInstance != null) Destroy(hallMatInstance);
            if (beamMatInstance != null) Destroy(beamMatInstance);
            if (Instance == this) Instance = null;
        }

        void EnsureMaterials()
        {
            if (screenRenderer != null && screenMatInstance == null && screenRenderer.sharedMaterial != null)
            {
                screenMatInstance = new Material(screenRenderer.sharedMaterial) { name = "CinemaScreen (Runtime)" };
                screenMatInstance.SetFloat(ScreenAspectId, ScreenAspect);
                screenMatInstance.SetFloat(ContentAspectId, ScreenAspect);
                screenMatInstance.SetFloat(ActiveId, 0f);
                screenMatInstance.SetTexture(MainTexId, null);
                screenRenderer.sharedMaterial = screenMatInstance;
            }
            if (hallRenderer != null && hallMatInstance == null && hallRenderer.sharedMaterial != null)
            {
                hallMatInstance = new Material(hallRenderer.sharedMaterial) { name = "CinemaHall (Runtime)" };
                hallMatInstance.SetFloat(ScreenAspectId, ScreenAspect);
                hallMatInstance.SetFloat(ContentAspectId, ScreenAspect);
                hallMatInstance.SetFloat(ScreenActiveId, 0f);
                hallMatInstance.SetTexture(ScreenTexId, null);
                hallRenderer.sharedMaterial = hallMatInstance;
            }
            if (beamRenderer != null && beamMatInstance == null && beamRenderer.sharedMaterial != null)
            {
                beamMatInstance = new Material(beamRenderer.sharedMaterial) { name = "CinemaBeam (Runtime)" };
                beamMatInstance.SetFloat(BeamIntensityId, 0f);
                beamRenderer.sharedMaterial = beamMatInstance;
            }
        }

        /// <summary>进入影院放映厅：关闭/遮蔽 AR 透视，隐藏 AR 界面与数字人，锁定前方银幕空间位姿。</summary>
        public void Enter()
        {
            Instance = this;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
            EnsureMaterials();

            if (!Active)
            {
                Active = true;
                SaveCamera();
                SetPassthrough(false);
                SetArElementsHidden(true);
            }

            hasAnchor = false;
            LockAnchorToCurrentHead();
            HouseLight = videoPlaying ? HouseLightVideo : HouseLightGallery;
            ApplyHallLighting();
            ApplyPose();
        }

        /// <summary>退出影院放映厅：立即释放巨幕与环境漫反射贴图引用，恢复 AR 透视与主界面。</summary>
        public void Exit()
        {
            ClearScreen();
            videoPlaying = false;
            if (Active)
            {
                Active = false;
                RestoreEnvironment();
            }
            hasAnchor = false;
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        /// <summary>「回正视角」：把影厅和巨幕重新对齐到用户当前的水平视线正前方。</summary>
        public void Recenter()
        {
            hasAnchor = false;
            LockAnchorToCurrentHead();
            RecenterCount++;
            ApplyPose();
        }

        /// <summary>把视频 RenderTexture 或图册照片原生贴图同步投到弧形巨幕与影厅实时环境漫反射/地板倒影上。</summary>
        public void SetScreenTexture(Texture texture, bool visible)
        {
            EnsureMaterials();
            bool show = visible && texture != null;
            CurrentTexture = show ? texture : null;
            ScreenActive = show;
            if (show && texture.width > 0 && texture.height > 0)
                CurrentContentAspect = (float)texture.width / texture.height;
            else
                CurrentContentAspect = ScreenAspect;

            if (screenMatInstance != null)
            {
                screenMatInstance.SetTexture(MainTexId, CurrentTexture);
                screenMatInstance.SetFloat(ScreenAspectId, ScreenAspect);
                screenMatInstance.SetFloat(ContentAspectId, CurrentContentAspect);
                screenMatInstance.SetFloat(ActiveId, show ? 1f : 0f);
            }
            if (hallMatInstance != null)
            {
                hallMatInstance.SetTexture(ScreenTexId, CurrentTexture);
                hallMatInstance.SetFloat(ScreenAspectId, ScreenAspect);
                hallMatInstance.SetFloat(ContentAspectId, CurrentContentAspect);
                hallMatInstance.SetFloat(ScreenActiveId, show ? 1f : 0f);
            }
            ApplyHallLighting();
        }

        public void ClearScreen()
        {
            SetScreenTexture(null, false);
        }

        public void SetVideoPlaying(bool playing)
        {
            videoPlaying = playing;
        }

        void LateUpdate()
        {
            if (!Active) return;
            SuppressArWorldRenderers();
            ApplyPose();
            float targetLight = videoPlaying ? HouseLightVideo : HouseLightGallery;
            HouseLight = Mathf.MoveTowards(HouseLight, targetLight, LightLerpSpeed * Time.unscaledDeltaTime);
            ApplyHallLighting();
        }

        void ApplyHallLighting()
        {
            if (hallMatInstance != null)
            {
                hallMatInstance.SetFloat(HouseLightId, HouseLight);
                hallMatInstance.SetFloat(ScreenGlowId, ScreenActive ? (videoPlaying ? 1.12f : 0.72f) : 0.12f);
            }
            if (beamMatInstance != null)
            {
                float beam = ScreenActive ? (videoPlaying ? 1.0f : 0.38f) : 0f;
                beamMatInstance.SetFloat(BeamIntensityId, beam);
            }
            if (beamRenderer != null)
                beamRenderer.enabled = ScreenActive && !Passthrough;
        }

        void LockAnchorToCurrentHead()
        {
            Pose head;
            if (TryGetHead(out head))
            {
                anchorPosition = head.position;
                anchorRotation = Quaternion.Euler(0f, head.rotation.eulerAngles.y, 0f);
                hasAnchor = true;
            }
        }

        void ApplyPose()
        {
            var cam = Camera.main;
            if (cam == null) return;

            Pose head;
            if (!TryGetHead(out head))
            {
                transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
                return;
            }

            if (!hasAnchor)
            {
                anchorPosition = head.position;
                anchorRotation = Quaternion.Euler(0f, head.rotation.eulerAngles.y, 0f);
                hasAnchor = true;
            }

            Vector3 delta = anchorPosition - head.position;
            Vector2 horiz = new Vector2(delta.x, delta.z);
            if (horiz.magnitude > MaxSeatOffset)
            {
                horiz = horiz.normalized * MaxSeatOffset;
                anchorPosition = new Vector3(
                    head.position.x + horiz.x,
                    head.position.y + Mathf.Clamp(delta.y, -0.4f, 0.4f),
                    head.position.z + horiz.y);
                delta = anchorPosition - head.position;
            }
            else if (Mathf.Abs(delta.y) > 0.4f)
            {
                anchorPosition.y = head.position.y + Mathf.Clamp(delta.y, -0.4f, 0.4f);
                delta = anchorPosition - head.position;
            }

            Quaternion invHead = Quaternion.Inverse(head.rotation);
            transform.position = cam.transform.TransformPoint(invHead * delta);
            transform.rotation = cam.transform.rotation * (invHead * anchorRotation);
        }

        bool TryGetHead(out Pose head)
        {
            if (HeadOverride.HasValue)
            {
                head = HeadOverride.Value;
                return true;
            }
            Vector3 p;
            Quaternion r;
            if (HeadPose.TryGet(out p, out r))
            {
                head = new Pose(p, r);
                return true;
            }
            head = default;
            return false;
        }

        void SaveCamera()
        {
            var cam = Camera.main;
            if (cam != null)
            {
                savedCamera = cam;
                savedClearFlags = cam.clearFlags;
                savedBgColor = cam.backgroundColor;
                savedFarClip = cam.farClipPlane;
                cameraSaved = true;

                if (cam.farClipPlane < 30f) cam.farClipPlane = 30f;
            }
        }

        public void SetPassthrough(bool enabled)
        {
            if (!Active) return;
            Passthrough = enabled;
            if (hallRenderer != null) hallRenderer.enabled = !enabled;
            if (savedCamera != null)
            {
                savedCamera.clearFlags = CameraClearFlags.SolidColor;
                savedCamera.backgroundColor = enabled ? Color.clear : new Color(0.010f, 0.012f, 0.018f, 1f);
            }
            ApplyHallLighting();
            SetDevicePassthrough(enabled);
        }

        static void SetDevicePassthrough(bool enabled)
        {
            if (Application.platform == RuntimePlatform.Android)
            {
#if PICO_OPENXR_SDK
                Unity.XR.OpenXR.Features.PICOSupport.PassthroughFeature.EnableVideoSeeThrough = enabled;
#else
                int result = Unity.XR.PXR.PXR_Plugin.Boundary.UPxr_SetSeeThroughBackground(enabled);
                if (result != 0) Debug.LogWarning("[Cinema] PICO see-through result: " + result);
#endif
            }
        }

        void RestoreEnvironment()
        {
            if (cameraSaved && savedCamera != null)
            {
                savedCamera.clearFlags = savedClearFlags;
                savedCamera.backgroundColor = savedBgColor;
                savedCamera.farClipPlane = savedFarClip;
            }
            cameraSaved = false;
            savedCamera = null;

            SetDevicePassthrough(true);

            SetArElementsHidden(false);
        }

        void SuppressArWorldRenderers()
        {
            foreach (var obs in FindObjectsOfType<Vuforia.ObserverBehaviour>())
            {
                if (obs == null) continue;
                foreach (var r in obs.GetComponentsInChildren<Renderer>())
                {
                    if (r == null || !r.enabled) continue;
                    r.enabled = false;
                    if (!hiddenArRenderers.Contains(r)) hiddenArRenderers.Add(r);
                }
            }
            SuppressHeadGazeCursorRenderers();
        }

        void SuppressHeadGazeCursorRenderers()
        {
            var cam = Camera.main;
            if (cam == null) return;
            var gaze = cam.GetComponent("GazeProvider");
            if (gaze == null) return;
            var cursorProp = gaze.GetType().GetProperty("GazeCursor");
            var cursor = cursorProp != null ? cursorProp.GetValue(gaze, null) : null;
            if (cursor == null) return;
            var goProp = cursor.GetType().GetProperty("GameObjectReference");
            var cursorGo = goProp != null ? goProp.GetValue(cursor, null) as GameObject : (cursor as Component)?.gameObject;
            if (cursorGo == null) return;
            foreach (var r in cursorGo.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || !r.enabled) continue;
                r.enabled = false;
                if (!hiddenArRenderers.Contains(r)) hiddenArRenderers.Add(r);
            }
        }

        void SetArElementsHidden(bool hide)
        {
            bool chatActive = ChatModeView.Instance != null && ChatModeView.Instance.Active;
            if (NavMenu.Instance != null && (!chatActive || hide))
                NavMenu.Instance.Hidden = hide;

            foreach (var go in hideWhileOpen)
            {
                if (go == null) continue;
                if (!hide && chatActive && (go.name == "TopStatusBar" || go.name == "HintText")) continue;
                SetCanvasShown(go, !hide);
            }

            LandmarkTitleCard.SuppressedByCinema = hide;
            AvatarPresenter.SuppressedByCinema = hide;

            if (hide)
            {
                hiddenArRenderers.Clear();
                foreach (var r in FindObjectsOfType<Renderer>())
                {
                    if (r == null || !r.enabled) continue;
                    string n = r.transform.root != null ? r.transform.root.name : r.name;
                    if (n.IndexOf("GazeCursor", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                        r.name.IndexOf("GazeCursor", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        r.enabled = false;
                        hiddenArRenderers.Add(r);
                    }
                }
                SuppressArWorldRenderers();
            }
            else
            {
                foreach (var r in hiddenArRenderers)
                {
                    if (r == null) continue;
                    var obs = r.GetComponentInParent<Vuforia.ObserverBehaviour>(true);
                    if (obs != null)
                    {
                        var st = obs.TargetStatus.Status;
                        if (st != Vuforia.Status.TRACKED && st != Vuforia.Status.EXTENDED_TRACKED) continue;
                        if (AvatarPresenter.Instance != null && AvatarPresenter.Instance.rig != null && r.transform.IsChildOf(AvatarPresenter.Instance.rig)) continue;
                    }
                    r.enabled = true;
                }
                hiddenArRenderers.Clear();
            }

            if (hide)
            {
                if (OutlinePresenter.Instance != null && OutlinePresenter.Instance.Showing)
                    OutlinePresenter.Instance.Hide("cinema");
                if (AvatarPresenter.Instance != null)
                {
                    var voice = AvatarPresenter.Instance.GetComponent<DingdongVoice>();
                    if (voice != null) voice.Hush();
                }
            }
        }

        static void SetCanvasShown(GameObject go, bool on)
        {
            var group = go.GetComponent<CanvasGroup>();
            if (group == null) group = go.AddComponent<CanvasGroup>();
            group.alpha = on ? 1f : 0f;
            group.blocksRaycasts = on;
            group.interactable = on;
        }
    }
}
