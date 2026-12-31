using System.Collections.Generic;
using Hud.Core;
using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>One step of an entrance: a canvas that fades in, and the widgets on it.</summary>
    public readonly struct EntranceTarget
    {
        public readonly CanvasGroup Group;
        /// <summary>The widget roots a glitch shifts sideways. Null for none.</summary>
        public readonly IReadOnlyList<RectTransform> Roots;

        public EntranceTarget(CanvasGroup group, IReadOnlyList<RectTransform> roots = null)
        {
            Group = group;
            Roots = roots;
        }
    }

    /// <summary>
    /// Powers the HUD up once, in the style of the theme's <see cref="ThemeTokens.Enter"/>: the first
    /// target (the frame) comes first, then the others one after another. It only ever lays a fraction
    /// over what the widgets show, so they go on updating their texts and values underneath.
    /// </summary>
    public sealed class EntranceMotion
    {
        readonly List<EntranceTarget> targets = new List<EntranceTarget>();
        readonly List<Vector2[]> resting = new List<Vector2[]>();
        /// <summary>How far each label has typed, so that a changed text never loses characters.</summary>
        readonly Dictionary<TMP_Text, int> typed = new Dictionary<TMP_Text, int>();
        // Looked up again every tick: widgets create and destroy rows as they run.
        readonly List<TMP_Text> labels = new List<TMP_Text>();
        readonly List<IRevealable> fills = new List<IRevealable>();
        EnterMotion motion;
        float seconds, stagger, total, gap;
        long startMs;

        public bool Running { get; private set; }

        public void Begin(ThemeTokens theme, IReadOnlyList<EntranceTarget> steps, HudTime now)
        {
            Finish();
            if (theme.EnterSeconds <= 0f || steps.Count == 0) return;

            motion = theme.Enter;
            seconds = theme.EnterSeconds;
            stagger = theme.EnterStaggerSeconds;
            gap = theme.Gap;
            total = Delay(steps.Count - 1) + seconds;
            startMs = now.UtcMs;
            for (int i = 0; i < steps.Count; i++)
            {
                targets.Add(steps[i]);
                var roots = steps[i].Roots;
                var places = new Vector2[roots == null ? 0 : roots.Count];
                for (int r = 0; r < places.Length; r++)
                    if (roots[r] != null) places[r] = roots[r].anchoredPosition;
                resting.Add(places);
            }
            Running = true;
            if (motion == EnterMotion.Glitch) VisorEffects.Kick(0.4f);
            Show(0f);
        }

        public void Tick(HudTime now)
        {
            if (!Running) return;
            float elapsed = (now.UtcMs - startMs) / 1000f;
            // A clock that went back, or a sleep longer than the entrance, ends it.
            if (elapsed < 0f || elapsed >= total) Finish();
            else Show(elapsed);
        }

        /// <summary>Puts everything at rest at once. Does nothing when no entrance is running.</summary>
        public void Finish()
        {
            if (!Running) return;
            for (int i = 0; i < targets.Count; i++) Apply(i, 1f);
            Running = false;
            targets.Clear();
            resting.Clear();
            typed.Clear();
            labels.Clear();
            fills.Clear();
        }

        float Delay(int step) { return step == 0 ? 0f : seconds + (step - 1) * stagger; }

        void Show(float elapsed)
        {
            for (int i = 0; i < targets.Count; i++) Apply(i, Mathf.Clamp01((elapsed - Delay(i)) / seconds));
        }

        /// <summary>Shows one step <paramref name="t"/> of the way in; at 1 it is exactly at rest.</summary>
        void Apply(int step, float t)
        {
            var group = targets[step].Group;
            if (group != null)
            {
                // Lit early where there is something else to watch. Alpha only rises: no strobe.
                bool early = motion == EnterMotion.Sequence || motion == EnterMotion.TypeOn;
                group.alpha = Mathf.Clamp01(early ? t * 2f : t);
                if (motion == EnterMotion.Sequence) Fill(group, t);
                else if (motion == EnterMotion.TypeOn) Type(group, t);
            }
            if (motion == EnterMotion.Glitch) Shift(step, t);
        }

        void Fill(CanvasGroup group, float t)
        {
            group.GetComponentsInChildren(true, fills);
            for (int i = 0; i < fills.Count; i++) fills[i].Reveal = t;
        }

        void Type(CanvasGroup group, float t)
        {
            group.GetComponentsInChildren(true, labels);
            foreach (var label in labels)
            {
                if (t >= 1f)
                {
                    label.maxVisibleCharacters = int.MaxValue;
                    continue;
                }
                int length = label.text == null ? 0 : label.text.Length;
                int before;
                typed.TryGetValue(label, out before);
                int count = Mathf.Max(before, Mathf.CeilToInt(t * length));
                typed[label] = count;
                label.maxVisibleCharacters = count;
            }
        }

        /// <summary>Three short sideways jumps, right, left and right, then home.</summary>
        void Shift(int step, float t)
        {
            var roots = targets[step].Roots;
            if (roots == null) return;
            float side = 0f;
            if (t > 0f && t < 0.75f) side = (int)(t * 4f) == 1 ? -gap : gap;
            var places = resting[step];
            for (int i = 0; i < places.Length; i++)
                if (roots[i] != null) roots[i].anchoredPosition = places[i] + new Vector2(side, 0f);
        }
    }
}
