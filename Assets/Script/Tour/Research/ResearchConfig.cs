using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;

namespace SRTP.Tour.Research
{
    /// <summary>研究参数（A/B/C 方案 §6.6 的默认值；预试后如要改，由研究负责人批准并改版本号）。</summary>
    [Serializable]
    public sealed class ResearchParameters
    {
        /// <summary>讲解自然播完后多久检查起始问题卡（秒）。</summary>
        public float starterDelaySeconds = 5f;
        /// <summary>主界面卡片多久不理自动收起（秒）。</summary>
        public float cardTimeoutSeconds = 10f;
        /// <summary>问答面板下方的卡片多久不理自动收起（秒）。</summary>
        public float panelCardTimeoutSeconds = 10f;
        /// <summary>本轮结束后至少等多久再显示追问（秒）。</summary>
        public float followupMinDelaySeconds = 1f;
        /// <summary>没有朗读时，回答显示多久算本轮结束（秒）。</summary>
        public float silentRoundSeconds = 10f;
        /// <summary>显示检查的等待窗口（秒；0 = 只查一次）。</summary>
        public float displayWaitSeconds = 0f;
        /// <summary>追问准备请求的超时（秒）。</summary>
        public float followupTimeoutSeconds = 30f;
        /// <summary>追问卡换一个（2026-10-28）：每轮（每次追问机会）最多换几次题。</summary>
        public int followupMaxSwaps = 2;
        /// <summary>追问准备时带几轮本站对话。</summary>
        public int followupDialogTurns = 4;
        /// <summary>追问准备时每轮回答最多带多少字（只带已呈现部分）。</summary>
        public int followupAnswerChars = 400;
        /// <summary>带上下文提问时带几轮之前的对话。</summary>
        public int historyTurns = 3;
        /// <summary>带上下文提问时每轮回答最多带多少字（只带已呈现部分）。</summary>
        public int historyAnswerChars = 300;
        /// <summary>明显重复的阈值（字二元组 Dice 系数）。</summary>
        public float duplicateThreshold = 0.75f;
        public int minQuestionChars = 4;
        public int maxQuestionChars = 40;
    }

    [Serializable]
    public sealed class PlaceDef
    {
        public string placeId;
        public string name;
        /// <summary>属于本站的知识库文档名前缀（追问来源核对用，忽略大小写）。</summary>
        public string[] docPrefixes;
    }

    /// <summary>一条起始问题：游客先看到类别，选了类别才看到具体问句；同义问法用来判断自由提问是不是问了同一个问题。</summary>
    [Serializable]
    public sealed class StarterDef
    {
        public string entryId, placeId, category, question;
        public string[] synonyms;
        public string evidence, review, version;
    }

    /// <summary>练习点（与四站无关的虚拟地点）：讲解文字、建议的练习提问、C 组练习用的起始问题和一条固定追问（不调用 AI）。</summary>
    [Serializable]
    public sealed class PracticeDef
    {
        public string placeId, name, qaLandmarkName, narrationText, suggestedQuestion, followupQuestion;
        public string[] docPrefixes;
        public StarterDef[] starters;
    }

    [Serializable]
    public sealed class ResearchConfigData
    {
        public string configVersion, contentVersion, contentStatus;
        public ResearchParameters parameters;
        public string[] categories;
        public PlaceDef[] places;
        public StarterDef[] starters;
        public PracticeDef practice;
    }

    /// <summary>
    /// A/B/C 三组实验的研究配置（0.2，2026-10-17）：参数、类别表、地点（含文档前缀）、每站 3 条起始问题（类别 + 问句 + 同义问法）、练习点。
    /// 来自 Resources/Research/research_config.json；SHA-256 按文件字节计算，写进每个会话的快照。内容由 AI 起草、人工审核，正式实验只用已审核版本。
    /// </summary>
    public sealed class ResearchConfig
    {
        public const string ResourcePath = "Research/research_config";
        public const string ReviewedStatus = "已审核";
        public const int StartersPerPlace = 3;
        public const string PracticePlaceId = "practice";

        static ResearchConfig cached;

        public ResearchConfigData Data { get; private set; }
        public string Sha256 { get; private set; }

