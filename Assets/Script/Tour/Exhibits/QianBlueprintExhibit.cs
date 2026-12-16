using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SRTP.Tour.Exhibits
{
    /// <summary>
    /// 前工院「图纸成形」（2026-10-19，spec §6.4，加今昔）：
    /// - 「1929 成形」：蓝图线稿发光，1929 原楼一层层从图纸上长出来（每层一声「哒」）；
    /// - 「看今天」：原楼一层层沉回图纸，现楼一层层长出来；
    /// - 「分层」「合拢」：当前这座楼的各层上下拉开（每层比下一层多升 SplitStep）/ 合上；分层时不能换楼。
    /// 两座楼都成形过即完成。
    /// </summary>
    public sealed class QianBlueprintExhibit : TourExhibit
    {
        public const float SplitStep = 0.035f, GrowSeconds = 0.35f, SinkSeconds = 0.2f, SplitSeconds = 0.9f;
        public static readonly Color LinesGlow = new Color(0.45f, 0.75f, 1.1f);

        public GameObject oldRoot, todayRoot;
        /// <summary>从下到上：各层 + 屋顶（原点在各自底面）。</summary>
        public Transform[] oldParts = new Transform[0];
        public Transform[] todayParts = new Transform[0];
        public Renderer lines;
        public AudioClip tickClip;

        enum Building { None, Old, Today }

        readonly List<ExhibitAction> actions = new List<ExhibitAction>
        {
            new ExhibitAction("build_1929", "1929 成形"),
            new ExhibitAction("build_today", "看今天"),
            new ExhibitAction("split", "分层"),
            new ExhibitAction("merge", "合拢"),
        };
        Building current;
        bool seenOld, seenToday, split;
        Vector3[] oldRest, todayRest;

        public override IList<ExhibitAction> Actions { get { return actions; } }

        public override string Hint
        {
            get
            {
                if (IsComplete) return "";
                if (!seenOld) return "点「1929 成形」，看前工院从图纸上长出来";
                return "点「看今天」，看现在的前工院";
            }
        }

        protected override bool IsComplete { get { return seenOld && seenToday; } }

        protected override void Awake()
        {
            oldRest = Capture(oldParts);
            todayRest = Capture(todayParts);
            base.Awake();
        }

        static Vector3[] Capture(Transform[] parts)
        {
            var rest = new Vector3[parts.Length];
            for (int i = 0; i < parts.Length; i++) if (parts[i] != null) rest[i] = parts[i].localPosition;
            return rest;
        }

        protected override void ResetVisuals()
        {
            current = Building.None;
            seenOld = seenToday = split = false;
            Restore(oldParts, oldRest, 1f);
            Restore(todayParts, todayRest, 1f);
            if (oldRoot != null) oldRoot.SetActive(false);
            if (todayRoot != null) todayRoot.SetActive(false);
            SetEmission(lines, Color.black);
        }

        static void Restore(Transform[] parts, Vector3[] rest, float scaleY)
        {
            if (rest == null) return;
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == null) continue;
                parts[i].localPosition = rest[i];
                parts[i].localScale = new Vector3(1f, scaleY, 1f);
            }
        }

        protected override void RefreshActions()
        {
            actions[0].enabled = current != Building.Old && !split;
            actions[1].enabled = current == Building.Old && !split;
            actions[2].enabled = current != Building.None && !split;
            actions[3].enabled = split;
            actions[0].primary = !seenOld;
            actions[1].primary = seenOld && !seenToday && current == Building.Old;
            actions[2].primary = actions[3].primary = false;
        }

        protected override IEnumerator Run(string actionId)
        {
            switch (actionId)
            {
                case "build_1929":
                    if (current == Building.Today) yield return Sink(todayRoot, todayParts);
                    yield return Grow(oldRoot, oldParts, oldRest);
                    current = Building.Old;
                    seenOld = true;
                    break;
                case "build_today":
                    yield return Sink(oldRoot, oldParts);
                    yield return Grow(todayRoot, todayParts, todayRest);
                    current = Building.Today;
                    seenToday = true;
                    break;
                case "split":
                case "merge":
                    bool opening = actionId == "split";
                    var parts = current == Building.Old ? oldParts : todayParts;
                    var rest = current == Building.Old ? oldRest : todayRest;
                    yield return Tween(SplitSeconds, f =>
                    {
                        float k = opening ? f : 1f - f;
                        for (int i = 0; i < parts.Length; i++) parts[i].localPosition = rest[i] + Vector3.up * (SplitStep * i * k);
                    });
                    split = opening;
                    break;
            }
        }

        IEnumerator Grow(GameObject root, Transform[] parts, Vector3[] rest)
        {
            Restore(parts, rest, 0.001f);
            root.SetActive(true);
            yield return Tween(0.3f, f => SetEmission(lines, LinesGlow * f));
            foreach (var p in parts)
            {
                PlaySound(tickClip, 0.8f);
                var part = p;
                yield return Tween(GrowSeconds, f => part.localScale = new Vector3(1f, Mathf.Max(0.001f, f), 1f));
            }
            yield return Tween(0.4f, f => SetEmission(lines, LinesGlow * (1f - f)));
        }

        IEnumerator Sink(GameObject root, Transform[] parts)
        {
            for (int i = parts.Length - 1; i >= 0; i--)
            {
                var part = parts[i];
                yield return Tween(SinkSeconds, f => part.localScale = new Vector3(1f, Mathf.Max(0.001f, 1f - f), 1f));
            }
            root.SetActive(false);
        }
    }
}
