using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>A number and what it is, created by <see cref="Ui.Readout"/>.</summary>
    public sealed class HudReadout
    {
        public RectTransform Root { get; }
        public TMP_Text Value { get; }
        public TMP_Text Caption { get; }

        internal HudReadout(RectTransform root, TMP_Text value, TMP_Text caption)
        {
            Root = root;
            Value = value;
            Caption = caption;
        }
    }
}
