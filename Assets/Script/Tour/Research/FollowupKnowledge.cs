using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;

namespace SRTP.Tour.Research
{
    [Serializable]
    public sealed class KbChunk
    {
        public string id = "";
        public string doc = "";
        public string text = "";
    }

    [Serializable]
    public sealed class KbPlace
    {
        public string placeId = "";
        public KbChunk[] chunks = new KbChunk[0];
    }

    [Serializable]
    public sealed class KbData
    {
        public string kbVersion = "";
        public KbPlace[] places = new KbPlace[0];
    }

    /// <summary>
    /// DeepSeek 追问的本站知识库（2026-10-18，方案 §4.3）：Resources/Research/followup_kb.json，
    /// 由 ResearchTools/build_followup_kb.py 从 ResearchTools/followup_kb/*.md 生成。每次追问只发当前地点的片段。
    /// 格式用数组（JsonUtility 读不了字典）：{"kbVersion","places":[{"placeId","chunks":[{"id","doc","text"}]}]}。
    /// </summary>
    public sealed class FollowupKnowledge
    {
        public const string ResourcePath = "Research/followup_kb";

        /// <summary>回归检查：不为 null 时 Load() 直接返回它。</summary>
        public static FollowupKnowledge OverrideForTests;

        static FollowupKnowledge cached;
        static readonly KbChunk[] None = new KbChunk[0];

        public KbData Data { get; private set; }
        public string Sha256 { get; private set; }
        public string KbVersion { get { return Data != null ? Data.kbVersion ?? "" : ""; } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            OverrideForTests = null;
            cached = null;
        }

        public static FollowupKnowledge Load()
        {
            if (OverrideForTests != null) return OverrideForTests;
            if (cached != null) return cached;
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null)
            {
                Debug.LogError("[Research] 找不到追问知识库 Resources/" + ResourcePath + ".json");
                return FromJson("{}");
            }
            cached = FromJson(asset.text);
            cached.Sha256 = Hash(asset.bytes);
            return cached;
        }

        /// <summary>丢掉缓存，下次 Load 重新读文件。</summary>
        public static void Reload()
        {
            cached = null;
        }

        public static FollowupKnowledge FromJson(string json)
        {
            KbData data = null;
            try { data = JsonUtility.FromJson<KbData>(json ?? ""); }
            catch (Exception) { }
            data = data ?? new KbData();
            if (data.places == null) data.places = new KbPlace[0];
            foreach (var p in data.places)
                if (p != null && p.chunks == null) p.chunks = new KbChunk[0];
            return new FollowupKnowledge { Data = data, Sha256 = Hash(System.Text.Encoding.UTF8.GetBytes(json ?? "")) };
        }

        /// <summary>这个地点的片段（按打包顺序）；不认识的地点返回空表。</summary>
        public IList<KbChunk> ChunksOf(string placeId)
        {
            if (Data != null)
                foreach (var p in Data.places)
                    if (p != null && p.placeId == placeId) return p.chunks;
            return None;
        }

        /// <summary>校验：有 kbVersion；每个地点至少 1 个片段；片段 id 在地点内不重复；正文不为空。</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            if (string.IsNullOrWhiteSpace(KbVersion)) problems.Add("缺 kbVersion");
            if (Data == null || Data.places.Length == 0) { problems.Add("没有地点"); return problems; }
            foreach (var p in Data.places)
            {
                if (p == null) continue;
                if (p.chunks.Length == 0) problems.Add(p.placeId + "：0 个片段");
                var ids = new HashSet<string>();
                foreach (var c in p.chunks)
                {
                    if (c == null) { problems.Add(p.placeId + "：有空片段"); continue; }
                    if (string.IsNullOrWhiteSpace(c.id)) problems.Add(p.placeId + "：片段没有 id");
                    else if (!ids.Add(c.id)) problems.Add(p.placeId + "：片段 id 重复 " + c.id);
                    if (string.IsNullOrWhiteSpace(c.text)) problems.Add(p.placeId + "：" + c.id + " 正文为空");
                    if (string.IsNullOrWhiteSpace(c.doc)) problems.Add(p.placeId + "：" + c.id + " 没有文档名");
                }
            }
            return problems;
        }

        static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
    }
}
