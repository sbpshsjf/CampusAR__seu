using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed class GuideQuizFeedback : MonoBehaviour
{
    private static GuideQuizFeedback instance;

    // 同一个物体上可能同时有几次脉冲（例如识别到地标时，地点文字会被两个脚本各触发一次）。
    // 后开始的那次如果把"放大到一半"的缩放当成原始值，结束时就会停在放大的状态，越积越大。
    // 所以按物体记下第一次脉冲开始前的缩放，所有重叠的脉冲都以它为准。
    private sealed class PulseState { public Vector3 scale; public int running; }
    private static readonly Dictionary<Transform, PulseState> pulsing = new Dictionary<Transform, PulseState>();

public static void Pulse(GameObject target, bool positive)
    {
        if (target == null)
            return;

        EnsureInstance().StartCoroutine(PulseRoutine(target.transform, positive));
    }

public static void PulseByName(params string[] objectNames)
    {
        if (objectNames == null)
            return;

        foreach (string objectName in objectNames)
        {
            if (string.IsNullOrEmpty(objectName))
                continue;

            var target = GameObject.Find(objectName);
            if (target != null)
            {
                Pulse(target, true);
                return;
            }
        }
    }


    private static GuideQuizFeedback EnsureInstance()
    {
        if (instance != null)
            return instance;

        var go = new GameObject("Guide Quiz Feedback");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<GuideQuizFeedback>();
        return instance;
    }

    private static IEnumerator PulseRoutine(Transform target, bool positive)
    {
        if (target == null)
            yield break;

        PulseState state;
        if (!pulsing.TryGetValue(target, out state))
        {
            state = new PulseState { scale = target.localScale };
            pulsing[target] = state;
        }
        state.running++;
        Vector3 originalScale = state.scale;
        float duration = positive ? 0.36f : 0.28f;
        float amplitude = positive ? 0.10f : 0.06f;
        float elapsed = 0f;

        while (elapsed < duration && target != null)
        {
            elapsed += Time.unscaledDeltaTime;
            float normalized = Mathf.Clamp01(elapsed / duration);
            float wave = Mathf.Sin(normalized * Mathf.PI);
            target.localScale = originalScale * (1f + amplitude * wave);
            yield return null;
        }

        if (target != null)
            target.localScale = originalScale;

        state.running--;
        if (state.running <= 0)
            pulsing.Remove(target);
    }
}
