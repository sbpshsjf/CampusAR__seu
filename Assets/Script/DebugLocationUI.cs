using UnityEngine;
using TMPro;

public class DebugLocationUI : MonoBehaviour
{
    private string lastLandmarkName = string.Empty;

    public TMP_Text textUI;

private void Update()
    {
        if (textUI == null)
        {
            Debug.LogWarning("DebugLocationUI: textUI is not assigned in Inspector.");
            return;
        }

        string landmarkName = AppContext.I != null ? AppContext.I.CurrentLandmarkName : string.Empty;
        if (string.IsNullOrEmpty(landmarkName))
        {
            textUI.text = string.Empty;
            lastLandmarkName = string.Empty;
            return;
        }

        textUI.text = "当前地点：" + landmarkName;
        if (!string.Equals(lastLandmarkName, landmarkName, System.StringComparison.Ordinal))
        {
            lastLandmarkName = landmarkName;
            GuideQuizFeedback.Pulse(textUI.gameObject, true);
        }
    }
}