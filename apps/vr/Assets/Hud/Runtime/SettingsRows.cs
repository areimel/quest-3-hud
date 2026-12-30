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

        /// <summary>
        /// The dialog plate, hanging from <paramref name="top"/> above the canvas's middle. Returns the
        /// column to put rows in.
        /// </summary>
        public static RectTransform Plate(Ui ui, RectTransform canvas, Vector2 size, float top, float slack)
        {
            canvas.sizeDelta = new Vector2(size.x, size.y + slack);
            var plate = global::Hud.Ui.Node(canvas, "Plate");
            plate.anchorMin = plate.anchorMax = new Vector2(0.5f, 0.5f);
            plate.pivot = new Vector2(0.5f, 1f);
            plate.anchoredPosition = new Vector2(0f, top);
            plate.sizeDelta = size;
            return ui.Column(ui.Dialog(plate), 0f);
        }

        /// <summary>
        /// The panel's width, from its longest label and longest value, and the two column widths.
        /// Leaves <paramref name="canvas"/> empty.
        /// </summary>
        public static float Measure(Ui ui, RectTransform canvas, float maxWidth, IEnumerable<string> labels,
            IEnumerable<string> cycled, IEnumerable<string> stepped, IEnumerable<string> shared,
            out float labelWidth, out float controlWidth)
        {
            float gap = ui.Theme.Gap, side = ui.Theme.ControlHeight, edges = 2f * global::Hud.Ui.Padding;
            var title = ui.Label(canvas, "", TextStyle.Title);
            var button = ui.Label(canvas, "", TextStyle.Small);
            var body = ui.Label(canvas, "", TextStyle.Body);

            labelWidth = Widest(title, labels);
            float cycle = Widest(button, cycled) + 2f * gap;
            float stepper = Widest(body, stepped) + 2f * (side + gap);
            // A line of three equal buttons must hold its longest name too.
            float line = 3f * (Widest(button, shared) + 2f * gap) + 2f * gap;
            float inside = Mathf.Max(labelWidth + gap + Mathf.Max(cycle, stepper), line);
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

        /// <summary>A button showing the current value; pressing it moves to the next one.</summary>
        public void Cycle(string label, string value, Action next, bool emphasised = false)
        {
            var button = Press(Labelled(label), value, next, emphasised);
            global::Hud.Ui.Layout(button, width: controlWidth);
        }

        /// <summary>An "On" / "Off" button, emphasised while on.</summary>
        public void Toggle(string label, bool on, Action flip)
        {
            Cycle(label, on ? "On" : "Off", flip, on);
        }

        /// <summary>A value between - and + buttons. <paramref name="step"/> receives -1 or 1.</summary>
        public void Stepper(string label, string value, Action<int> step)
        {
            var row = Labelled(label);
            float side = ui.Theme.ControlHeight;
            global::Hud.Ui.Layout(Press(row, "-", () => step(-1)), width: side);
            var text = ui.Label(row, value, TextStyle.Body, TextAlignmentOptions.Center);
            global::Hud.Ui.Layout(text, width: controlWidth - 2f * (side + ui.Theme.Gap));
            global::Hud.Ui.Layout(Press(row, "+", () => step(1)), width: side);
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
