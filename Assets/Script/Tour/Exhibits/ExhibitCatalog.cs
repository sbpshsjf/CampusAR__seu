using System;
using UnityEngine;

namespace SRTP.Tour.Exhibits
{
    /// <summary>
    /// 互动展品目录（2026-10-19）：地标 → 展品预制体、标题条文字、完成说明。由编辑器工具 BuildExhibits 写入。
    /// 说明文字只用项目资料里已有的说法，contentStatus 标「草稿·待审核」，和起始问题一起交老师审阅（不在界面显示）。
    /// </summary>
    [CreateAssetMenu(menuName = "SRTP/Exhibit Catalog")]
    public sealed class ExhibitCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public string locationId;
            public string title;
            [TextArea] public string caption;
            public string contentStatus;
            public GameObject prefab;
        }

        public Entry[] entries = new Entry[0];

        public Entry Find(string locationId)
        {
            if (string.IsNullOrEmpty(locationId) || entries == null) return null;
            foreach (var e in entries)
                if (e != null && e.locationId == locationId) return e;
            return null;
        }
    }
}
