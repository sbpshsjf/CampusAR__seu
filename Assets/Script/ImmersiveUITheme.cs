using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Adds a small, playful press response to buttons styled by the editor tool.
/// Visual colors are serialized into the scene by ApplyImmersiveUITheme.
/// </summary>
public sealed class ImmersiveUIButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    private Vector3 initialScale;

    private void Awake() => initialScale = transform.localScale;
    public void OnPointerEnter(PointerEventData eventData) => SetScale(1.045f);
    public void OnPointerExit(PointerEventData eventData) => SetScale(1f);
    public void OnPointerDown(PointerEventData eventData) => SetScale(.94f);
    public void OnPointerUp(PointerEventData eventData) => SetScale(1.02f);

    private void SetScale(float factor) => transform.localScale = initialScale * factor;
}
