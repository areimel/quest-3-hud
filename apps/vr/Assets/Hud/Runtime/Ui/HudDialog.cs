using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>The parts of a titled dialog, created by <see cref="Ui.Dialog(RectTransform, string, string)"/>.</summary>
    public sealed class HudDialog
    {
        /// <summary>The padded area under the title strip.</summary>
        public RectTransform Content { get; }
        public TMP_Text Title { get; }
        /// <summary>At the right of the strip; empty until written.</summary>
        public TMP_Text Note { get; }

        internal HudDialog(RectTransform content, TMP_Text title, TMP_Text note)
        {
            Content = content;
            Title = title;
            Note = note;
        }
    }
}
