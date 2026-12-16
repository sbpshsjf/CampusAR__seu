using System;
using System.Collections.Generic;
using UnityEngine;

namespace SRTP.Tour
{
    /// <summary>
    /// 今昔对比图册（任务 10）：每个地标 3～6 张照片，先按内容分组（外观 / 内景），组内由旧到新（用户 2026-10-06 确认）。
    /// 资源固定放在 Assets/Resources/Gallery/GalleryBank.asset，照片放在 Assets/Resources/Gallery/&lt;locationId&gt;/。
    /// 这里只记照片的文件名，不直接引用贴图：读取图册不会把全部照片载入内存，GalleryView 打开时按需加载、关闭时卸载。
    /// 年代只写照片本身看得出的依据（门额上的校名、拍摄信息、原图说明），看不出的写「近年」或标「待校核」；出处不明的写「待补充」。
    /// </summary>
    [CreateAssetMenu(menuName = "SRTP/Gallery Bank", fileName = "GalleryBank")]
    public sealed class GalleryBank : ScriptableObject
    {
        public const string Folder = "Gallery";
        public const string ResourcePath = Folder + "/GalleryBank";
        public const int MinPhotos = 3;
        public const int MaxPhotos = 6;

        [Serializable]
        public sealed class Photo
        {
            [Tooltip("Resources/Gallery/<locationId>/ 下的文件名，不带扩展名")]
            public string file;
            [Tooltip("勾选 = 旧照（昔）；不勾 = 现貌（今）")]
            public bool historic;
            [Tooltip("年代：金色大字，例如「1933～1949 年」「近年」")]
            public string year;
            [Tooltip("年代下面一行灰字：时期或依据，例如「国立中央大学时期」「据照片的拍摄信息」；可以留空")]
            public string note;
            [TextArea(2, 4)] public string caption;
            [Tooltip("出处；不明时写「待补充」")]
            public string source;
            [Tooltip("素材文件夹里的原文件名，只作登记")]
            public string originalFile;
        }

        [Serializable]
        public sealed class Album
        {
            public string locationId;
            public string landmarkName;
            public List<Photo> photos = new List<Photo>();
        }

        public List<Album> albums = new List<Album>();

        static GalleryBank cached;

        /// <summary>读取 Resources/Gallery/GalleryBank；没有这个资源时返回 null。</summary>
        public static GalleryBank Load()
        {
            if (cached == null) cached = Resources.Load<GalleryBank>(ResourcePath);
            return cached;
        }

        public Album Find(string locationId)
        {
            if (albums == null || string.IsNullOrEmpty(locationId)) return null;
            foreach (var album in albums)
                if (album != null && string.Equals((album.locationId ?? "").Trim(), locationId.Trim(), StringComparison.OrdinalIgnoreCase)) return album;
            return null;
        }

        /// <summary>照片的 Resources 路径，例如 Gallery/seu_door_01/door_1。</summary>
        public static string PhotoPath(string locationId, Photo photo)
        {
            return Folder + "/" + locationId + "/" + (photo != null ? photo.file : "");
        }
    }
}
