using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Microsoft.MixedReality.Toolkit;
using Microsoft.MixedReality.Toolkit.Input;

public class NarrationSpeechController : MonoBehaviour, IMixedRealitySpeechHandler
{
    [Tooltip("是否允许语音控制（可在识别到地标时开启，丢失地标时关闭）")]
    public bool speechEnabled = true;

    [Header("Debug")]
    public bool logRecognizedKeyword = true;

    private void OnEnable()
    {
        // 注册语音事件处理器
        CoreServices.InputSystem?.RegisterHandler<IMixedRealitySpeechHandler>(this);
    }

    private void OnDisable()
    {
        CoreServices.InputSystem?.UnregisterHandler<IMixedRealitySpeechHandler>(this);
    }

    public void OnSpeechKeywordRecognized(SpeechEventData eventData)
    {
        if (!speechEnabled) return;

        string keyword = eventData.Command.Keyword;

        if (logRecognizedKeyword)
            Debug.Log($"[Speech] Recognized Keyword: {keyword}");

        // 先确保 NarrationManager 存在
        if (NarrationManager.Instance == null)
        {
            Debug.LogWarning("[Speech] NarrationManager.Instance is null. Please add NarrationManager to scene.");
            return;
        }

        switch (keyword)
        {
            case "播放讲解":
                if (NarrationManager.Instance.audioSource == null || NarrationManager.Instance.audioSource.clip == null)
                {
                    Debug.LogWarning("[Speech] No clip set yet. Scan a target first.");
                    return;
                }
                NarrationManager.Instance.Play();
                Debug.Log("[Speech] -> NarrationManager.Play()");
                break;

            case "暂停讲解":
                NarrationManager.Instance.Pause();
                Debug.Log("[Speech] -> NarrationManager.Pause()");
                break;

            case "继续讲解":
                NarrationManager.Instance.Resume();
                Debug.Log("[Speech] -> NarrationManager.Resume()");
                break;

            case "重播":
                NarrationManager.Instance.Restart();
                break;

            case "下一段":
                // 你后面做章节/段落时再实现
                Debug.Log("[Speech] Next narration requested (not implemented).");
                break;

            default:
                break;
        }
    }
}
