using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;
using Vuforia;

/// Drives the scene's Vuforia ImageTargets from the native PICO/Vuforia engine.
/// On PICO the managed Vuforia engine is never started (the native engine owns
/// the RGB camera), so ObserverBehaviour never changes status or pose by itself
/// and every tour script listening to it (DefaultObserverEventHandler,
/// VuforiaTargetNarrationBinder, ShowButtonOnTarget, ...) stays idle. This
/// component copies the native results onto those ObserverBehaviours: it places
/// each target in Unity world space and raises the standard status change, so
/// the existing tour logic runs unchanged. Logs use the [PicoTargetDriver] tag.
public sealed class PicoNativeTargetDriver : MonoBehaviour
{
    [DllImport("PicoVuforiaHost", EntryPoint = "picoVuforiaGetTargetPose")]
    private static extern int GetTargetPose(string name, out int poseStatus, out int statusInfo,
        [Out] float[] pose16, out long frameTimestamp, out ulong updates);

    [DllImport("PicoVuforiaHost", EntryPoint = "picoVuforiaSetTargetWidth")]
    private static extern int SetTargetWidth(string name, float widthMeters);

    private const string Tag = "[PicoTargetDriver]";
    private const int PoseTracked = 3;
    private const int PoseExtendedTracked = 4;
    // Optional per-target physical widths (lines "door8=0.25"), for tuning on a
    // device without rebuilding. Defaults come from the ImageTarget sizes.
    private const string WidthOverrideFile = "pico_target_widths.txt";

    // Left RGB camera relative to the eye centre in Unity head space (from
    // PXR_CameraImage extrinsics: 3.25 cm left, 6.86 cm in front).
    public Vector3 cameraOffset = new Vector3(-0.0325f, -0.0019f, 0.0686f);
    [Tooltip("Seconds a target stays EXTENDED_TRACKED (world-locked, content visible) after it leaves the camera view.")]
    public float holdSeconds = 3f;
    [Range(0.05f, 1f)] public float smoothing = 0.3f;

    private sealed class Target
    {
        public string Name;
        public readonly List<ObserverBehaviour> Observers = new List<ObserverBehaviour>();
        public ulong LastUpdates;
        public bool HasPose;
        public Vector3 Position;
        public Quaternion Rotation;
        public float LastSeen = -1000f;
        public int Outliers;
        public Status Reported = Status.NO_POSE;
        public float NextPoseLog;
    }

    private readonly Dictionary<string, Target> targets = new Dictionary<string, Target>();
    private readonly float[] pose = new float[16];
    private MethodInfo setTargetStatus;

