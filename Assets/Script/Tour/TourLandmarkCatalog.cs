using System;
using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 地标标题牌的文字（任务 6）：地标名、年代、一句话简介，以及标题牌最后一行"怎样看完整介绍"的提示。
    /// 由编辑器菜单 SRTP/内容/套用地标标题牌与识别反馈 按 ApplyLandmarkContent.Texts 写入；
    /// 标题牌预制体的文字和"地标详情"面板的年代行都取自这里。
    /// 文字只摘自用户确认过的讲解稿（任务 5），2026-10-03 由用户确认。
    /// </summary>
    [CreateAssetMenu(menuName = "SRTP/Tour Landmark Catalog", fileName = "TourLandmarkCatalog")]
    public sealed class TourLandmarkCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public string locationId;
            public string landmarkName;
            public string era;
            [Tooltip("一句话简介；可以用换行控制断行")]
            [TextArea] public string intro;
        }

        [Tooltip("标题牌最后一行的提示：完整介绍从哪里打开")]
        public string detailHint = "完整介绍：菜单「详情」";
        public Entry[] entries = new Entry[0];

        public Entry Find(string locationId)
        {
            if (string.IsNullOrEmpty(locationId) || entries == null) return null;
            foreach (var entry in entries)
                if (entry != null && entry.locationId == locationId) return entry;
            return null;
        }
    }
}
