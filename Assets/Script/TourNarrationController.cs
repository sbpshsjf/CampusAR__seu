using System.Collections;
using System.Collections.Generic;
using UnityEngine;
public class NarrationController : MonoBehaviour
{
    public AudioSource audioSource;

    public void Play()
    {
        Debug.Log(">>> Play() 被调用了 <<<");
        if (audioSource == null)
        {
            Debug.LogError("AudioSource 没绑定");
            return;
        }
        if (!audioSource.enabled)
        {
            Debug.LogError("AudioSource 组件被禁用（Inspector 里没勾选）");
            return;
        }
        if (!audioSource.gameObject.activeInHierarchy)
        {
            Debug.LogError("AudioSource 所在物体未激活（可能被 SetActive(false) 了）");
            return;
        }

        audioSource.Play();
        Debug.Log("播放讲解");
    }

    public void Stop()
    {
        if (audioSource != null) audioSource.Stop();
    }
}
