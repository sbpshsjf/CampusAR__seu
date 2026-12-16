using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR;
using Unity.XR.PXR;
#if PICO_OPENXR_SDK
using Unity.XR.OpenXR.Features.PICOSupport;
#endif

/// <summary>
/// Runtime bridge for the current PICO/OpenXR + legacy MRTK scene.
/// Enables PICO video see-through and supplies two controller UI rays without
/// requiring XR Interaction Toolkit to be installed.
/// </summary>
public sealed class PicoRuntimeBridge : MonoBehaviour
{
    private readonly HandRay[] rays = new HandRay[2];

    /// Time.unscaledTime of the last controller trigger press (any hand, hit or
    /// not); -1 before the first press. The mascot uses it to notice idle users.
    public static float LastPressTime { get; private set; } = -1f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        LastPressTime = -1f;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (FindObjectOfType<PicoRuntimeBridge>() != null) return;
        var go = new GameObject("Pico Runtime Bridge");
        DontDestroyOnLoad(go);
        go.AddComponent<PicoRuntimeBridge>();
    }

    private IEnumerator Start()
    {
        if (EventSystem.current == null)
        {
            var eventGo = new GameObject("Pico Runtime EventSystem");
            DontDestroyOnLoad(eventGo);
            eventGo.AddComponent<EventSystem>();
            eventGo.AddComponent<StandaloneInputModule>();
            Debug.Log("[PicoRuntimeBridge] Created fallback EventSystem.");
        }
        // The native PICO session must exist before the see-through switch is set.
        // Keep the eye camera transparent: PICO composites the camera passthrough
        // behind Unity's stereo layer only when the app submits alpha 0.
        var mainCamera = Camera.main;
        if (mainCamera != null)
        {
            mainCamera.clearFlags = CameraClearFlags.SolidColor;
            mainCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            mainCamera.stereoTargetEye = StereoTargetEyeMask.Both;
        }

        yield return new WaitForSeconds(1.5f);
#if PICO_OPENXR_SDK
        PassthroughFeature.EnableVideoSeeThrough = true;
#else
        PXR_Manager.EnableVideoSeeThrough = true;
        // The legacy SDK property can be set before the native display session is
        // ready. Retry the native call after startup and after any compositor reset.
        StartCoroutine(RetryLegacySeeThrough());
#endif
        Debug.Log("[PicoRuntimeBridge] Video see-through requested.");

        // Landmark recognition was removed on 2026-10-15: the headset no longer
        // starts native Vuforia or the camera capture. The user picks the landmark
        // on the picker card (SRTP.Tour.LandmarkSelector). The wait keeps the
        // controller rays starting at the same time as before.
        yield return new WaitForSeconds(1.5f);
        Debug.Log("[PicoRuntimeBridge] Landmark recognition removed; landmarks are chosen manually.");
        // Feasibility probe for the 2026-10-22 recognition return (dev switch,
        // off unless the flag file is pushed to the headset).
        if (System.IO.File.Exists(System.IO.Path.Combine(Application.persistentDataPath, "recog_probe.flag")))
        {
            var capture = EnsureRecognitionCapture();
            if (capture != null) capture.gameObject.AddComponent<SRTP.Tour.Recognition.Dev.AlignmentProbe>();
        }

        rays[0] = new HandRay(XRNode.LeftHand, 1001, Color.cyan);
        rays[1] = new HandRay(XRNode.RightHand, 1002, Color.magenta);
        var canvas = FindObjectOfType<Canvas>();
        if (canvas != null && canvas.worldCamera == null) canvas.worldCamera = Camera.main;
    }

    private static PicoVuforiaRgbaBridge recognitionCapture;

    /// Landmark recognition (2026-10-22) reads camera frames through the RGBA
    /// bridge in capture-only mode: nothing is handed to Vuforia. Started once,
    /// on first use; null off the headset.
    public static PicoVuforiaRgbaBridge EnsureRecognitionCapture()
    {
        if (recognitionCapture != null) return recognitionCapture;
        if (Application.platform != RuntimePlatform.Android) return null;
        var go = new GameObject("Pico Recognition Capture");
        DontDestroyOnLoad(go);
        recognitionCapture = go.AddComponent<PicoVuforiaRgbaBridge>();
        recognitionCapture.StartCaptureOnly();
        Debug.Log("[PicoRuntimeBridge] Camera capture started for landmark recognition (capture-only).");
        return recognitionCapture;
    }

#if !PICO_OPENXR_SDK
    private IEnumerator RetryLegacySeeThrough()
    {
        for (int i = 0; i < 12; i++)
        {
            int result = PXR_Plugin.Boundary.UPxr_SetSeeThroughBackground(true);
            Debug.Log($"[PicoRuntimeBridge] legacy see-through attempt={i + 1}, result={result}");
            yield return new WaitForSeconds(1f);
        }
    }
