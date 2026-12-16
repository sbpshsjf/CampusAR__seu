using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class MouseClickToPlay : MonoBehaviour
{
    public Collider targetCollider;       // 拖你要点的按钮Collider（或一个Cube）
    void Update()
    {
        if (Input.GetMouseButtonDown(0))
        {
            var ray = Camera.main.ScreenPointToRay(Input.mousePosition);
            if (Physics.Raycast(ray, out var hit, 10f))
            {
                if (hit.collider == targetCollider)
                {
                    if (NarrationManager.Instance != null)
                    {
                        NarrationManager.Instance.Play();
                    }
                }
            }
        }
    }
}
