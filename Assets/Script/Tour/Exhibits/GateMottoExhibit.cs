using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SRTP.Tour.Exhibits
{
    /// <summary>
    /// 四牌楼大门「校训印台」（2026-10-19，spec §6.1）：四枚印章「止」「于」「至」「善」，顺序不限。
    /// 点一下：抬起 → 移到纸上 → 压下（「咚」+ 朱砂粒子，纸上出印文）→ 抬起归位，约 1.2 s。
    /// 同一枚再盖只重放动画，不重复计数；四枚都盖过即完成：灯笼亮、匾额泛金光。
    /// 引用由编辑器工具 BuildExhibits 连好。
    /// </summary>
    public sealed class GateMottoExhibit : TourExhibit
    {
        public Transform[] seals = new Transform[4];
        public GameObject[] imprints = new GameObject[4];
        /// <summary>每枚印章压下时印底中心的位置（父物体 Seals 的本地坐标，印底贴纸面）。</summary>
        public Vector3[] pressPoints = new Vector3[4];
        public Renderer[] lanterns = new Renderer[0];
        public Renderer[] plaques = new Renderer[0];
        public ParticleSystem cinnabarFx;
        public AudioClip stampClip;

        static readonly string[] Chars = { "止", "于", "至", "善" };
        public static readonly Color LanternGlow = new Color(1.2f, 0.42f, 0.18f);
        public static readonly Color PlaqueGlow = new Color(0.75f, 0.55f, 0.16f);
        const float LiftHeight = 0.05f;

        readonly List<ExhibitAction> actions = new List<ExhibitAction>();
        readonly bool[] stamped = new bool[4];
        Vector3[] rest;
        float glow; // 灯笼和匾额的亮度 0..1（完成时点亮一次）

        public override IList<ExhibitAction> Actions { get { return actions; } }

        int Count
        {
            get { int n = 0; foreach (bool s in stamped) if (s) n++; return n; }
        }

        public override string Hint
        {
            get
            {
                int n = Count;
                if (n == 0) return "点一枚印章，在纸上盖印";
                return n < 4 ? "还差 " + (4 - n) + " 枚，盖齐读成校训" : "";
            }
        }

        protected override bool IsComplete { get { return Count == 4; } }

        protected override void Awake()
        {
            for (int i = 0; i < 4; i++) actions.Add(new ExhibitAction("stamp_" + i, "盖·" + Chars[i]));
            rest = new Vector3[seals.Length];
            for (int i = 0; i < seals.Length; i++) if (seals[i] != null) rest[i] = seals[i].localPosition;
            base.Awake();
        }

        protected override void ResetVisuals()
        {
            for (int i = 0; i < 4; i++)
            {
                stamped[i] = false;
                if (imprints[i] != null) { imprints[i].SetActive(false); imprints[i].transform.localScale = Vector3.one; }
                if (seals[i] != null && rest != null) seals[i].localPosition = rest[i];
            }
            glow = 0f;
            foreach (var r in lanterns) SetEmission(r, Color.black);
            foreach (var r in plaques) SetEmission(r, Color.black);
            StopFx(cinnabarFx);
        }

        protected override void RefreshActions()
        {
            for (int i = 0; i < 4; i++)
            {
                actions[i].enabled = true;
                actions[i].primary = !stamped[i];
            }
        }

        protected override IEnumerator Run(string actionId)
        {
            int i = actionId[actionId.Length - 1] - '0';
            var seal = seals[i];
            Vector3 from = rest[i], up = from + Vector3.up * LiftHeight;
            Vector3 press = pressPoints[i], over = press + Vector3.up * LiftHeight;
            yield return Tween(0.25f, f => seal.localPosition = Vector3.Lerp(from, up, f));
            yield return Tween(0.35f, f => seal.localPosition = Vector3.Lerp(up, over, f));
            yield return Tween(0.18f, f => seal.localPosition = Vector3.Lerp(over, press, f * f));
            PlaySound(stampClip);
            if (cinnabarFx != null)
            {
                cinnabarFx.transform.position = seal.position;
                cinnabarFx.Play(true);
            }
            var mark = imprints[i];
            if (mark != null)
            {
                mark.SetActive(true);
                yield return Tween(0.12f, f => mark.transform.localScale = Vector3.one * Mathf.Lerp(1.15f, 1f, f));
            }
            stamped[i] = true;
            yield return Tween(0.15f, f => seal.localPosition = Vector3.Lerp(press, over, f));
            yield return Tween(0.4f, f => seal.localPosition = Vector3.Lerp(over, from, f));
            if (IsComplete && glow == 0f)
            {
                yield return Tween(0.6f, f =>
                {
                    glow = f;
                    foreach (var r in lanterns) SetEmission(r, LanternGlow * f);
                    foreach (var r in plaques) SetEmission(r, PlaqueGlow * f);
                });
            }
        }
    }
}
