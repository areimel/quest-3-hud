using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>Text and plain blocks.</summary>
    public sealed partial class Ui
    {
        /// <summary>Figures are drawn without kerning, which would undo their equal widths.</summary>
        static readonly List<OTL_FeatureTag> NoFontFeatures = new List<OTL_FeatureTag>();

        public TMP_Text Label(Transform parent, string text, TextStyle style = TextStyle.Body,
            TextAlignmentOptions align = TextAlignmentOptions.Left, Color? color = null)
        {
            var rt = Node(parent, "Label");
            var label = rt.gameObject.AddComponent<TextMeshProUGUI>();
            bool figures = style == TextStyle.Value || style == TextStyle.Hero;
            SetFont(label, figures || style == TextStyle.Title, style);
            if (figures) label.fontFeatures = NoFontFeatures;
            label.fontSize = FontSize(style);
            label.alignment = align;
            label.color = color ?? (style == TextStyle.Title ? Primary : (style == TextStyle.Small ? Muted : Text));
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.raycastTarget = false;
            label.richText = false;
            if (style == TextStyle.Title)
            {
                label.characterSpacing = Theme.TitleSpacing;
                if (Theme.UppercaseTitles) label.fontStyle = FontStyles.UpperCase;
            }
            label.text = text ?? "";
            return label;
        }

        /// <summary>Always sets the material too: a font on its own has no halo and is not bent.</summary>
        void SetFont(TMP_Text label, bool heavy, TextStyle style)
        {
            var asset = heavy ? fontBold : font;
            label.font = asset;
            var material = VisorMaterials.Text(asset, Theme, bent, FontSize(style));
            if (material != null) label.fontSharedMaterial = material;
        }

        /// <summary>A plain themed rectangle, for ticks and markers.</summary>
        public Image Block(Transform parent, Color color, bool shaped = false)
        {
            var rt = Node(parent, "Block");
            var image = AddImage(rt);
            if (shaped) Shape(image, smallFill, color); else image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>A thin line across a column, fading out at both ends.</summary>
        public Image Divider(Transform parent) { return Rail(parent); }
    }
}
