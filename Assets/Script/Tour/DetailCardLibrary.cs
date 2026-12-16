using System;
using System.Collections.Generic;
using UnityEngine;

namespace SRTP.Tour
{
    [Serializable]
    public sealed class DetailCategory
    {
        public string id = "";
        public string title = "";
        public string icon = "";
    }

    [Serializable]
    public sealed class DetailCard
    {
        public string category = "";
        public string hint = "";
        public string text = "";
    }

    [Serializable]
    public sealed class DetailPlace
    {
        public string locationId = "";
        public DetailCard[] cards = new DetailCard[0];
    }

    [Serializable]
    public sealed class DetailCardData
    {
        public string version = "";
        public DetailCategory[] categories = new DetailCategory[0];
        public DetailPlace[] places = new DetailPlace[0];
    }

    /// <summary>
    /// 「详情」资料卡（B 组详情资料卡，2026-10-28）：Resources/Tour/landmark_details.json，
    /// 由 ResearchTools/build_detail_cards.py 从 docs/详情资料/四站详情文稿.md 生成。普通导览、B、C 组的详情面板读它。
    /// 格式用数组（JsonUtility 读不了字典）：{"version","categories":[{"id","title","icon"}],"places":[{"locationId","cards":[{"category","hint","text"}]}]}。
    /// </summary>
    public sealed class DetailCardLibrary
    {
        public const string ResourcePath = "Tour/landmark_details";

        /// <summary>回归检查：不为 null 时 Load() 直接返回它。</summary>
        public static DetailCardLibrary OverrideForTests;

        static DetailCardLibrary cached;

        DetailCardData data;

        public string Version { get { return data.version ?? ""; } }
        public IList<DetailCategory> Categories { get { return data.categories; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            OverrideForTests = null;
            cached = null;
        }

        /// <summary>读资料卡（读一次后缓存）。文件不在或内容不对时返回 null 并打 Warning，详情面板退回讲解原文。</summary>
        public static DetailCardLibrary Load()
        {
            if (OverrideForTests != null) return OverrideForTests;
            if (cached != null) return cached;
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null)
            {
                Debug.LogWarning("[Detail] 找不到资料卡 Resources/" + ResourcePath + ".json，详情显示讲解原文");
                return null;
            }
            cached = FromJson(asset.text);
            if (cached == null) Debug.LogWarning("[Detail] 资料卡 Resources/" + ResourcePath + ".json 读不出来，详情显示讲解原文");
            return cached;
        }

        /// <summary>解析 JSON；不是合法 JSON、没有类目或没有地点时返回 null。</summary>
        public static DetailCardLibrary FromJson(string json)
        {
            DetailCardData parsed = null;
            try { parsed = JsonUtility.FromJson<DetailCardData>(json ?? ""); }
            catch (Exception) { }
            if (parsed == null || parsed.categories == null || parsed.categories.Length == 0 || parsed.places == null || parsed.places.Length == 0) return null;
            return new DetailCardLibrary { data = parsed };
        }

        /// <summary>这个地点的资料卡；没有这个地点，或卡片和类目对不上（数量或顺序）时返回 null。</summary>
        public DetailPlace Find(string locationId)
        {
            foreach (var place in data.places)
            {
                if (place == null || place.locationId != locationId) continue;
                if (place.cards == null || place.cards.Length != data.categories.Length) return null;
                for (int i = 0; i < place.cards.Length; i++)
                    if (place.cards[i] == null || data.categories[i] == null || place.cards[i].category != data.categories[i].id) return null;
                return place;
            }
            return null;
        }
    }
}