#endif

    private void Update()
    {
        if (rays[0] != null) rays[0].UpdateRay();
        if (rays[1] != null) rays[1].UpdateRay();
    }

    private sealed class HandRay
    {
        private const string Tag = "[PicoHandRay]";
        private const float MaxRayLength = 3f;
        private const float MaxPhysicsLength = 6f;
        private readonly XRNode node;
        private readonly LineRenderer line;
        private readonly PointerEventData pointer;
        private readonly List<RaycastResult> hits = new List<RaycastResult>();
        private GameObject hovered;       // raw raycast hit, usually a button label
        private GameObject hoverHandler;  // object that received pointerEnter
        private GameObject pressHandler;  // object that received pointerDown
        private GameObject clickHandler;  // object that will receive the click
        private bool wasPressed;
        private bool wasValid;
        private bool warnedNoHead;
        private float nextPoseLog;
        private Vector3 origin;
        private Quaternion rotation;

        public HandRay(XRNode node, int pointerId, Color color)
        {
            this.node = node;
            var go = new GameObject(node + " UI Ray");
            line = go.AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.startWidth = 0.004f;
            line.endWidth = 0.001f;
            line.material = new Material(Shader.Find("Unlit/Color"));
            line.material.color = color;
            line.enabled = false;
            pointer = new PointerEventData(EventSystem.current) { pointerId = pointerId };
        }

        public void UpdateRay()
        {
            var device = InputDevices.GetDeviceAtXRNode(node);
            bool valid = device.isValid &&
                         device.TryGetFeatureValue(CommonUsages.devicePosition, out origin) &&
                         device.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation);
            if (valid != wasValid)
            {
                Debug.Log($"{Tag} {node} valid={valid} device={device.name} characteristics={device.characteristics}");
                wasValid = valid;
            }
            if (!valid || EventSystem.current == null)
            {
                line.enabled = false;
                CancelPress();
                SetHover(null);
                wasPressed = false;
                return;
            }
            ToCameraSpace(ref origin, ref rotation);

            var ray = new Ray(origin, rotation * Vector3.forward);
            GameObject target = null;
            float rayLength = MaxRayLength;
            var canvas = FindObjectOfType<Canvas>();
            var raycaster = canvas != null ? canvas.GetComponent<GraphicRaycaster>() : null;
            // Project the controller ray onto the Canvas plane, then use that exact
            // point for the world-space GraphicRaycaster.
            if (raycaster != null && canvas.worldCamera != null &&
                new Plane(canvas.transform.forward, canvas.transform.position).Raycast(ray, out float distance))
            {
                Vector3 hit = ray.GetPoint(distance);
                pointer.position = canvas.worldCamera.WorldToScreenPoint(hit);
                hits.Clear();
                raycaster.Raycast(pointer, hits);
                if (hits.Count > 0)
                {
                    target = hits[0].gameObject;
                    pointer.pointerCurrentRaycast = hits[0];
                    rayLength = distance;
                }
            }
            // 3D objects with a click handler and a collider (the Dingdong mascot,
            // 2026-10-24) win over UI that is farther away along the ray.
            if (TryPhysicsTarget(ray, target != null ? rayLength : MaxPhysicsLength, out RaycastHit hit3d))
            {
                target = hit3d.collider.gameObject;
                pointer.pointerCurrentRaycast = new RaycastResult { gameObject = target, distance = hit3d.distance, worldPosition = hit3d.point, worldNormal = hit3d.normal };
                rayLength = hit3d.distance;
            }

            line.enabled = true;
            line.SetPosition(0, origin);
            line.SetPosition(1, ray.GetPoint(rayLength));
            SetHover(target);

            bool pressed = IsPressed(device);
            if (pressed && !wasPressed) Press();
            else if (!pressed && wasPressed) Release();
            wasPressed = pressed;

            if (Time.unscaledTime >= nextPoseLog)
            {
                nextPoseLog = Time.unscaledTime + 5f;
                var cameraPosition = Camera.main != null ? Camera.main.transform.position : Vector3.zero;
                bool hasHead = TryGetHeadPose(out Vector3 hmd, out _);
                Debug.Log($"{Tag} {node} rayOrigin={origin:F2} forward={ray.direction:F2} camera={cameraPosition:F2} hmd={(hasHead ? hmd.ToString("F2") : "n/a")} hover={Name(hovered)}");
            }
        }

        // Controller poses are reported in XR tracking space, while the scene is
        // rendered from Camera.main, which no TrackedPoseDriver moves (it stays
        // at the playspace origin and the view is head-locked). Re-express the
        // controller relative to the HMD and attach that to the camera:
        // world = camera * inverse(head) * controller. This also stays correct
        // if the camera is tracked later (camera = playspace * head).
        private void ToCameraSpace(ref Vector3 position, ref Quaternion orientation)
        {
            var camera = Camera.main;
            if (camera == null || !TryGetHeadPose(out Vector3 headPosition, out Quaternion headRotation))
            {
                if (!warnedNoHead)
                {
                    Debug.LogWarning($"{Tag} {node} no HMD pose; using raw tracking-space ray");
                    warnedNoHead = true;
                }
                return;
            }
            Quaternion toHead = Quaternion.Inverse(headRotation);
            position = camera.transform.TransformPoint(toHead * (position - headPosition));
            orientation = camera.transform.rotation * (toHead * orientation);
        }

        private static bool TryGetHeadPose(out Vector3 position, out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            var head = InputDevices.GetDeviceAtXRNode(XRNode.CenterEye);
            if (head.isValid &&
                head.TryGetFeatureValue(CommonUsages.centerEyePosition, out position) &&
                head.TryGetFeatureValue(CommonUsages.centerEyeRotation, out rotation))
                return true;
            head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            return head.isValid &
                   head.TryGetFeatureValue(CommonUsages.devicePosition, out position) &
                   head.TryGetFeatureValue(CommonUsages.deviceRotation, out rotation);
        }

        private static readonly RaycastHit[] physicsHits = new RaycastHit[16];

        /// Nearest collider closer than maxDistance whose object (or a parent)
        /// handles clicks; colliders without a click handler are ignored.
        private static bool TryPhysicsTarget(Ray ray, float maxDistance, out RaycastHit best)
        {
            best = default;
            int count = Physics.RaycastNonAlloc(ray, physicsHits, maxDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                var hit = physicsHits[i];
                if (hit.collider == null || (found && hit.distance >= best.distance)) continue;
                if (ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit.collider.gameObject) == null) continue;
                best = hit;
                found = true;
            }
            return found;
        }

        private static bool IsPressed(InputDevice device)
        {
            if (device.TryGetFeatureValue(CommonUsages.triggerButton, out bool trigger) && trigger) return true;
            if (device.TryGetFeatureValue(CommonUsages.trigger, out float axis) && axis > 0.6f) return true;
            return device.TryGetFeatureValue(CommonUsages.primaryButton, out bool primary) && primary;
        }

        // The raycast usually hits a button's TMP label while the UI handlers live
        // on the Button itself, so resolve handlers up the hierarchy the same way
        // Unity's StandaloneInputModule does.
        private void SetHover(GameObject target)
        {
            hovered = target;
            var handler = target != null ? ExecuteEvents.GetEventHandler<IPointerEnterHandler>(target) : null;
            if (handler == hoverHandler) return;
            if (hoverHandler != null) ExecuteEvents.Execute(hoverHandler, pointer, ExecuteEvents.pointerExitHandler);
            hoverHandler = handler;
            pointer.pointerEnter = handler;
            if (handler != null) ExecuteEvents.Execute(handler, pointer, ExecuteEvents.pointerEnterHandler);
        }

        private void Press()
        {
            LastPressTime = Time.unscaledTime;
            if (hovered == null)
            {
                Debug.Log($"{Tag} {node} trigger pressed, no UI under the ray");
                return;
            }
            pointer.eligibleForClick = true;
            pointer.pressPosition = pointer.position;
            pointer.pointerPressRaycast = pointer.pointerCurrentRaycast;
            pointer.rawPointerPress = hovered;
            pressHandler = ExecuteEvents.ExecuteHierarchy(hovered, pointer, ExecuteEvents.pointerDownHandler);
            clickHandler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hovered);
            pointer.pointerPress = pressHandler != null ? pressHandler : clickHandler;
            Debug.Log($"{Tag} {node} press hit={Name(hovered)} down={Name(pressHandler)} click={Name(clickHandler)}");
        }

        private void Release()
        {
            if (pressHandler != null) ExecuteEvents.Execute(pressHandler, pointer, ExecuteEvents.pointerUpHandler);
            var releaseHandler = hovered != null ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hovered) : null;
            if (clickHandler != null && clickHandler == releaseHandler && pointer.eligibleForClick)
            {
                ExecuteEvents.Execute(clickHandler, pointer, ExecuteEvents.pointerClickHandler);
                Debug.Log($"{Tag} {node} click -> {Name(clickHandler)}");
            }
            else if (clickHandler != null)
            {
                Debug.Log($"{Tag} {node} released away from {Name(clickHandler)}, no click");
            }
            ClearPress();
        }

        private void CancelPress()
        {
            if (pressHandler != null) ExecuteEvents.Execute(pressHandler, pointer, ExecuteEvents.pointerUpHandler);
            ClearPress();
        }

        private void ClearPress()
        {
            pressHandler = null;
            clickHandler = null;
            pointer.pointerPress = null;
            pointer.rawPointerPress = null;
            pointer.eligibleForClick = false;
        }

        private static string Name(GameObject go) => go != null ? go.name : "none";
    }
}
