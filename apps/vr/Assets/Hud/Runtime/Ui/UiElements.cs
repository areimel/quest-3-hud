using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>Text, gauges and controls.</summary>
    public sealed partial class Ui
    {
        const float ButtonPadding = 8f;
        /// <summary>Share of the live colour in the wash behind an emphasised button.</summary>
        const float LiveWash = 0.22f;
        const float RestingOutline = 0.7f, PressedOutline = 0.45f;
        const float ControlFadeSeconds = 0.05f;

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

        /// <summary>A horizontal gauge that takes the spare width of its row or column.</summary>
        public HudBar Bar(Transform parent, float height = 8f, Color? color = null)
        {
            return BuildGauge(parent, false, height, color ?? Primary);
        }

        /// <summary>
        /// A thin gauge that takes the spare length of its parent. Put a vertical one in a
        /// <see cref="Row"/>: a column stretches its children sideways.
        /// </summary>
        public HudBar Gauge(Transform parent, bool vertical, float thickness)
        {
            return BuildGauge(parent, vertical, thickness, Primary);
        }

        HudBar BuildGauge(Transform parent, bool vertical, float thickness, Color color)
        {
            var root = Node(parent, vertical ? "Gauge" : "Bar");
            if (vertical) Layout(root, width: thickness, flexWidth: 0f, flexHeight: 1f);
            else Layout(root, height: thickness, flexWidth: 1f, flexHeight: 0f);

            if (Theme.BarSegments <= 0)
            {
                var track = Block(root, RailColor);
                Stretch(track.rectTransform);
                var fill = Block(root, color);
                Stretch(fill.rectTransform);
                return new HudBar(root, null, track, fill, color, RailColor, vertical);
            }

            // Placed by anchors rather than a layout group, so segments cost nothing to lay out and
            // the bar never asks its parent for more room than its thickness.
            int along = vertical ? 1 : 0;
            var segments = new Image[Theme.BarSegments];
            for (int i = 0; i < segments.Length; i++)
            {
                segments[i] = Block(root, color);
                var rt = Stretch(segments[i].rectTransform);
                Vector2 min = Vector2.zero, max = Vector2.one, inset = Vector2.zero;
                min[along] = i / (float)segments.Length;
                max[along] = (i + 1) / (float)segments.Length;
                inset[along] = Theme.RailWidth * 0.5f;
                rt.anchorMin = min;
                rt.anchorMax = max;
                rt.offsetMin = inset;
                rt.offsetMax = -inset;
            }
            return new HudBar(root, segments, null, null, color, RailColor, vertical);
        }

        /// <summary>
        /// The one place that makes something pressable. The button goes on <paramref name="target"/>'s
        /// own object, which then takes the ray over its whole rectangle and shows hover and press.
        /// Works on labels as well as images: give the label a height of at least a list row.
        /// </summary>
        public Button Pressable(Graphic target, Action onClick)
        {
            target.raycastTarget = true;
            var button = target.gameObject.AddComponent<Button>();
            button.targetGraphic = target;

            // Tints multiply, so they cannot brighten. Outlines rest dimmed and light up under the ray;
            // text must stay readable at rest, so it shifts to the theme's hue instead.
            bool text = target is TMP_Text;
            var colors = button.colors;
            colors.normalColor = text ? Color.white : new Color(1f, 1f, 1f, RestingOutline);
            colors.highlightedColor = text ? Primary : Color.white;
            colors.pressedColor = new Color(1f, 1f, 1f, PressedOutline);
            colors.selectedColor = colors.normalColor;
            colors.fadeDuration = ControlFadeSeconds;
            button.colors = colors;

            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            if (onClick != null) button.onClick.AddListener(() => onClick());
            return button;
        }

        /// <summary>
        /// An outlined button. <paramref name="emphasised"/> draws it in the live colour, for the one
        /// action that is running, selected or awaiting confirmation.
        /// </summary>
        public Button Button(Transform parent, string label, Action onClick, bool emphasised = false, TextStyle style = TextStyle.Small)
        {
            var outline = AddImage(Node(parent, "Button " + label));
            var rt = outline.rectTransform;
            Shape(outline, smallOutline, emphasised ? LiveColor : Primary);
            var button = Pressable(outline, onClick);

            // Dark glass behind the label, or a wash of the live colour.
            Color wash = emphasised ? LiveColor : PatchColor;
            if (emphasised) wash.a = LiveWash;
            var fill = AddImage(Stretch(Node(rt, "Fill")));
            Shape(fill, smallFill, wash);
            fill.raycastTarget = false;

            var text = Label(rt, label, style, TextAlignmentOptions.Center, emphasised ? LiveColor : Text);
            if (emphasised) SetFont(text, true, style);
            Stretch(text.rectTransform, ButtonPadding * 0.5f, 0f, ButtonPadding * 0.5f, 0f);

            float height = Mathf.Max(Theme.ControlHeight, FontSize(style) + ButtonPadding);
            Layout(rt, width: Mathf.Max(height, text.GetPreferredValues(label).x + 2f * ButtonPadding), height: height);
            return button;
        }

        /// <summary>
        /// A tick box. Returns the button; call <see cref="SetChecked"/> to change its mark. The box
        /// takes <paramref name="size"/> in the layout, but the ray can hit a full control's area
        /// around it, so rows of boxes should be a control's height apart.
        /// </summary>
        public Button Checkbox(Transform parent, bool on, Action onClick, float size = 14f)
        {
            // The box itself is the button, with the larger target as its child.
            var box = AddImage(Node(parent, "Checkbox"));
            var rt = box.rectTransform;
            Shape(box, smallOutline, Primary);
            var button = Pressable(box, onClick);

            float outset = -Mathf.Max(0f, (Theme.ControlHeight - size) * 0.5f);
            var hit = AddImage(Stretch(Node(rt, "Hit"), outset, outset, outset, outset));
            hit.color = Color.clear;
            float inset = Mathf.Max(Theme.StrokeWidth, 1f) * 2f;
            var mark = AddImage(Stretch(Node(rt, "Mark"), inset, inset, inset, inset));
            Shape(mark, smallFill, Primary);
            mark.raycastTarget = false;
            mark.enabled = on;

            Layout(rt, width: size, height: size);
            return button;
        }

        public static void SetChecked(Button checkbox, bool on)
        {
            var mark = checkbox.transform.Find("Mark");
            if (mark != null) mark.GetComponent<Image>().enabled = on;
        }
    }
}
