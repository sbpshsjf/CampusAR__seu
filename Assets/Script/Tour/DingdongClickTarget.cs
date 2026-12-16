using UnityEngine;
using UnityEngine.EventSystems;

namespace SRTP.Tour
{
    /// <summary>
    /// 叮东身上的点击区（2026-10-24，由 DingdongInteraction 在运行时加上，和一个触发器 BoxCollider 在同一物体上）。
    /// 头显：PicoRuntimeBridge 的手柄射线打到带点击处理的碰撞体时发 pointerClick；编辑器：鼠标点（OnMouseUpAsButton）。
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DingdongClickTarget : MonoBehaviour, IPointerClickHandler
    {
        public DingdongInteraction owner;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (owner != null) owner.Pet();
        }

        void OnMouseUpAsButton()
        {
            if (owner != null) owner.Pet();
        }
    }
}
