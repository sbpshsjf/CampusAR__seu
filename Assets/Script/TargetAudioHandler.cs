using UnityEngine;
using Vuforia;
using System.Collections;
using TMPro; // TextMeshPro namespace

[RequireComponent(typeof(ObserverBehaviour))]
public class TargetAudioHandler : MonoBehaviour
{
    private ObserverBehaviour observerBehaviour;
    private AudioSource audioSource;
    private TextMeshPro textMeshPro; // 对应 TextMeshPro (3D) 组件

    // 延迟播放秒数（可在 Inspector 修改）
    public float playDelay = 2f;

    void Awake()
    {
        // 缓存组件
        observerBehaviour = GetComponent<ObserverBehaviour>();
        audioSource = GetComponentInChildren<AudioSource>();
        textMeshPro = GetComponentInChildren<TextMeshPro>();

        // 订阅事件（ObserverBehaviour 在新版 Vuforia 中提供 OnTargetStatusChanged）
        if (observerBehaviour != null)
        {
            observerBehaviour.OnTargetStatusChanged += OnObserverStatusChanged;
        }

        // 初始隐藏文字（如果存在）
        if (textMeshPro != null)
            textMeshPro.gameObject.SetActive(false);
    }

    void OnDestroy()
    {
        // 注销事件，避免内存泄漏
        if (observerBehaviour != null)
            observerBehaviour.OnTargetStatusChanged -= OnObserverStatusChanged;
    }

    // 事件处理方法：当目标状态改变时被调用
    private void OnObserverStatusChanged(ObserverBehaviour behaviour, TargetStatus status)
    {
        var s = status.Status;

        // ✅新版判断：TRACKED 或 LIMITED 表示识别中或部分识别
        if (s == Status.TRACKED || s == Status.LIMITED)
        {
            Debug.Log($"{name} - Target found with status {s}");

            if (textMeshPro != null)
                textMeshPro.gameObject.SetActive(true);

            if (audioSource != null)
            {
                if (!audioSource.isPlaying)
                    StartCoroutine(PlayAudioWithDelay(playDelay));
            }
        }
        else
        {
            // 识别丢失或无姿态时停止/隐藏
            Debug.Log($"{name} - Target lost / status {s}");

            if (audioSource != null && audioSource.isPlaying)
                audioSource.Stop();

            if (textMeshPro != null)
                textMeshPro.gameObject.SetActive(false);
        }
    }

    private IEnumerator PlayAudioWithDelay(float delay)
    {
        yield return new WaitForSeconds(delay);

        // 再次确认目标仍然被追踪（避免延迟后仍播放）
        if (observerBehaviour != null)
        {
            var currentStatus = observerBehaviour.TargetStatus.Status;
            if (currentStatus == Status.TRACKED || currentStatus == Status.LIMITED)
            {
                if (audioSource != null)
                    audioSource.Play();
            }
        }
    }
}
