using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

/// Explicit bridge for the Native Vuforia Engine host.
/// It is intentionally not auto-started: the project still contains the
/// Managed Vuforia stack and both engines must not be started concurrently.
public sealed class PicoVuforiaNativeHost : MonoBehaviour
{
    [DllImport("PicoVuforiaHost", EntryPoint = "picoVuforiaNativeStart")]
    private static extern int NativeStart(string licenseKey, string driverName, string databasePath, IntPtr activity);

    [DllImport("PicoVuforiaHost", EntryPoint = "picoVuforiaGetLatestTarget")]
    private static extern int GetLatestTarget(StringBuilder name, int nameCapacity, out int poseStatus, out int statusInfo);

    [DllImport("PicoVuforiaHost", EntryPoint = "picoVuforiaNativeStop")]
    private static extern void NativeStop();

    // Keep this serialized field in both Editor and Player assemblies so Unity's
    // script layout remains identical during Android build serialization.
    [SerializeField] private string driverName = "libPicoVuforiaDriver.so";
    private bool started;

    public int StartNative(string licenseKey, string databasePath)
    {
        if (started) return 0;
        if (string.IsNullOrWhiteSpace(licenseKey))
        {
            Debug.LogError("[PicoVuforiaNative] license key is empty");
            return -1;
        }

#if !UNITY_ANDROID || UNITY_EDITOR
        Debug.LogWarning("[PicoVuforiaNative] NativeStart skipped outside Android device runtime.");
        return -3;
#else
        Debug.Log($"[PicoVuforiaNative] Calling NativeStart driver={driverName}");
        try
        {
            using var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
            if (activity == null)
            {
                Debug.LogError("[PicoVuforiaNative] Unity currentActivity is null.");
                return -4;
            }

            var result = NativeStart(licenseKey, driverName, databasePath, activity.GetRawObject());
            started = result == 1;
            Debug.Log($"[PicoVuforiaNative] NativeStart result={result}");
            return result;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[PicoVuforiaNative] NativeStart exception: {ex}");
            return -2;
        }
#endif
    }

    public bool TryGetLatestTarget(out string targetName, out int poseStatus, out int statusInfo)
    {
        poseStatus = 0;
        statusInfo = 0;
        var name = new StringBuilder(256);
        bool found = started && GetLatestTarget(name, name.Capacity, out poseStatus, out statusInfo) == 1;
        targetName = found ? name.ToString() : string.Empty;
        return found;
    }

    public void StopNative()
    {
        if (!started) return;
        NativeStop();
        started = false;
        Debug.Log("[PicoVuforiaNative] NativeStop complete");
    }

    private void OnDestroy() => StopNative();
}
