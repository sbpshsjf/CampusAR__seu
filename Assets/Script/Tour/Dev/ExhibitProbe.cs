#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using SRTP.Tour.Exhibits;
using UnityEngine;

namespace SRTP.Tour.Dev
{
    /// <summary>回归检查用的探针展品（只在编辑器里存在）：一个 1 s 的动作，期间放循环声；做过一次就算完成。</summary>
    public sealed class ExhibitProbe : TourExhibit
    {
        public const string ActionId = "probe";
        public AudioClip loopClip;
        /// <summary>当前动作已经走过的时间（受暂停影响）。</summary>
        public float Elapsed { get; private set; }

        readonly List<ExhibitAction> actions = new List<ExhibitAction> { new ExhibitAction(ActionId, "探针") };
        bool done;

        public override IList<ExhibitAction> Actions { get { return actions; } }
        public override string Hint { get { return done ? "完成" : "点探针"; } }
        protected override bool IsComplete { get { return done; } }

        protected override void ResetVisuals()
        {
            done = false;
            Elapsed = 0f;
        }

        protected override void RefreshActions()
        {
            actions[0].enabled = true;
            actions[0].primary = !done;
        }

        protected override IEnumerator Run(string actionId)
        {
            Elapsed = 0f;
            if (loopClip != null) StartLoop(loopClip);
            yield return Tween(1f, f => Elapsed = f);
            StopLoop();
            done = true;
        }
    }
}
#endif
