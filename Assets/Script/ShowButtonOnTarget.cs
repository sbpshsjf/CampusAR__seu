using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Vuforia;

public class ShowButtonOnTarget : MonoBehaviour
{
    public GameObject uiRoot; // 这里拖 Canvas 或按钮根物体

    private ObserverBehaviour observer;

    private void Awake()
    {
        observer = GetComponent<ObserverBehaviour>();
    }

    private void OnEnable()
    {
        if (observer != null)
            observer.OnTargetStatusChanged += OnTargetStatusChanged;
    }

    private void OnDisable()
    {
        if (observer != null)
            observer.OnTargetStatusChanged -= OnTargetStatusChanged;
    }

    private void OnTargetStatusChanged(ObserverBehaviour behaviour, TargetStatus status)
    {
        bool found = status.Status == Status.TRACKED ||
                     status.Status == Status.EXTENDED_TRACKED;

        if (uiRoot != null)
            uiRoot.SetActive(found);
    }
}
