using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SRTP.Tour.Exhibits
{
    /// <summary>
    /// 大礼堂「滴水涌泉」（2026-10-19，spec §6.2）：按钮「滴一滴水」。
    /// 每滴：水滴从上方落进池里（「叮」+ 水花），荡开一圈涟漪，水面亮一档，约 1.4 s。
    /// 第 3 滴后喷泉涌起（中央水柱 + 六个小喷头 + 循环水声），穹顶亮起暖光，「滴水之恩　涌泉相报」字牌从穹顶后升起。
    /// </summary>
    public sealed class HallFountainExhibit : TourExhibit
    {
        public const int Drops = 3;

        public Transform drop;
        /// <summary>水滴起落点（父物体的本地坐标）：从 dropFrom 落到 dropTo（水面）。</summary>
        public Vector3 dropFrom, dropTo;
        public Renderer[] ripples = new Renderer[0];
        /// <summary>涟漪中心（涟漪父物体 Ripples 的本地坐标，y 不用）。</summary>
        public Vector3 rippleCenter;
        public float rippleMaxScale = 0.1f;
        public Renderer water;
        public Renderer dome;
        public Transform sign;
        public ParticleSystem splashFx;
        public ParticleSystem jetFx;
        public ParticleSystem[] sprayFx = new ParticleSystem[0];
        public AudioClip dropClip, splashClip, fountainClip;

        public static readonly Color DomeGlow = new Color(0.62f, 0.46f, 0.2f);

        readonly List<ExhibitAction> actions = new List<ExhibitAction> { new ExhibitAction("drop", "滴一滴水") };
        int dropped;
        Color waterColor = Color.white;
        Color rippleColor = Color.white;
        Vector3 signPose;

        public override IList<ExhibitAction> Actions { get { return actions; } }

        public override string Hint
        {
            get
            {
                if (dropped == 0) return "点「滴一滴水」，看看会发生什么";
                return dropped < Drops ? "再滴 " + (Drops - dropped) + " 滴" : "";
            }
        }

        protected override bool IsComplete { get { return dropped >= Drops; } }

        protected override void Awake()
        {
            if (water != null) waterColor = water.sharedMaterial.color;
            if (ripples.Length > 0 && ripples[0] != null) rippleColor = ripples[0].sharedMaterial.color;
            if (sign != null) signPose = sign.localPosition;
            base.Awake();
        }

        protected override void ResetVisuals()
        {
            dropped = 0;
            if (drop != null) drop.gameObject.SetActive(false);
            foreach (var r in ripples) if (r != null) r.gameObject.SetActive(false);
            ClearBlock(water);
            SetEmission(dome, Color.black);
            if (sign != null) { sign.gameObject.SetActive(false); sign.localPosition = signPose; sign.localScale = Vector3.one; }
            StopFx(splashFx);
            StopFx(jetFx);
            foreach (var ps in sprayFx) StopFx(ps);
        }

        protected override void RefreshActions()
        {
            actions[0].enabled = dropped < Drops;
            actions[0].primary = dropped < Drops;
        }

        protected override IEnumerator Run(string actionId)
        {
            int index = dropped;
            // 下落：匀加速，0.45 s
            drop.localPosition = dropFrom;
            drop.gameObject.SetActive(true);
            yield return Tween(0.45f, f => drop.localPosition = Vector3.Lerp(dropFrom, dropTo, f * f));
            drop.gameObject.SetActive(false);
            PlaySound(dropClip);
            if (splashFx != null) { splashFx.transform.localPosition = dropTo; splashFx.Play(true); }
            dropped++;
            RefreshAll();
            // 涟漪：一圈从小扩到大并淡出，同时水面亮一档
            var ring = ripples.Length > 0 ? ripples[index % ripples.Length] : null;
            if (ring != null)
            {
                ring.transform.localPosition = new Vector3(rippleCenter.x, ring.transform.localPosition.y, rippleCenter.z);
                ring.gameObject.SetActive(true);
            }
            var brighter = Color.Lerp(waterColor, new Color(0.55f, 0.85f, 0.95f), dropped / (float)Drops * 0.6f);
            var before = Color.Lerp(waterColor, new Color(0.55f, 0.85f, 0.95f), (dropped - 1) / (float)Drops * 0.6f);
            yield return Tween(0.9f, f =>
            {
                if (ring != null)
                {
                    float s = Mathf.Lerp(0.015f, rippleMaxScale, f);
                    ring.transform.localScale = new Vector3(s, 1f, s);
                    var c = rippleColor;
                    c.a = rippleColor.a * (1f - f);
                    SetColor(ring, c);
                }
                SetColor(water, Color.Lerp(before, brighter, f));
            });
            if (ring != null) ring.gameObject.SetActive(false);
            if (dropped < Drops) yield break;

            // 第 3 滴：喷泉涌起、穹顶亮、字牌升起
            yield return Wait(0.2f);
            PlaySound(splashClip);
            if (jetFx != null) jetFx.Play(true);
            foreach (var ps in sprayFx) if (ps != null) ps.Play(true);
            StartLoop(fountainClip, 0.8f);
            yield return Tween(1.2f, f => SetEmission(dome, DomeGlow * f));
            if (sign != null)
            {
                var low = signPose - new Vector3(0f, 0.1f, 0f);
                sign.localPosition = low;
                sign.gameObject.SetActive(true);
                yield return Tween(1.0f, f =>
                {
                    sign.localPosition = Vector3.Lerp(low, signPose, f);
                    sign.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, f);
                });
            }
        }
    }
}
