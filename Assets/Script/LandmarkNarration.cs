using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

public class LandmarkNarration : MonoBehaviour
{
    [Header("地标信息")]

    [Tooltip("Unity 界面中展示的地标中文名称，例如：大礼堂")]
    public string landmarkName = "";

    [Tooltip("后端知识库的地标标识，用于 QA 请求中的 location_id，例如：seu_dlt_01")]
    public string locationId = "";

    [Header("讲解内容")]
    public AudioClip narrationClip;

    [TextArea]
    public string narrationText;

    [Tooltip("识别到就自动播放？不想自动播就关掉，靠语音命令“播放讲解”触发")]
    public bool autoPlayOnFound = false;

    [Header("Media")]
    public VideoClip videoClip;

    [Header("Navigation")]
    public Transform navigationPoint;
}