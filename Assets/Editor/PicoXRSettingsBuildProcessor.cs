using Unity.XR.PXR;
using UnityEditor.XR.Management;

/// Registers the project PICO XR settings as a preloaded asset during builds.
/// This keeps the settings available to the native display when using a PICO
/// package whose Editor build processor has been omitted. XRBuildHelper
/// manages and cleans up the same settings asset when both helpers run.
public sealed class PicoXRSettingsBuildProcessor : XRBuildHelper<PXR_Settings>
{
    public override string BuildSettingsKey => "Unity.XR.PXR.Settings";
}
