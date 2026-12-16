using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Vuforia;

public class LockButtonOnTarget : MonoBehaviour
{
    public Transform buttonRoot;          // 拖 UIRoot 或按钮根物体（已在场景根节点）
    public Vector3 localOffset = new Vector3(0, 0.1f, 0.15f); // 按钮相对目标偏移
    public bool faceCamera = true;        // 让按钮朝向相机，方便点击

    private ObserverBehaviour observer;
    private bool locked = false;

    void Awake()
    {
        observer = GetComponent<ObserverBehaviour>();
        if (buttonRoot != null) buttonRoot.gameObject.SetActive(false);
    }

    void OnEnable()
    {
        if (observer != null)
            observer.OnTargetStatusChanged += OnStatusChanged;
    }

    void OnDisable()
    {
        if (observer != null)
            observer.OnTargetStatusChanged -= OnStatusChanged;
    }

    void OnStatusChanged(ObserverBehaviour b, TargetStatus s)
    {
        bool found = s.Status == Status.TRACKED || s.Status == Status.EXTENDED_TRACKED;

        if (found && !locked && buttonRoot != null)
        {
            // 只锁一次：把按钮放到目标附近，但不再跟随抖动
            var worldPos = transform.TransformPoint(localOffset);
            buttonRoot.position = worldPos;

            if (faceCamera && Camera.main != null)
            {
                Vector3 dir = (buttonRoot.position - Camera.main.transform.position).normalized;
                buttonRoot.rotation = Quaternion.LookRotation(dir, Vector3.up);
            }

            buttonRoot.gameObject.SetActive(true);
            locked = true;

            Debug.Log("按钮已锁定到目标附近（不再跟随抖动）");
        }

        // 可选：目标丢失时隐藏按钮
        // if (!found && buttonRoot != null) buttonRoot.gameObject.SetActive(false);
    }
}