    private void Start()
    {
        setTargetStatus = typeof(ObserverBehaviour).GetMethod("SetTargetStatus",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (setTargetStatus == null)
        {
            Debug.LogError($"{Tag} ObserverBehaviour.SetTargetStatus not found; scene targets cannot be driven.");
            enabled = false;
            return;
        }

        foreach (var observer in FindObjectsOfType<ObserverBehaviour>())
        {
            if (string.IsNullOrEmpty(observer.TargetName)) continue;
            if (!targets.TryGetValue(observer.TargetName, out var target))
                targets[observer.TargetName] = target = new Target { Name = observer.TargetName };
            target.Observers.Add(observer);
        }

        var overrides = LoadWidthOverrides();
        foreach (var target in targets.Values)
        {
            var image = target.Observers[0] as ImageTargetBehaviour;
            float sceneWidth = image != null ? image.GetSize().x : 1f;
            float width = overrides.TryGetValue(target.Name, out float value) ? value : sceneWidth;
            int result = SetTargetWidth(target.Name, width);
            if (!Mathf.Approximately(width, sceneWidth) && sceneWidth > 0f)
                foreach (var observer in target.Observers)
                    observer.transform.localScale *= width / sceneWidth;
            Debug.Log($"{Tag} target={target.Name} objects={target.Observers.Count} widthMeters={width:0.###} (scene {sceneWidth:0.###}) nativeScaleResult={result}");
        }
    }

    private void LateUpdate()
    {
        var head = Camera.main != null ? Camera.main.transform : null;
        if (head == null) return;

        foreach (var target in targets.Values)
        {
            if (GetTargetPose(target.Name, out int poseStatus, out int statusInfo, pose, out _, out ulong updates) != 1)
                continue;

            bool tracked = poseStatus == PoseTracked || poseStatus == PoseExtendedTracked;
            if (tracked && updates != target.LastUpdates)
            {
                target.LastUpdates = updates;
                target.LastSeen = Time.time;
                ApplyPose(target, head);
            }

            Status desired = tracked ? Status.TRACKED
                : target.HasPose && Time.time - target.LastSeen < holdSeconds ? Status.EXTENDED_TRACKED
                : Status.NO_POSE;
            if (desired != target.Reported)
            {
                target.Reported = desired;
                var status = new TargetStatus(desired, desired == Status.NO_POSE ? StatusInfo.NOT_OBSERVED : StatusInfo.NORMAL);
                Debug.Log($"{Tag} {target.Name} -> {desired} native={poseStatus}/{statusInfo} world={target.Position:F3} " +
                          $"rot={target.Rotation.eulerAngles:F1} distance={Vector3.Distance(head.position, target.Position):0.00}m");
                foreach (var observer in target.Observers)
                    if (observer != null && observer.isActiveAndEnabled)
                        setTargetStatus.Invoke(observer, new object[] { status });
                if (desired == Status.NO_POSE) target.HasPose = false;
            }

            if (desired == Status.TRACKED && Time.time >= target.NextPoseLog)
            {
                target.NextPoseLog = Time.time + 2f;
                Debug.Log($"{Tag} {target.Name} tracking world={target.Position:F3} rot={target.Rotation.eulerAngles:F1} " +
                          $"distance={Vector3.Distance(head.position, target.Position):0.00}m updates={updates}");
            }
        }
    }

    // Native pose: column-major OpenGL matrix in the RGB camera frame
    // (x right, y up, z towards the viewer; image target in its XY plane with +Z
    // as the front normal). Unity ImageTarget convention: image in the XZ plane,
    // +Y front normal, +Z towards the image top; Unity camera looks along +Z.
    private void ApplyPose(Target target, Transform head)
    {
        Vector3 Flip(Vector3 v) => new Vector3(v.x, v.y, -v.z);
        Vector3 axisY = Flip(new Vector3(pose[8], pose[9], pose[10]));   // native +Z (normal)
        Vector3 axisZ = Flip(new Vector3(pose[4], pose[5], pose[6]));    // native +Y (image up)
        Vector3 cameraPosition = head.TransformPoint(cameraOffset);
        Vector3 position = cameraPosition + head.rotation * Flip(new Vector3(pose[12], pose[13], pose[14]));
        Quaternion rotation = head.rotation * Quaternion.LookRotation(axisZ, axisY);

        if (!target.HasPose || target.Reported == Status.NO_POSE)
        {
            target.Position = position;
            target.Rotation = rotation;
            target.HasPose = true;
            target.Outliers = 0;
        }
        else
        {
            float limit = Mathf.Max(0.25f, 0.2f * Vector3.Distance(cameraPosition, target.Position));
            if (Vector3.Distance(position, target.Position) > limit && ++target.Outliers < 5)
                return;
            target.Outliers = 0;
            target.Position = Vector3.Lerp(target.Position, position, smoothing);
            target.Rotation = Quaternion.Slerp(target.Rotation, rotation, smoothing);
        }

        foreach (var observer in target.Observers)
            if (observer != null)
                observer.transform.SetPositionAndRotation(target.Position, target.Rotation);
    }

    private static Dictionary<string, float> LoadWidthOverrides()
    {
        var result = new Dictionary<string, float>();
        string path = Path.Combine(Application.persistentDataPath, WidthOverrideFile);
        try
        {
            if (!File.Exists(path)) return result;
            foreach (string line in File.ReadAllLines(path))
            {
                string[] parts = line.Split('=');
                if (parts.Length == 2 && float.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out float width) && width > 0f)
                    result[parts[0].Trim()] = width;
            }
            Debug.Log($"{Tag} width overrides from {path}: {result.Count}");
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"{Tag} width override file unreadable: {ex.Message}");
        }
        return result;
    }
}
