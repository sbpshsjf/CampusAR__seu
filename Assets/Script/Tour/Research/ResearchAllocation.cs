using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SRTP.Tour.Research
{
    [Serializable]
    public sealed class AllocationEntry
    {
        public string code;
        public string condition;
        public int block;
        public int order;
        /// <summary>version 2：预试编号（单独一个区组，按 pilotMix 配比）。</summary>
        public bool pilot;
    }

    [Serializable]
    public sealed class AllocationData
    {
        public int version;
        public string seed;
        /// <summary>version 1（A/C）的区组大小；version 2 不用。</summary>
        public int blockSize;
        /// <summary>version 2：组别（"ABC"）、正式区组可取的大小（[3,6]）、预试配比（"A2B2C4"）。</summary>
        public string groups;
        public int[] blockSizes;
        public string pilotMix;
        public int codeWidth;
        public string generated;
        public string generator;
        /// <summary>version 3（2026-10-31）：从这个编号数字起（例如 49 = P049）不在表里，由研究人员在开始页手动选 A / B / C；0 = 不能手动选。</summary>
        public int manualFrom;
        public AllocationEntry[] entries = new AllocationEntry[0];
    }

    /// <summary>
    /// 随机分组表（开始页防错，2026-10-16 阶段 7；2026-10-17 改为 A/B/C 三组）：Resources/Research/allocation.json，由 ResearchTools/make_allocation.py 生成。
    /// version 2（三组）：正式区组 3 或 6 人、A/B/C 各 1/3；预试单独一个区组，按 pilotMix 配比。version 1（10-16 的 A/C 表）仍能读，IsLegacy 为 true。
    /// 开始页输入编号后按表自动选条件，编号要与表里一字不差（P001，不是 P1）；表外编号不能开始。
    /// SHA-256 写进会话快照和 session_start，事后能核对用的是哪张表。
    /// version 3（2026-10-31 用户决定）：固定分段，P001～P016 为 A、P017～P032 为 B、P033～P048 为 C（block 1 / 2 / 3 就是组别），
    /// 不再随机；manualFrom 起的编号（P049 起）由研究人员手动选组，session_start 记 allocation=manual（表里的编号记 range）。
    /// </summary>
    public sealed class ResearchAllocation
    {
        public const string ResourcePath = "Research/allocation";

        static ResearchAllocation cached;

        /// <summary>回归检查：临时分组表（资源文件不动）；为 null 时用资源里的表。</summary>
        public static ResearchAllocation TestOverride;

        public AllocationData Data { get; private set; }
        public string Sha256 { get; private set; }
        public int Count { get { return Data.entries.Length; } }
        public int Version { get { return Data.version; } }
        /// <summary>10-16 的旧表（version 1，只有 A / C）。开始页要提示换成三组的表。</summary>
        public bool IsLegacy { get { return Data.version == 1; } }
        /// <summary>version 3 的固定分段表（session_start 记 allocation=range）。</summary>
        public bool IsFixedRanges { get { return Data.version == 3; } }
        /// <summary>手动选组的起始编号数字；0 = 不能手动选。</summary>
        public int ManualFrom { get { return Data.version == 3 && Data.manualFrom > 0 ? Data.manualFrom : 0; } }

        /// <summary>
        /// 编号（只有数字，显示为 P + 数字）能否手动选组：不在表里、数值 ≥ ManualFrom、位数不少于 codeWidth，
        /// 比 codeWidth 多出的位数不能以 0 开头（P049 可以，P49、P0049 不行，免得同一个人有两种写法）。
        /// </summary>
        public bool IsManualCode(string digits)
        {
            int from = ManualFrom;
            if (from <= 0 || string.IsNullOrEmpty(digits)) return false;
            foreach (char c in digits) if (c < '0' || c > '9') return false;
            int width = Math.Max(1, Data.codeWidth);
            if (digits.Length < width || (digits.Length > width && digits[0] == '0')) return false;
            if (Entry("P" + digits) != null) return false;
            long n;
            return long.TryParse(digits, out n) && n >= from;
        }

        readonly Dictionary<string, AllocationEntry> byCode = new Dictionary<string, AllocationEntry>(StringComparer.Ordinal);
        readonly List<string> problems = new List<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            cached = null;
        }

        /// <summary>读分组表（缓存）；找不到时记一条 Error 并返回 null。</summary>
        public static ResearchAllocation Load()
        {
            if (TestOverride != null) return TestOverride;
            if (cached != null) return cached;
            var asset = Resources.Load<TextAsset>(ResourcePath);
            if (asset == null)
            {
                Debug.LogError("[Research] 找不到分组表 Resources/" + ResourcePath + ".json");
                return null;
            }
            cached = FromJson(asset.text, Hash(asset.bytes));
            return cached;
        }

        /// <summary>丢掉缓存，下次 Load 重新读文件（编辑器里重新生成过分组表时用）。</summary>
        public static void Reload()
        {
            cached = null;
        }

        /// <summary>解析分组表并校验；sha256 为空时按文字算。不是合法 JSON 时 Validate() 会报出来。</summary>
        public static ResearchAllocation FromJson(string json, string sha256)
        {
            var table = new ResearchAllocation();
            AllocationData data = null;
            try { data = JsonUtility.FromJson<AllocationData>(json ?? ""); }
            catch (Exception e) { table.problems.Add("不是合法的 JSON（" + e.Message + "）"); }
            if (data == null) data = new AllocationData();
            if (data.entries == null) data.entries = new AllocationEntry[0];
            table.Data = data;
            table.Sha256 = !string.IsNullOrEmpty(sha256) ? sha256 : Hash(Encoding.UTF8.GetBytes(json ?? ""));
            foreach (var e in data.entries)
                if (e != null && !string.IsNullOrEmpty(e.code) && !table.byCode.ContainsKey(e.code)) table.byCode.Add(e.code, e);
            if (table.problems.Count == 0) table.problems.AddRange(table.Check());
            return table;
        }

        /// <summary>编号（例如 "P007"，要一字不差）对应的表项；不在表里时为 null。</summary>
        public AllocationEntry Entry(string code)
        {
            AllocationEntry entry;
            return code != null && byCode.TryGetValue(code, out entry) ? entry : null;
        }

        /// <summary>编号对应的条件 A / B / C；不在表里时为 None。</summary>
        public TourMode Lookup(string code)
        {
            var entry = Entry(code);
            if (entry == null) return TourMode.None;
            switch (entry.condition)
            {
                case "A": return TourMode.A;
                case "B": return TourMode.B;
                case "C": return TourMode.C;
                default: return TourMode.None;
            }
        }

        /// <summary>表的问题（空表示可以用）。</summary>
        public List<string> Validate()
        {
            return new List<string>(problems);
        }

        List<string> Check()
        {
            if (Data.version == 2) return CheckV2();
            if (Data.version == 3) return CheckV3();
            var list = new List<string>();
            var d = Data;
            if (d.version != 1) list.Add("version 应为 1、2 或 3：" + d.version);
            if (d.entries.Length == 0) list.Add("没有编号");
            if (d.blockSize < 2 || d.blockSize % 2 != 0) list.Add("区组大小应是 ≥ 2 的偶数：" + d.blockSize);
            if (d.codeWidth < 1) list.Add("编号位数应 ≥ 1：" + d.codeWidth);
            var pattern = new Regex("^P[0-9]{" + Math.Max(1, d.codeWidth) + "}$");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in d.entries)
            {
                if (e == null) { list.Add("有空行"); continue; }
                if (string.IsNullOrEmpty(e.code) || !pattern.IsMatch(e.code)) list.Add("编号格式不对（应为 P + " + d.codeWidth + " 位数字）：" + e.code);
                else if (!seen.Add(e.code)) list.Add("编号重复：" + e.code);
                if (e.condition != "A" && e.condition != "C") list.Add(e.code + " 的条件应为 A 或 C：" + e.condition);
            }
            if (d.blockSize >= 2 && d.blockSize % 2 == 0)
                foreach (var group in d.entries.Where(e => e != null).GroupBy(e => e.block))
                {
                    var members = group.ToList();
                    int a = members.Count(e => e.condition == "A"), c = members.Count(e => e.condition == "C");
                    if (members.Count != d.blockSize) list.Add("区组 " + group.Key + " 有 " + members.Count + " 个编号（应为 " + d.blockSize + "）");
                    else if (a != c) list.Add("区组 " + group.Key + " 不平衡：A " + a + "、C " + c);
                    var orders = members.Select(e => e.order).OrderBy(o => o).ToArray();
                    if (!orders.SequenceEqual(Enumerable.Range(1, members.Count))) list.Add("区组 " + group.Key + " 的组内序号不是 1～" + members.Count);
                }
            return list;
        }

        static readonly Regex MixPattern = new Regex("^A([0-9]+)B([0-9]+)C([0-9]+)$");

        /// <summary>version 2（三组）的校验：条件只能是 A / B / C；正式区组 3 或 6 人且三组相等；预试区组按 pilotMix 计数；正式和预试不混在一个区组。</summary>
        List<string> CheckV2()
        {
            var list = new List<string>();
            var d = Data;
            if (d.entries.Length == 0) list.Add("没有编号");
            if (d.codeWidth < 1) list.Add("编号位数应 ≥ 1：" + d.codeWidth);
            var mix = MixPattern.Match(d.pilotMix ?? "");
            if (!mix.Success) list.Add("预试配比写法不对（应为 A数B数C数）：" + d.pilotMix);
            var pattern = new Regex("^P[0-9]{" + Math.Max(1, d.codeWidth) + "}$");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in d.entries)
            {
                if (e == null) { list.Add("有空行"); continue; }
                if (string.IsNullOrEmpty(e.code) || !pattern.IsMatch(e.code)) list.Add("编号格式不对（应为 P + " + d.codeWidth + " 位数字）：" + e.code);
                else if (!seen.Add(e.code)) list.Add("编号重复：" + e.code);
                if (e.condition != "A" && e.condition != "B" && e.condition != "C") list.Add(e.code + " 的条件应为 A、B 或 C：" + e.condition);
            }
            foreach (var group in d.entries.Where(e => e != null).GroupBy(e => e.block))
            {
                var members = group.ToList();
                int a = members.Count(e => e.condition == "A"), b = members.Count(e => e.condition == "B"), c = members.Count(e => e.condition == "C");
                if (members.Any(e => e.pilot) && members.Any(e => !e.pilot)) list.Add("区组 " + group.Key + " 混了正式和预试编号");
                else if (members[0].pilot)
                {
                    if (mix.Success && (a != int.Parse(mix.Groups[1].Value) || b != int.Parse(mix.Groups[2].Value) || c != int.Parse(mix.Groups[3].Value)))
                        list.Add("预试区组 " + group.Key + " 是 A " + a + "、B " + b + "、C " + c + "，与配比 " + d.pilotMix + " 不符");
                }
                else if (members.Count != 3 && members.Count != 6) list.Add("区组 " + group.Key + " 有 " + members.Count + " 个编号（正式区组应为 3 或 6 人）");
                else if (a != b || b != c) list.Add("区组 " + group.Key + " 不平衡：A " + a + "、B " + b + "、C " + c);
                var orders = members.Select(e => e.order).OrderBy(o => o).ToArray();
                if (!orders.SequenceEqual(Enumerable.Range(1, members.Count))) list.Add("区组 " + group.Key + " 的组内序号不是 1～" + members.Count);
            }
            return list;
        }

        /// <summary>version 3（固定分段）的校验：条件只能是 A / B / C，编号格式对、不重复；manualFrom 不为 0 时要大于表里最大的编号。</summary>
        List<string> CheckV3()
        {
            var list = new List<string>();
            var d = Data;
            if (d.entries.Length == 0) list.Add("没有编号");
            if (d.codeWidth < 1) list.Add("编号位数应 ≥ 1：" + d.codeWidth);
            if (d.manualFrom < 0) list.Add("手动选组起点应 ≥ 0：" + d.manualFrom);
            var pattern = new Regex("^P[0-9]{" + Math.Max(1, d.codeWidth) + "}$");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            int max = 0;
            foreach (var e in d.entries)
            {
                if (e == null) { list.Add("有空行"); continue; }
                if (string.IsNullOrEmpty(e.code) || !pattern.IsMatch(e.code)) list.Add("编号格式不对（应为 P + " + d.codeWidth + " 位数字）：" + e.code);
                else
                {
                    if (!seen.Add(e.code)) list.Add("编号重复：" + e.code);
                    max = Math.Max(max, int.Parse(e.code.Substring(1)));
                }
                if (e.condition != "A" && e.condition != "B" && e.condition != "C") list.Add(e.code + " 的条件应为 A、B 或 C：" + e.condition);
            }
            if (d.manualFrom > 0 && d.manualFrom <= max) list.Add("手动选组起点 " + d.manualFrom + " 应大于表里最大的编号 " + max);
            return list;
        }

        /// <summary>表里的编号范围，例如「P001～P040、P901～P908」（连续的合成一段）。</summary>
        public string RangesText
        {
            get
            {
                int width = Math.Max(1, Data.codeWidth);
                var numbers = Data.entries.Where(e => e != null && e.code != null && e.code.Length > 1)
                    .Select(e => { int n; return int.TryParse(e.code.Substring(1), out n) ? n : -1; })
                    .Where(n => n >= 0).Distinct().OrderBy(n => n).ToList();
                var parts = new List<string>();
                for (int i = 0; i < numbers.Count;)
                {
                    int j = i;
                    while (j + 1 < numbers.Count && numbers[j + 1] == numbers[j] + 1) j++;
                    string lo = "P" + numbers[i].ToString("D" + width), hi = "P" + numbers[j].ToString("D" + width);
                    parts.Add(i == j ? lo : lo + "～" + hi);
                    i = j + 1;
                }
                return string.Join("、", parts.ToArray());
            }
        }

        static string Hash(byte[] bytes)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var hash = sha.ComputeHash(bytes);
                var sb = new StringBuilder(hash.Length * 2);
                foreach (byte b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }
    }
}
