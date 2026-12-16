using System;
using UnityEngine;

public sealed class GuideAvatarController : MonoBehaviour
{
    public static GuideAvatarController Instance { get; private set; }

    /// <summary>
    /// 任务 7：全场景共用的数字人（AvatarRig）的 Animator，由 SRTP.Tour.AvatarPresenter 设置。
    /// 不为空时，识别到任何目标都驱动它，不再到目标下面找 Character1（旧的副本已停用）；为空时行为与原来相同。
    /// </summary>
    public static Animator SharedAnimator { get; set; }

    private Animator currentAnimator;
    private Transform currentTarget;
    private float clearAt;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (Instance != null)
            return;

        var go = new GameObject("Guide Avatar Controller");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<GuideAvatarController>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
    }

    public static void OnLocationFound(string locationId, string landmarkName, Transform target)
    {
        if (Instance == null) return;
        Instance.SetTarget(target);
        Instance.EnterIdleState();
        Instance.Trigger("Wave");
        Instance.clearAt = Time.unscaledTime + 2.45f;
        Debug.LogFormat("[GuideAvatar] Location found: {0} ({1})", landmarkName, locationId);
    }

    public static void OnLocationLost(Transform target)
    {
        if (Instance == null || Instance.currentTarget != target) return;
        Instance.ResetTriggers();
        Instance.currentTarget = null;
        Instance.currentAnimator = null;
        Instance.clearAt = 0f;
    }

    public static void OnNarrationStarted()
    {
        if (Instance == null) return;
        Instance.EnterIdleState();
        Instance.Trigger("Wave");
        Instance.clearAt = Time.unscaledTime + 2.45f;
    }

    public static void OnQaStarted()
    {
        if (Instance == null) return;
        Instance.EnterIdleState();
        Instance.Trigger("Pickup");
        Instance.clearAt = Time.unscaledTime + 2.0f;
    }

    public static void OnQuizStarted()
    {
        if (Instance == null) return;
        Instance.EnterIdleState();
        Instance.Trigger("Wave");
        Instance.clearAt = Time.unscaledTime + 2.45f;
    }

    public static void OnQuizAnswer(bool correct)
    {
        if (Instance == null) return;
        Instance.EnterIdleState();
        Instance.Trigger(correct ? "Win" : "Pickup");
        Instance.clearAt = Time.unscaledTime + (correct ? 3.6f : 2.0f);
    }

    public static void OnQuizCompleted(int correct, int total)
    {
        if (Instance == null) return;
        Instance.EnterIdleState();
        bool perfect = total > 0 && correct == total;
        Instance.Trigger(perfect ? "Win" : "Pickup");
        Instance.clearAt = Time.unscaledTime + (perfect ? 3.6f : 2.0f);
    }

    private void Update()
    {
        if (currentAnimator == null || !currentAnimator.isActiveAndEnabled)
            return;

        if (clearAt > 0f && Time.unscaledTime >= clearAt)
        {
            ResetTriggers();
            clearAt = 0f;
        }
    }

    private void SetTarget(Transform target)
    {
        currentTarget = target;
        currentAnimator = null;

        if (SharedAnimator != null && SharedAnimator.runtimeAnimatorController != null)
        {
            currentAnimator = SharedAnimator;
            return;
        }

        if (target != null)
        {
            var animators = target.GetComponentsInChildren<Animator>(true);
            foreach (var animator in animators)
            {
                if (animator != null && animator.runtimeAnimatorController != null)
                {
                    currentAnimator = animator;
                    break;
                }
            }
        }

        if (currentAnimator == null)
        {
            foreach (var animator in FindObjectsOfType<Animator>(true))
            {
                if (animator != null && animator.runtimeAnimatorController != null &&
                    animator.gameObject.name == "Character1")
                {
                    currentAnimator = animator;
                    break;
                }
            }
        }

        if (currentAnimator == null)
            Debug.LogWarning("[GuideAvatar] No animated Character1 found under the tracked target.");
    }

    private void EnterIdleState()
    {
        if (currentAnimator == null || !currentAnimator.isActiveAndEnabled)
            return;

        SetBoolIfPresent("Grounded", true);
        SetFloatIfPresent("MoveSpeed", 0f);

        int movementHash = Animator.StringToHash("Movement");
        if (currentAnimator.HasState(0, movementHash))
            currentAnimator.CrossFadeInFixedTime(movementHash, 0.18f, 0, 0f);
    }

    private void SetBoolIfPresent(string parameterName, bool value)
    {
        if (currentAnimator == null) return;

        foreach (var parameter in currentAnimator.parameters)
        {
            if (parameter.type == AnimatorControllerParameterType.Bool &&
                parameter.name == parameterName)
            {
                currentAnimator.SetBool(parameterName, value);
                return;
            }
        }
    }

    private void SetFloatIfPresent(string parameterName, float value)
    {
        if (currentAnimator == null) return;

        foreach (var parameter in currentAnimator.parameters)
        {
            if (parameter.type == AnimatorControllerParameterType.Float &&
                parameter.name == parameterName)
            {
                currentAnimator.SetFloat(parameterName, value);
                return;
            }
        }
    }


    private void Trigger(string triggerName)
    {
        if (currentAnimator == null || !currentAnimator.isActiveAndEnabled)
            return;

        ResetTriggers();
        foreach (var parameter in currentAnimator.parameters)
        {
            if (parameter.type == AnimatorControllerParameterType.Trigger &&
                parameter.name == triggerName)
            {
                currentAnimator.SetTrigger(triggerName);
                return;
            }
        }

        Debug.LogWarningFormat("[GuideAvatar] Animator parameter not found: {0}", triggerName);
    }

    private void ResetTriggers()
    {
        if (currentAnimator == null) return;

        foreach (var parameter in currentAnimator.parameters)
        {
            if (parameter.type == AnimatorControllerParameterType.Trigger)
                currentAnimator.ResetTrigger(parameter.name);
        }
    }
}