        /// <summary>内容整体和每条起始问题（含练习点的）都标为「已审核」。</summary>
        public bool AllReviewed
        {
            get
            {
                if (Data == null || Data.contentStatus != ReviewedStatus) return false;
                foreach (var s in AllStarters())
                    if (s == null || s.review != ReviewedStatus) return false;
                return true;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            cached = null;
        }

        /// <summary>读正式配置（缓存）；找不到时记一条 Error 并返回 null。</summary>
        public static ResearchConfig Load()
        {
            if (cached != null) return cached;
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null)
            {
                Debug.LogError("[Research] 找不到研究配置 Resources/" + ResourcePath + ".json");
                return null;
            }
            cached = FromJson(asset.text);
            cached.Sha256 = Hash(asset.bytes);
            return cached;
        }

        /// <summary>丢掉缓存，下次 Load 重新读文件（编辑器里改过配置时用）。</summary>
        public static void Reload()
        {
            cached = null;
        }

        public static ResearchConfig FromJson(string json)
        {
            var data = JsonUtility.FromJson<ResearchConfigData>(json ?? "") ?? new ResearchConfigData();
            if (data.parameters == null) data.parameters = new ResearchParameters();
            if (data.categories == null) data.categories = new string[0];
            if (data.places == null) data.places = new PlaceDef[0];
            if (data.starters == null) data.starters = new StarterDef[0];
            if (data.practice != null && data.practice.starters == null) data.practice.starters = new StarterDef[0];
            return new ResearchConfig { Data = data, Sha256 = Hash(System.Text.Encoding.UTF8.GetBytes(json ?? "")) };
        }

        static string Hash(byte[] bytes)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }

        // ---------------------------------------------------------------- 查询

        IEnumerable<StarterDef> AllStarters()
        {
            foreach (var s in Data.starters) yield return s;
            if (Data.practice != null)
                foreach (var s in Data.practice.starters) yield return s;
        }

        public bool IsPractice(string placeId)
        {
            return !string.IsNullOrEmpty(placeId) && Data.practice != null && placeId == (Data.practice.placeId ?? PracticePlaceId);
        }

        /// <summary>某地点的起始问题，按配置顺序；练习点返回练习的起始问题。</summary>
        public IList<StarterDef> StartersOf(string placeId)
        {
            var list = new List<StarterDef>();
            if (IsPractice(placeId))
            {
                list.AddRange(Data.practice.starters);
                return list;
            }
            foreach (var s in Data.starters)
                if (s != null && s.placeId == placeId) list.Add(s);
            return list;
        }

        public StarterDef Starter(string entryId)
        {
            if (string.IsNullOrEmpty(entryId)) return null;
            foreach (var s in AllStarters())
                if (s != null && s.entryId == entryId) return s;
            return null;
        }

        public PlaceDef Place(string placeId)
        {
            foreach (var p in Data.places)
                if (p != null && p.placeId == placeId) return p;
            return null;
        }

        public string PlaceName(string placeId)
        {
            if (IsPractice(placeId)) return Data.practice.name;
            var p = Place(placeId);
            return p != null ? p.name : placeId;
        }

