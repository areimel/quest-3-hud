using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>The soft patch behind readouts, and the opaque dialog chrome of menus and tools.</summary>
    public sealed partial class Ui
    {
        /// <summary>Arm of a dialog's corner brackets as a share of a control's height.</summary>
        const float DialogArm = 0.4f;
        /// <summary>How far the brackets stand off the plate.</summary>
        const float BracketOutset = 3f;
        /// <summary>Narrowest dialog tab, and its width in strokes.</summary>
        const float DialogTabWidth = 3.5f, DialogTabStrokes = 2f;
        /// <summary>Reach of the light around a dialog, and its opacity at full glow.</summary>
        const float SkirtReach = 9f, SkirtStrength = 0.6f;
        /// <summary>Room above and below the text in a title strip.</summary>
        const float StripPadding = 10f;

        /// <summary>
        /// A readout area drawn straight on the glass: no card and no border, only soft dark smoke
        /// that hugs each piece of text put inside. Returns the padded area to put content in.
        /// </summary>
        public RectTransform Panel(RectTransform parent, float padding = Padding)
        {
            var patch = AddImage(Node(parent, "Patch"));
            patch.color = PatchColor;
            patch.raycastTarget = false;
            var content = Stretch(Node(parent, "Content"), padding, padding, padding, padding);
            patch.gameObject.AddComponent<PatchFit>().Follow(content, patch, Theme.PatchFeather);
            return content;
        }

        /// <summary>
        /// The themed opaque plate with its outline, side tab and corner brackets, for what is read and
        /// pressed over everything else: settings, edit overlays and a visor mode's panels. It stops the
        /// ray reaching what is underneath. Returns the padded area to put content in.
        /// </summary>
        public RectTransform Dialog(RectTransform parent, float padding = Padding)
        {
            Plate(parent);
            return Stretch(Node(parent, "Content"), padding, padding, padding, padding);
        }

        /// <summary>
        /// A dialog with a title strip: the title at the left, a note such as a page count at the right,
        /// and a divider under them. Its content area is <see cref="DialogChrome"/> shorter than the
        /// dialog, and narrower by twice <see cref="Padding"/>.
        /// </summary>
        public HudDialog Dialog(RectTransform parent, string title, string note = null)
        {
            Plate(parent);
            float height = StripHeight;
            var strip = Node(parent, "Header");
            strip.anchorMin = new Vector2(0f, 1f);
            strip.anchorMax = Vector2.one;
            strip.pivot = new Vector2(0.5f, 1f);
            strip.offsetMin = new Vector2(0f, -height);
            strip.offsetMax = Vector2.zero;

            if (Theme.PanelPattern != PanelPattern.None && Theme.PatternOpacity > 0f)
            {
                var tint = Primary;
                tint.a = Theme.PatternOpacity;
                var area = Stretch(Node(strip, "Fill"), Theme.StrokeWidth, Theme.StrokeWidth, Theme.StrokeWidth, 0f);
                // Inside the corners, which a tiled rectangle would otherwise stick out of.
                float corner = Theme.Corner == CornerStyle.Square ? 0f : Theme.CornerRadius * 0.6f;
                area.offsetMin += new Vector2(corner, 0f);
                area.offsetMax -= new Vector2(corner, 0f);
                Pattern(area, Theme.PanelPattern, tint);
            }

            var line = Divider(strip).rectTransform;
            line.anchorMin = Vector2.zero;
            line.anchorMax = new Vector2(1f, 0f);
            line.anchoredPosition = Vector2.zero;
            line.sizeDelta = new Vector2(-2f * Padding, LineThickness);

            var words = Stretch(Node(strip, "Words"), Padding + DialogTabWidth, 0f, Padding + DialogTabWidth, 0f);
            var row = Row(words, Theme.Gap, TextAnchor.MiddleLeft);
            var heading = Label(row, title, TextStyle.Title);
            Layout(heading, width: 0f, flexWidth: 1f);
            var side = Label(row, note, TextStyle.Small, TextAlignmentOptions.Right);
            Layout(side, flexWidth: 0f);

            var content = Stretch(Node(parent, "Content"), Padding, height + Padding, Padding, Padding);
            return new HudDialog(content, heading, side);
        }

        /// <summary>Height the titled chrome takes from a dialog: the strip and the padding around the content.</summary>
        public float DialogChrome { get { return StripHeight + 2f * Padding; } }

        float StripHeight { get { return Mathf.Max(Theme.RowHeight, FontSize(TextStyle.Small) + StripPadding); } }

        /// <summary>Light, plate, outline, tab and brackets: everything behind a dialog's content.</summary>
        void Plate(RectTransform parent)
        {
            float glow = LineGlow;
            if (glow > 0f)
            {
                var light = AddImage(Stretch(Node(parent, "Skirt"), -SkirtReach, -SkirtReach, -SkirtReach, -SkirtReach));
                var color = Primary;
                color.a = glow * SkirtStrength;
                Shape(light, ShapeSprites.Skirt(Theme.Corner, Theme.CornerRadius, SkirtReach), color);
                light.fillCenter = false;
                light.raycastTarget = false;
            }

            var plate = AddImage(Stretch(Node(parent, "Backplate")));
            Shape(plate, fillSprite, Backplate);

            if (Theme.StrokeWidth > 0f)
            {
                var outline = AddImage(Stretch(Node(parent, "Outline")));
                Shape(outline, outlineSprite, Primary);
                outline.raycastTarget = false;
            }

            float o = BracketOutset, arm = Theme.ControlHeight * DialogArm;
            var chrome = Stretch(Node(parent, "Chrome"), -o, -o, -o, -o);
            if (Theme.DialogTab != DialogTab.None)
            {
                float x = Theme.DialogTab == DialogTab.Left ? 0f : 1f;
                var tab = Block(chrome, Primary).rectTransform;
                tab.anchorMin = new Vector2(x, 0f);
                tab.anchorMax = new Vector2(x, 1f);
                tab.pivot = new Vector2(x, 0.5f);
                tab.anchoredPosition = new Vector2(x > 0f ? -o : o, 0f);
                // Short of the corners, which belong to the brackets.
                tab.sizeDelta = new Vector2(Mathf.Max(DialogTabWidth, Theme.StrokeWidth * DialogTabStrokes), -2f * (arm + o));
            }
            Brackets(chrome, arm);
        }
    }
}
