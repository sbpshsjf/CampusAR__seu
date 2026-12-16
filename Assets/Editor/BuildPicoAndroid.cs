using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildPicoAndroid
{
    internal static string OutputDirectory =>
        Path.Combine(Path.GetDirectoryName(Application.dataPath), "Builds");

    [MenuItem("SRTP/Build Pico Android APK")]
    public static void Build()
    {
        var outputDirectory = OutputDirectory;
        Directory.CreateDirectory(outputDirectory);
        var outputPath = Path.Combine(outputDirectory, "srtp_pico_xr_pxrloader_vst_alpha.apk");
        // PICO passthrough is composited behind Unity's eye buffer. The eye
        // buffer must retain the camera clear alpha (0), otherwise Unity
        // submits an opaque black rectangle even though VST is running.
        PlayerSettings.preserveFramebufferAlpha = true;
        AssetDatabase.SaveAssets();
        var scenes = System.Array.FindAll(EditorBuildSettings.scenes, scene => scene.enabled);
        var report = BuildPipeline.BuildPlayer(scenes, outputPath, BuildTarget.Android, BuildOptions.None);
        Debug.Log($"Pico Android build result: {report.summary.result}; APK: {outputPath}; errors: {report.summary.totalErrors}; PreserveFramebufferAlpha={PlayerSettings.preserveFramebufferAlpha}");
        if (report.summary.result != BuildResult.Succeeded)
            throw new System.Exception("Pico Android build failed: " + report.summary.result);
    }
}