        /// <summary>文档是否属于该地点（文档名以地点的某个前缀开头，忽略大小写）。</summary>
        public bool DocBelongsTo(string placeId, string documentName)
        {
            if (string.IsNullOrEmpty(documentName)) return false;
            string[] prefixes = IsPractice(placeId) ? Data.practice.docPrefixes : (Place(placeId) != null ? Place(placeId).docPrefixes : null);
            if (prefixes == null) return false;
            foreach (string prefix in prefixes)
                if (!string.IsNullOrEmpty(prefix) && documentName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // ---------------------------------------------------------------- 校验

        /// <summary>配置的问题清单（空表示没有问题）。</summary>
        public List<string> Validate()
        {
            var problems = new List<string>();
            var categories = new HashSet<string>(Data.categories, StringComparer.Ordinal);
            if (categories.Count == 0) problems.Add("类别表是空的");

            var placeIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in Data.places)
            {
                if (p == null || string.IsNullOrEmpty(p.placeId)) { problems.Add("地点表里有空的 placeId"); continue; }
                if (!placeIds.Add(p.placeId)) problems.Add("placeId 重复：" + p.placeId);
                if (string.IsNullOrEmpty(p.name)) problems.Add("地点 " + p.placeId + " 没有名称");
                if (p.docPrefixes == null || p.docPrefixes.Length == 0 || Array.Exists(p.docPrefixes, string.IsNullOrEmpty)) problems.Add("地点 " + p.placeId + " 没有文档前缀");
            }

            var entryIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (string id in placeIds)
            {
                var starters = StartersOf(id);
                if (starters.Count != StartersPerPlace) problems.Add("地点 " + id + " 有 " + starters.Count + " 条起始问题（应为 " + StartersPerPlace + "）");
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var s in starters)
                    if (s != null && !string.IsNullOrEmpty(s.category) && !seen.Add(s.category)) problems.Add("地点 " + id + " 的起始问题类别重复：" + s.category);
            }
            foreach (var s in Data.starters)
            {
                if (s == null || string.IsNullOrEmpty(s.entryId)) { problems.Add("起始问题表里有空的 entryId"); continue; }
                if (!placeIds.Contains(s.placeId ?? "")) problems.Add("起始问题 " + s.entryId + " 的地点 " + s.placeId + " 不在地点表里");
                if (!categories.Contains(s.category ?? "")) problems.Add("起始问题 " + s.entryId + " 的类别「" + s.category + "」不在类别表里");
            }
            foreach (var s in AllStarters())
            {
                if (s == null || string.IsNullOrEmpty(s.entryId)) continue;
                if (!entryIds.Add(s.entryId)) problems.Add("entryId 重复：" + s.entryId);
                if (string.IsNullOrEmpty(s.question) || string.IsNullOrEmpty(s.category)) problems.Add("起始问题 " + s.entryId + " 缺类别或问句");
                int n = s.synonyms != null ? s.synonyms.Length : 0;
                if (n < 1 || n > 3 || (s.synonyms != null && Array.Exists(s.synonyms, string.IsNullOrEmpty))) problems.Add("起始问题 " + s.entryId + " 的同义问法有 " + n + " 个（应为 1～3 个，不能为空）");
            }

            var pr = Data.practice;
            if (pr == null) problems.Add("没有练习点（practice）");
            else
            {
                if (string.IsNullOrEmpty(pr.placeId) || placeIds.Contains(pr.placeId)) problems.Add("练习点的 placeId 为空或与正式地点重复");
                if (string.IsNullOrEmpty(pr.name) || string.IsNullOrEmpty(pr.qaLandmarkName)) problems.Add("练习点缺名字或问答地标名");
                if (string.IsNullOrEmpty(pr.narrationText) || string.IsNullOrEmpty(pr.suggestedQuestion) || string.IsNullOrEmpty(pr.followupQuestion)) problems.Add("练习点缺讲解文字、建议问题或固定追问");
                if (pr.starters.Length < 1 || pr.starters.Length > StartersPerPlace) problems.Add("练习点有 " + pr.starters.Length + " 条起始问题（应为 1～" + StartersPerPlace + "）");
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var s in pr.starters)
                    if (s != null && !string.IsNullOrEmpty(s.category) && !seen.Add(s.category)) problems.Add("练习点的起始问题类别重复：" + s.category);
            }

            var p0 = Data.parameters;
            if (p0.starterDelaySeconds < 0f || p0.cardTimeoutSeconds <= 0f || p0.panelCardTimeoutSeconds <= 0f || p0.followupMinDelaySeconds < 0f
                || p0.silentRoundSeconds <= 0f || p0.displayWaitSeconds < 0f || p0.followupTimeoutSeconds <= 0f || p0.followupDialogTurns < 1
                || p0.followupAnswerChars < 1 || p0.historyTurns < 0 || p0.historyAnswerChars < 1 || p0.duplicateThreshold <= 0f || p0.duplicateThreshold > 1f
                || p0.minQuestionChars < 1 || p0.maxQuestionChars < p0.minQuestionChars || p0.followupMaxSwaps < 0)
                problems.Add("参数不合法");
            return problems;
        }
    }
}
