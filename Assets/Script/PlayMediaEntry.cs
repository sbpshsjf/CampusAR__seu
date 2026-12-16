using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;
public class PlayMediaEntry : MonoBehaviour
{
    public GameObject playMediaPanel;   // “播放影像”按钮所在面板
    public GameObject videoPanel;       // 播放视频的UI面板
    public VideoPlayer videoPlayer;     // VideoPlayer组件

    private LandmarkNarration currentData;

    /// <summary>最近一次识别到的地标数据（只读）。导航栏用它判断当前地标有没有视频。</summary>
    public LandmarkNarration CurrentData { get { return currentData; } }

    public void SetCurrentData(LandmarkNarration data)
    {
        currentData = data;
    }

public void ShowPlayButton()
    {
        if (playMediaPanel != null)
        {
            playMediaPanel.SetActive(true);
            GuideQuizFeedback.Pulse(playMediaPanel, true);
        }
    }

    public void HidePlayButton()
    {
        if (playMediaPanel != null)
            playMediaPanel.SetActive(false);
    }

public void OnPlayMediaClicked()
    {
        if (currentData == null)
        {
            Debug.LogWarning("[PlayMedia] currentData is null.");
            return;
        }

        if (currentData.videoClip == null)
        {
            Debug.LogWarning("[PlayMedia] No video clip assigned for " + currentData.landmarkName);
            return;
        }

        if (videoPlayer == null)
        {
            Debug.LogWarning("[PlayMedia] VideoPlayer is null.");
            return;
        }

        if (videoPanel != null)
            videoPanel.SetActive(true);

        videoPlayer.clip = currentData.videoClip;
        videoPlayer.Play();
        GuideQuizFeedback.Pulse(videoPanel != null ? videoPanel : playMediaPanel, true);

        Debug.Log("[PlayMedia] Playing video for " + currentData.landmarkName);
    }

    public void CloseVideo()
    {
        if (videoPlayer != null)
            videoPlayer.Stop();

        if (videoPanel != null)
            videoPanel.SetActive(false);
    }
}