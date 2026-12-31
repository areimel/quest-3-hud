using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// The row kinds of the settings panel. Every row is a control's height plus a gap, with its label
    /// on the left and its control in a column of one width on the right.
    /// </summary>
    public sealed class SettingsRows
    {
        const float DisabledAlpha = 0.4f;

        readonly Ui ui;
        readonly Transform column;
        readonly float labelWidth, controlWidth;
        readonly Action beforePress;

        /// <param name="beforePress">Runs before every row control does its job.</param>
        public SettingsRows(Ui ui, Transform column, float labelWidth, float controlWidth, Action beforePress)
        {
            this.ui = ui;
            this.column = column;
            this.labelWidth = labelWidth;
            this.controlWidth = controlWidth;
            this.beforePress = beforePress;
        }

        public static float Height(Ui ui) { return ui.Theme.ControlHeight + ui.Theme.Gap; }

        /// <summary>The titled dialog plate, filling the canvas, which takes <paramref name="size"/>.</summary>
        public static HudDialog Plate(Ui ui, RectTransform canvas, Vector2 size, string title, string note)
        {
            canvas.sizeDelta = size;
            var plate = global::Hud.Ui.Stretch(global::Hud.Ui.Node(canvas, "Plate"));
            return ui.Dialog(plate, title, note);
        }

        /// <summary>
        /// The panel's width, from its longest label and longest value, and the two column widths.
        /// Leaves <paramref name="canvas"/> empty.
        /// </summary>
        public static float Measure(Ui ui, RectTransform canvas, float maxWidth, IEnumerable<string> labels,
            IEnumerable<string> cycled, IEnumerable<string> slid, IEnumerable<string> shared,
            out float labelWidth, out float controlWidth)
        {
            float gap = ui.Theme.Gap, side = ui.Theme.ControlHeight, edges = 2f * global::Hud.Ui.Padding;
            var title = ui.Label(canvas, "", TextStyle.Title);
            var button = ui.Label(canvas, "", TextStyle.Small);
            var body = ui.Label(canvas, "", TextStyle.Body);

            labelWidth = Widest(title, labels);
            float cycle = Widest(button, cycled) + 2f * gap;
            float slider = Widest(body, slid) + 2f * (side + gap);
            // A line of three equal buttons must hold its longest name too.
            float line = 3f * (Widest(button, shared) + 2f * gap) + 2f * gap;
            float inside = Mathf.Max(labelWidth + gap + Mathf.Max(cycle, slider), line);
            float width = Mathf.Min(maxWidth, inside + edges);
            controlWidth = width - edges - labelWidth - gap;

            global::Hud.Ui.Clear(canvas);       // the labels were only for measuring
            return width;
        }

        static float Widest(TMP_Text probe, IEnumerable<string> texts)
        {
            float widest = 0f;
            foreach (var text in texts) widest = Mathf.Max(widest, probe.GetPreferredValues(text).x);
            return Mathf.Ceil(widest);
        }

        // ---- Values ----------------------------------------------------------------------

        /// <summary>One step of a tenth, held within limits.</summary>
        public static float Tenths(float value, int step, float min, float max)
        {
            return Mathf.Clamp(Mathf.Round(value * 10f + step) / 10f, min, max);
        }

        public static string Number(float value, string format)
        {
            return value.ToString(format, CultureInfo.InvariantCulture);
        }

        public static string Percent(float value)
        {
            return Number(Mathf.RoundToInt(value * 100f), "0") + "%";
        }

        // ---- Rows ------------------------------------------------------------------------

        /// <summary>
        /// A button showing the current value; pressing it moves to the next one. A disabled one is
        /// dimmed and lets the ray through to the plate.
        /// </summary>
        public void Cycle(string label, string value, Action next, bool emphasised = false, bool enabled = true)
        {
            var row = Labelled(label);
            var button = Press(row, value, next, emphasised);
            global::Hud.Ui.Layout(button, width: controlWidth);
            if (enabled) return;
            var group = row.gameObject.AddComponent<CanvasGroup>();
            group.alpha = DisabledAlpha;
            group.interactable = false;
            group.blocksRaycasts = false;
        }

        /// <summary>An "On" / "Off" button, emphasised while on.</summary>
        public void Toggle(string label, bool on, Action flip)
        {
            Cycle(label, on ? "On" : "Off", flip, on);
        }

        /// <summary>
        /// A slider between - and + buttons. <paramref name="commit"/> receives the new value: on release
        /// of a drag, and at once for a button, which moves one <paramref name="step"/>.
        /// </summary>
        public void Slider(string label, float value, float min, float max, float step,
            Func<float, string> format, Action<float> commit)
        {
            var row = Labelled(label);
            float side = ui.Theme.ControlHeight;
            Action<float> apply = changed => { beforePress(); commit(changed); };
            Action<int> nudge = direction => commit(Mathf.Clamp(value + direction * step, min, max));
            global::Hud.Ui.Layout(Press(row, "-", () => nudge(-1)), width: side);
            var slider = ui.Slider(row, min, max, step, value, format, apply);
            global::Hud.Ui.Layout(slider, width: controlWidth - 2f * (side + ui.Theme.Gap));
            global::Hud.Ui.Layout(Press(row, "+", () => nudge(1)), width: side);
        }

        /// <summary>An unlabelled row, for buttons that share its width.</summary>
        public RectTransform Line()
        {
            var row = ui.Row(column, ui.Theme.Gap, TextAnchor.MiddleCenter);
            global::Hud.Ui.Layout(row, height: Height(ui), flexHeight: 0f);
            return row;
        }

        /// <summary>A button taking an equal share of its row.</summary>
        public Button Share(Transform row, string label, Action action, bool emphasised = false)
        {
            var button = Press(row, label, action, emphasised);
            global::Hud.Ui.Layout(button, width: 0f, flexWidth: 1f);
            return button;
        }

        /// <summary>
        /// A row of two small lines of text across the panel. Each is cut with an ellipsis to fit,
        /// so that text never widens the panel.
        /// </summary>
        public void Lines(string first, string second)
        {
            float width = labelWidth + ui.Theme.Gap + controlWidth, height = Height(ui);
            var block = ui.Column(Line(), 0f);
            global::Hud.Ui.Layout(block, width: width, height: height);
            foreach (var text in new[] { first, second })
            {
                var label = ui.Label(block, "", TextStyle.Small);
                label.overflowMode = TextOverflowModes.Overflow;    // an ellipsis of TMP's own can hide a low line
                label.text = Fit(label, text ?? "", width);
                global::Hud.Ui.Layout(label, width: width, height: height / 2f);
            }
        }

        static string Fit(TMP_Text probe, string text, float width)
        {
            if (probe.GetPreferredValues(text).x <= width) return text;
            int low = 0, high = text.Length;        // the longest start that fits with the ellipsis
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (probe.GetPreferredValues(text.Substring(0, middle) + "\u2026").x <= width) low = middle;
                else high = middle - 1;
            }
            return text.Substring(0, low) + "\u2026";
        }

        RectTransform Labelled(string label)
        {
            var row = Line();
            global::Hud.Ui.Layout(ui.Label(row, label, TextStyle.Title), width: labelWidth);
            return row;
        }

        Button Press(Transform row, string label, Action action, bool emphasised = false)
        {
            return ui.Button(row, label, () => { beforePress(); action(); }, emphasised);
        }
    }
}
