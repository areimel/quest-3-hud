using System;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>Fills a column with rows of an edit overlay's buttons, wrapping each row when it is full.</summary>
    internal sealed class ButtonRows
    {
        readonly Ui ui;
        readonly RectTransform column;
        readonly float width;
        readonly TextAnchor align;
        float used;

        /// <summary>The row being filled.</summary>
        public RectTransform Row { get; private set; }

        public ButtonRows(Ui ui, RectTransform column, float width, TextAnchor align)
        {
            this.ui = ui;
            this.column = column;
            this.width = width;
            this.align = align;
        }

        public RectTransform NewRow()
        {
            Row = ui.Row(column, ui.Theme.Gap, align);
            used = 0f;
            return Row;
        }

        /// <summary>Adds a button to the current row, or to a new one if it is full.</summary>
        public Button Put(string label, Action onClick, bool emphasised = false, bool ownRow = false)
        {
            if (ownRow && used > 0f) NewRow();
            var button = ui.Button(Row, label, onClick, emphasised);
            // A long list of names is cut short rather than pushed off the section.
            float wide = Mathf.Min(button.GetComponent<LayoutElement>().preferredWidth, width);
            Ui.Layout(button, width: wide);
            if (used > 0f && used + wide > width)
            {
                NewRow();
                button.transform.SetParent(Row, false);
            }
            used += wide + ui.Theme.Gap;
            return button;
        }
    }
}
