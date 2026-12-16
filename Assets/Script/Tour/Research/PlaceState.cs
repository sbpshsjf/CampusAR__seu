using System.Collections.Generic;

namespace SRTP.Tour.Research
{
    /// <summary>
    /// 本站对话的一轮（A/B/C 2026-10-17，方案 §4.2）：每次真正发出的提问。已问 = 提交就算（失败、取消也保留）；
    /// 已呈现字数 = 翻页看到的和朗读读到的较大者，中途停止只保留停止前的范围。问句原文只在内存里，写不写日志看额外内容保存同意。
    /// </summary>
    public sealed class DialogTurn
    {
        /// <summary>本站内的轮次编号：T1、T2……</summary>
        public string TurnId = "";
        public int RequestId;
        /// <summary>free（自由提问）/ starter（起始问题）/ followup（追问）。</summary>
        public string Origin = "free";
        public string EntryId = "";
        public string PrepId = "";
        public string Question = "";
        /// <summary>pending / answered / failed / rejected / cancelled / dropped</summary>
        public string Outcome = "pending";
        public string Answer = "";
        public int PresentedChars;
        public string[] SourceDocs = new string[0];
        public string[] SourceChunks = new string[0];
        public bool Expanded;

        /// <summary>回答里游客实际看到 / 听到的部分（前 PresentedChars 个字）。</summary>
        public string PresentedText
        {
            get
            {
                string a = Answer ?? "";
                int n = System.Math.Max(0, System.Math.Min(PresentedChars, a.Length));
                return a.Substring(0, n);
            }
        }
    }

    /// <summary>
    /// 一个会话里某个地点的状态（研究稿「参与者--地点」状态，重访时原样保留）：
    /// A/B/C（2026-10-17）：本站对话（Turns）、起始问题的已问 / 已展开 / 已跳过、已跳过的追问问句、显示过但没接受的推荐问句、本站暂停、访问次数和停留时长。
    /// </summary>
    public sealed class PlaceState
    {
        public readonly string PlaceId;
        /// <summary>本站对话，按时间顺序（方案 §4.2）。</summary>
        public readonly List<DialogTurn> Turns = new List<DialogTurn>();
        /// <summary>已问的起始问题（点了「问这个」，或自由提问与它或它的同义问法明显重复）。</summary>
        public readonly List<string> StarterAsked = new List<string>();
        /// <summary>回答实际呈现过的起始问题。</summary>
        public readonly List<string> StarterExpanded = new List<string>();
        /// <summary>被「跳过」的起始问题（以后不再自动推）。</summary>
        public readonly List<string> StarterSkipped = new List<string>();
        /// <summary>被「跳过」的追问问句（以后不再自动推，也算重复判定的对象）。</summary>
        public readonly List<string> SkippedQuestions = new List<string>();
        /// <summary>显示过、但游客关闭或没理的推荐问句（告诉追问助手，不排除）。</summary>
        public readonly List<string> ShownNotAccepted = new List<string>();

        public bool SitePaused;
        /// <summary>本会话里进入这个地点的次数（大于 1 即重访）。</summary>
        public int VisitCount;
        /// <summary>本会话里在这个地点累计停留的秒数（每次从进入到离开，钟表时间；阶段 9）。</summary>
        public double DwellSeconds;
        /// <summary>同上，扣掉进后台（摘头显）的时间。</summary>
        public double ActiveSeconds;

        public PlaceState(string placeId)
        {
            PlaceId = placeId ?? "";
        }

        /// <summary>本站新的一轮提问（编号 T + 序号）。</summary>
        public DialogTurn AddTurn(int requestId, string origin, string question, string entryId, string prepId)
        {
            var turn = new DialogTurn
            {
                TurnId = "T" + (Turns.Count + 1),
                RequestId = requestId,
                Origin = string.IsNullOrEmpty(origin) ? "free" : origin,
                Question = question ?? "",
                EntryId = entryId ?? "",
                PrepId = prepId ?? "",
            };
            Turns.Add(turn);
            return turn;
        }

        public DialogTurn Turn(string turnId)
        {
            foreach (var t in Turns)
                if (t.TurnId == turnId) return t;
            return null;
        }

        public DialogTurn TurnOfRequest(int requestId)
        {
            for (int i = Turns.Count - 1; i >= 0; i--)
                if (Turns[i].RequestId == requestId) return Turns[i];
            return null;
        }

        /// <summary>把 id 加进集合（已经在里面就不加），返回是否新加入。</summary>
        public bool Add(List<string> set, string id)
        {
            if (set == null || string.IsNullOrEmpty(id) || set.Contains(id)) return false;
            set.Add(id);
            return true;
        }
    }

    public sealed class PlaceStateStore
    {
        readonly Dictionary<string, PlaceState> states = new Dictionary<string, PlaceState>();
        readonly List<string> order = new List<string>();

        /// <summary>取某地点的状态，没有就新建。</summary>
        public PlaceState Get(string placeId)
        {
            placeId = placeId ?? "";
            PlaceState state;
            if (!states.TryGetValue(placeId, out state))
            {
                state = new PlaceState(placeId);
                states[placeId] = state;
                order.Add(placeId);
            }
            return state;
        }

        /// <summary>取某地点的状态，没有时返回 null（不新建）。</summary>
        public PlaceState Find(string placeId)
        {
            PlaceState state;
            return placeId != null && states.TryGetValue(placeId, out state) ? state : null;
        }

        /// <summary>已建过的地点状态，按第一次用到的顺序。</summary>
        public IEnumerable<PlaceState> All
        {
            get
            {
                foreach (string id in order) yield return states[id];
            }
        }
    }
}
