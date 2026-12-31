using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }

    /// <summary>The etched line work of the visor, and the readouts that hang off it.</summary>
    public sealed partial class Ui
    {
        /// <summary>How much of a bracket its angled part takes. Square themes have none.</summary>
        const float BracketChamfer = 0.4f;
        /// <summary>Lines inside a readout are quieter than the frame around the visor.</summary>
        const float InnerLineStrength = 0.6f;

        // ---- Lines -----------------------------------------------------------------------

        /// <summary>Strength of the soft light beside lines. None where the HUD is drawn flat.</summary>
        float LineGlow { get { return bent && VisorMaterials.Available ? VisorEffects.Current.Glow : 0f; } }

        /// <summary>A glowing line's quad is wider, to make room for the light; the line itself is not.</summary>
        float GlowThickness(float glow) { return Theme.RailWidth / ShapeSprites.CoreShare(glow); }

        /// <summary>The drawn thickness of a line, including its dark edge.</summary>
        float LineThickness { get { return Theme.RailWidth / ShapeSprites.LineCore; } }

        /// <summary>
        /// A long thin line that stretches along its axis and fades out at its ends. In a row or column
        /// it takes the spare length; elsewhere it runs through the middle of its parent.
        /// </summary>
        public Image Rail(Transform parent, bool vertical = false, LineFade fade = LineFade.Both)
        {
            var image = LineImage(parent, "Rail", vertical, fade);
            image.color = RailAt(InnerLineStrength);
            var rt = image.rectTransform;
            rt.anchorMin = vertical ? new Vector2(0.5f, 0f) : new Vector2(0f, 0.5f);
            rt.anchorMax = vertical ? new Vector2(0.5f, 1f) : new Vector2(1f, 0.5f);
            rt.sizeDelta = vertical ? new Vector2(LineThickness, 0f) : new Vector2(0f, LineThickness);
            if (vertical) Layout(image, width: LineThickness, flexWidth: 0f, flexHeight: 1f);
            else Layout(image, height: LineThickness, flexWidth: 1f, flexHeight: 0f);
            return image;
        }

        /// <summary>A short solid mark tying a readout to a rail. Length 0 uses the theme's gap.</summary>
        public RectTransform Tick(Transform parent, bool vertical = true, float length = 0f)
        {
            if (length <= 0f) length = Theme.Gap;
            var image = LineImage(parent, "Tick", vertical, LineFade.None);
            var size = vertical ? new Vector2(LineThickness, length) : new Vector2(length, LineThickness);
            image.rectTransform.sizeDelta = size;
            Layout(image, size.x, size.y, 0f, 0f);
            return image.rectTransform;
        }

        /// <summary>
        /// A short angled corner mark, pinned to that corner of its parent and ignored by rows and
        /// columns. Its two arms are <paramref name="size"/> long.
        /// </summary>
        public RectTransform Bracket(Transform parent, Corner which, float size)
        {
            bool right = which == Corner.TopRight || which == Corner.BottomRight;
            bool top = which == Corner.TopLeft || which == Corner.TopRight;
            var rt = Node(parent, "Bracket");
            var corner = new Vector2(right ? 1f : 0f, top ? 1f : 0f);
            rt.anchorMin = rt.anchorMax = rt.pivot = corner;
            rt.sizeDelta = new Vector2(size, size);
            rt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

            // Drawn from the corner, which is this node's origin, inwards.
            var inX = new Vector2(right ? -1f : 1f, 0f);
            var inY = new Vector2(0f, top ? -1f : 1f);
            float cut = Theme.Corner == CornerStyle.Square ? 0f : size * BracketChamfer;
            Line(rt, inX * cut, inX * size, LineFade.None);
            Line(rt, inY * cut, inY * size, LineFade.End);
            if (cut > 0f) Line(rt, inX * cut, inY * cut, LineFade.None);
            return rt;
        }

        /// <summary>A line between two points, measured from the parent's own origin (its pivot).</summary>
        internal Image Line(RectTransform parent, Vector2 from, Vector2 to, LineFade fade)
        {
            float glow = LineGlow;
            var image = LineImage(parent, "Line", false, fade);
            if (glow > 0f) image.sprite = ShapeSprites.Line(false, fade, glow);
            return Span(image, parent, from, to, GlowThickness(glow));
        }

        /// <summary>
        /// A stretch of the visor's frame. Its fading ends are <paramref name="taper"/> units long and
        /// narrow to a point, however long the line is. Strength and weight are shares of the theme's
        /// rail opacity and thickness.
        /// </summary>
        internal Image FrameLine(RectTransform parent, Vector2 from, Vector2 to, LineFade fade, float taper,
            float strength = 1f, float weight = 1f)
        {
            bool tapered = fade != LineFade.None && taper >= 1f;
            float glow = LineGlow;
            var image = LineImage(parent, "Frame line", false, LineFade.None);
            if (tapered) Shape(image, ShapeSprites.Taper(taper, fade, glow), RailColor);
            else if (glow > 0f) image.sprite = ShapeSprites.Line(false, LineFade.None, glow);
            image.color = RailAt(strength);
            return Span(image, parent, from, to, GlowThickness(glow) * weight);
        }

        Color RailAt(float strength)
        {
            var color = RailColor;
            color.a *= strength;
            return color;
        }

        static Image Span(Image image, RectTransform parent, Vector2 from, Vector2 to, float thickness)
        {
            var rt = image.rectTransform;
            Vector2 along = to - from;
            rt.anchorMin = rt.anchorMax = parent.pivot;
            rt.anchoredPosition = (from + to) * 0.5f;
            rt.sizeDelta = new Vector2(along.magnitude, thickness);
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(along.y, along.x) * Mathf.Rad2Deg);
            return image;
        }

        Image LineImage(Transform parent, string name, bool vertical, LineFade fade)
        {
            var image = AddImage(Node(parent, name));
            image.sprite = ShapeSprites.Line(vertical, fade);
            image.color = RailColor;
            image.raycastTarget = false;
            return image;
        }

        // ---- Readouts --------------------------------------------------------------------

        /// <summary>
        /// The standard way to show a number: the value, with a small dim caption under it, or before
        /// it when <paramref name="beside"/> is set (for strips).
        /// </summary>
        public HudReadout Readout(Transform parent, string caption, TextStyle valueStyle = TextStyle.Value,
            TextAlignmentOptions align = TextAlignmentOptions.Left, bool beside = false)
        {
            if (beside)
            {
                var row = Row(parent, Theme.Gap, RowAnchor(align));
                row.name = "Readout";
                var before = Label(row, caption, TextStyle.Small, align);
                return new HudReadout(row, Label(row, "", valueStyle, align), before);
            }
            var column = Column(parent, 0f, RowAnchor(align));
            column.name = "Readout";
            // Columns ask for all the spare width, which in a row would push neighbours away.
            Layout(column, flexWidth: 0f, flexHeight: 0f);
            var value = Label(column, "", valueStyle, align);
            return new HudReadout(column, value, Label(column, caption, TextStyle.Small, align));
        }

        /// <summary>
        /// A small caption over its value, with a short tick: beside them towards the side they are
        /// aligned to, or above them when centred.
        /// </summary>
        public HudReadout Tag(Transform parent, string caption, TextStyle value = TextStyle.Body,
            TextAlignmentOptions align = TextAlignmentOptions.Left)
        {
            var anchor = RowAnchor(align);
            var upper = (TextAnchor)((int)anchor - 3);
            bool centred = anchor == TextAnchor.MiddleCenter;
            var root = centred ? Column(parent, 0f, upper) : Row(parent, Theme.Gap * 0.5f, upper);
            root.name = "Tag";
            Layout(root, flexWidth: 0f, flexHeight: 0f);

            float length = FontSize(TextStyle.Small);
            var column = root;
            if (centred)
            {
                // A column stretches its children sideways, so the tick keeps its length in a holder.
                var holder = Row(root, 0f, TextAnchor.MiddleCenter);
                Tick(holder, false, length);
            }
            else
            {
                Tick(root, true, length);
                column = Column(root, 0f, upper);
                if (anchor == TextAnchor.MiddleRight) column.SetAsFirstSibling();
            }
            var above = Label(column, caption, TextStyle.Small, align);
            return new HudReadout(root, Label(column, "", value, align), above);
        }

        static TextAnchor RowAnchor(TextAlignmentOptions align)
        {
            var horizontal = (HorizontalAlignmentOptions)((int)align & 0xFF);
            if (horizontal == HorizontalAlignmentOptions.Right) return TextAnchor.MiddleRight;
            return horizontal == HorizontalAlignmentOptions.Center ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
        }

        /// <summary>Text alignment for a section: towards its outer edge.</summary>
        public static TextAlignmentOptions AlignFor(SectionId section)
        {
            switch (SectionLayout.Get(section).Anchor)
            {
                case SectionAnchor.Left: return TextAlignmentOptions.Left;
                case SectionAnchor.Right: return TextAlignmentOptions.Right;
                default: return TextAlignmentOptions.Center;
            }
        }

        /// <summary>
        /// Row or column alignment for a section: towards its outer edge, hanging down from the brow
        /// rail or sitting up on the sill.
        /// </summary>
        public static TextAnchor AnchorFor(SectionId section)
        {
            var align = AlignFor(section);
            int column = align == TextAlignmentOptions.Left ? 0 : (align == TextAlignmentOptions.Right ? 2 : 1);
            int row = section == SectionId.Centre ? 1 : (VisorFrame.OnSill(section) ? 2 : 0);
            return (TextAnchor)(row * 3 + column);
        }

        // ---- States ----------------------------------------------------------------------

        /// <summary>
        /// Recolours something in place while it is running or selected. <paramref name="resting"/>
        /// defaults to the text colour for labels and the main hue for marks.
        /// </summary>
        public void SetLive(Graphic target, bool on, Color? resting = null)
        {
            target.color = on ? LiveColor : (resting ?? Resting(target));
        }

        /// <summary>
        /// Recolours a readout in place as a warning. Colour alone is not enough for everyone: pass a
        /// <paramref name="mark"/> to show only while the warning is on, or change the wording too.
        /// </summary>
        public void SetAlert(Graphic target, bool on, Graphic mark = null, Color? resting = null)
        {
            target.color = on ? Alert : (resting ?? Resting(target));
            if (mark == null) return;
            mark.color = Alert;
            if (mark.gameObject.activeSelf != on) mark.gameObject.SetActive(on);
        }

        Color Resting(Graphic target) { return target is TMP_Text ? Text : Primary; }
    }
}
