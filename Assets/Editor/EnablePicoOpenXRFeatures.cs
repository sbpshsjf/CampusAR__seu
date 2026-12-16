#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

public static class EnablePicoOpenXRFeatures
{
    [MenuItem("SRTP/Configure PICO OpenXR Passthrough and Controllers")]
    public static void Configure()
    {
        var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        if (settings == null) { Debug.LogError("PICO OpenXR Android settings not found."); return; }
        int changed = 0;
        foreach (var feature in settings.GetFeatures<OpenXRFeature>())
        {
            string n = feature.GetType().Name;
            if (n == "PICOFeature" || n == "PassthroughFeature" || n == "PICO4ControllerProfile")
            {
                if (!feature.enabled) { feature.enabled = true; changed++; }
                EditorUtility.SetDirty(feature);
                Debug.Log("[SRTP] Enabled OpenXR feature: " + n);
            }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[SRTP] PICO OpenXR configuration complete. Changed: " + changed);
    }
}
#endif
