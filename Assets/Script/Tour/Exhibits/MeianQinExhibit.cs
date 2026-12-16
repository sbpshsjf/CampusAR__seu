using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace SRTP.Tour.Exhibits
{
    /// <summary>
    /// 梅庵「松风琴韵」（2026-10-19，spec §6.3）：七个弦按钮 + 「弹一曲」。
    /// 拨一下：这根弦振动、发出它的音（古琴正调合成），诗句「泠泠七弦上，静听松风寒」亮出下一个字（0.35 s 内不能再点）；
    /// 「弹一曲」按 MelodyStrings 自动弹 10 个音，一个音亮一个字，期间所有按钮置灰。
    /// 十字亮齐即完成：松枝轻摇、飘松针；之后弦还能弹，但不再计字。
    /// </summary>
    public sealed class MeianQinExhibit : TourExhibit
    {
        public const int Glyphs = 10;
        /// <summary>「弹一曲」的弦序（0 起；计划文案表 6 5 4 5 6 7 6 5 3 1）。</summary>
        public static readonly int[] MelodyStrings = { 5, 4, 3, 4, 5, 6, 5, 4, 2, 0 };
        public const float MelodyInterval = 0.55f, PluckBusy = 0.35f;

        public Transform[] strings = new Transform[7];
        public GameObject[] glyphs = new GameObject[Glyphs];
        public AudioClip[] notes = new AudioClip[7];
        public Transform canopy;
        public ParticleSystem needlesFx;

        static readonly string[] Names = { "一弦", "二弦", "三弦", "四弦", "五弦", "六弦", "七弦" };
        public static readonly Color GlyphFlash = new Color(0.9f, 0.65f, 0.2f);

        readonly List<ExhibitAction> actions = new List<ExhibitAction>();
        int revealed;
        Vector3[] stringRest;
        Quaternion canopyRest;
        readonly Coroutine[] vibrating = new Coroutine[7];

        public override IList<ExhibitAction> Actions { get { return actions; } }

        public override string Hint
        {
            get
            {
                if (revealed == 0) return "拨一根弦，诗句会一个字一个字亮起";
                return revealed < Glyphs ? "已亮 " + revealed + " / 10 个字" : "";
            }
        }

        protected override bool IsComplete { get { return revealed >= Glyphs; } }

        protected override void Awake()
        {
            for (int i = 0; i < 7; i++) actions.Add(new ExhibitAction("string_" + i, Names[i]));
            actions.Add(new ExhibitAction("melody", "弹一曲"));
            stringRest = new Vector3[strings.Length];
            for (int i = 0; i < strings.Length; i++) if (strings[i] != null) stringRest[i] = strings[i].localPosition;
            if (canopy != null) canopyRest = canopy.localRotation;
            base.Awake();
        }

        protected override void ResetVisuals()
        {
            revealed = 0;
            StopAllCoroutines(); // 弦的余振（基类的动画协程已先停）
            for (int i = 0; i < strings.Length; i++)
            {
                vibrating[i] = null;
                if (strings[i] != null && stringRest != null) strings[i].localPosition = stringRest[i];
            }
            foreach (var g in glyphs)
                if (g != null)
                {
                    g.SetActive(false);
                    g.transform.localScale = Vector3.one;
                    SetEmission(g.GetComponent<Renderer>(), Color.black);
                }
            if (canopy != null) canopy.localRotation = canopyRest;
            StopFx(needlesFx);
        }

        protected override void RefreshActions()
        {
            for (int i = 0; i < 7; i++)
            {
                actions[i].enabled = true;
                actions[i].primary = false;
            }
            actions[7].enabled = true;
            actions[7].primary = revealed < Glyphs;
        }

        void Update()
        {
            if (canopy != null && IsComplete && !Paused)
                canopy.localRotation = canopyRest * Quaternion.Euler(0f, 0f, 2.5f * Mathf.Sin(Time.time * 1.3f));
        }

        protected override IEnumerator Run(string actionId)
        {
            if (actionId == "melody")
            {
                foreach (int s in MelodyStrings)
                {
                    Pluck(s);
                    yield return Wait(MelodyInterval);
                }
            }
            else
            {
                Pluck(actionId[actionId.Length - 1] - '0');
                yield return Wait(PluckBusy);
            }
            if (IsComplete && needlesFx != null && !needlesFx.isPlaying) needlesFx.Play(true);
        }

        void Pluck(int index)
        {
            if (index < 0 || index >= strings.Length) return;
            PlaySound(notes[index]);
            if (vibrating[index] != null) StopCoroutine(vibrating[index]);
            vibrating[index] = StartCoroutine(Vibrate(index));
            if (revealed < Glyphs)
            {
                var g = glyphs[revealed];
                revealed++;
                if (g != null) StartCoroutine(Reveal(g));
                RefreshAll();
            }
        }

        IEnumerator Vibrate(int index)
        {
            var s = strings[index];
            var rest = stringRest[index];
            yield return Tween(1.2f, f => s.localPosition = rest + Vector3.forward * (0.0016f * (1f - f) * Mathf.Sin(f * 1.2f * 2f * Mathf.PI * 14f)));
            s.localPosition = rest;
            vibrating[index] = null;
        }

        IEnumerator Reveal(GameObject g)
        {
            g.SetActive(true);
            var r = g.GetComponent<Renderer>();
            yield return Tween(0.5f, f =>
            {
                g.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, f);
                SetEmission(r, GlyphFlash * (1f - f));
            });
        }
    }
}
