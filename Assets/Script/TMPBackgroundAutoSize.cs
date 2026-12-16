using TMPro;
using UnityEngine;

[ExecuteAlways]
public class TMPBackgroundAutoSize : MonoBehaviour
{
    public RectTransform backgroundRect;   // 背景面板 TextCard
    public TextMeshProUGUI contentText;    // TMP文字

    public float paddingLeft = 30f;
    public float paddingRight = 30f;
    public float paddingTop = 20f;
    public float paddingBottom = 20f;

    public float minHeight = 120f;         // 最小高度
    public float maxHeight = 1000f;        // 最大高度，可按需改

    private void LateUpdate()
    {
        if (backgroundRect == null || contentText == null) return;

        // 强制刷新 TMP 的排版数据
        contentText.ForceMeshUpdate();

        // 当前文本区域可用宽度 = 背景宽度 - 左右边距
        float availableWidth = backgroundRect.rect.width - paddingLeft - paddingRight;
        if (availableWidth < 0) availableWidth = 0;

        // 计算在这个宽度下，文本实际需要的高度
        Vector2 preferredSize = contentText.GetPreferredValues(contentText.text, availableWidth, 0);

        float targetHeight = preferredSize.y + paddingTop + paddingBottom;
        targetHeight = Mathf.Clamp(targetHeight, minHeight, maxHeight);

        // 改背景高度
        backgroundRect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, targetHeight);

        // 让文本区域始终贴合背景内部边距
        contentText.rectTransform.offsetMin = new Vector2(paddingLeft, paddingBottom);
        contentText.rectTransform.offsetMax = new Vector2(-paddingRight, -paddingTop);
    }
}
