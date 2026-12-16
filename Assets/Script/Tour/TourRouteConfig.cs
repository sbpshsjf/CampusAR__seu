using System;
using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 游览路线与集章的配置（任务 8）：推荐路线的顺序，以及每个地标的代表缩略图、印章和地图上的图钉位置。
    /// 地标名仍取自 TourLandmarkCatalog（任务 6），这里只放任务 8 新增的数据，免得重新生成标题牌目录时被覆盖。
    /// 由菜单 SRTP/内容/套用新手引导与游览进度（任务 8）写入。
    /// </summary>
    [CreateAssetMenu(menuName = "SRTP/Tour Route Config", fileName = "TourRouteConfig")]
    public sealed class TourRouteConfig : ScriptableObject
    {
        [Serializable]
        public sealed class Stop
        {
            public string locationId;
            [Tooltip("Resources 下的缩略图路径，例如 TourThumbnails/door8")]
            public string thumbnail;
            public Sprite stamp;
            [Tooltip("图钉尖端在地图贴图上的位置（像素，左上角为原点）")]
            public Vector2 mapPixel;
            [Tooltip("图钉太靠地图上沿时倒过来，头朝下")]
            public bool pinBelow;
        }

        public TourLandmarkCatalog catalog;
        [Tooltip("按推荐路线排列")]
        public Stop[] stops = new Stop[0];
        public Sprite map;
        [Tooltip("地图贴图的像素尺寸")]
        public Vector2 mapSize = new Vector2(1024f, 1024f);
        public Sprite emptyStamp;

        public int Count { get { return stops != null ? stops.Length : 0; } }

        public int IndexOf(string locationId)
        {
            if (stops == null || string.IsNullOrEmpty(locationId)) return -1;
            for (int i = 0; i < stops.Length; i++)
                if (stops[i] != null && stops[i].locationId == locationId) return i;
            return -1;
        }

        public Stop Find(string locationId)
        {
            int index = IndexOf(locationId);
            return index >= 0 ? stops[index] : null;
        }

        /// <summary>地标的中文名；目录里没有时返回 locationId。</summary>
        public string NameOf(string locationId)
        {
            var entry = catalog != null ? catalog.Find(locationId) : null;
            return entry != null && !string.IsNullOrEmpty(entry.landmarkName) ? entry.landmarkName : locationId ?? "";
        }

        /// <summary>按中文名找 locationId（讲解只记了地标名）。找不到时返回空字符串。</summary>
        public string IdOfName(string landmarkName)
        {
            if (string.IsNullOrEmpty(landmarkName) || stops == null) return "";
            foreach (var stop in stops)
                if (stop != null && NameOf(stop.locationId) == landmarkName) return stop.locationId;
            return "";
        }
    }
}
