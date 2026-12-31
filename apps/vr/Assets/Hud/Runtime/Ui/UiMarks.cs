using Hud.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>The fills <see cref="Ui.Pattern(RectTransform, PatternKind, Color)"/> can tile, as a theme names them.</summary>
    public enum PatternKind { None, Halftone, Checker }

    /// <summary>Instrument marks: tick rulers, brackets, registration marks and tiled fills.</summary>
    public sealed partial class Ui
    {
        /// <summary>Default size of a registration mark in theme gaps.</summary>
        const float CrossGaps = 1.7f;
        /// <summary>Space between a dial's lit ring and the ticks inside it.</summary>
        const float ArcGap = 1.5f;

        /// <summary>
        /// A ruler of <paramref name="divisions"/> equal steps with a longer tick every
        /// <paramref name="major"/>th. A horizontal one hangs its ticks from its top edge, a vertical
        /// one centres them. Position 0 is the left or the bottom. A <paramref name="length"/> of 0
        /// takes the spare length of a row or column.
        /// </summary>
        public HudTicks Ruler(Transform parent, bool vertical, float length, float thickness, int divisions, int major = 5)
        {
            var rt = Node(parent, "Ruler");
            rt.sizeDelta = vertical ? new Vector2(thickness, length) : new Vector2(length, thickness);
            float fixedLength = length > 0f ? length : -1f, flex = length > 0f ? 0f : 1f;
            if (vertical) Layout(rt, width: thickness, height: fixedLength, flexWidth: 0f, flexHeight: flex);
            else Layout(rt, width: fixedLength, height: thickness, flexWidth: flex, flexHeight: 0f);
            var ticks = AddTicks(rt);
            ticks.Line(vertical, divisions, major);
            return ticks;
        }

        /// <summary>
        /// Ticks just inside a dial's ring, around its three quarter sweep from the bottom left. Pass
        /// the dial's root or face: the ticks stretch to it and are not turned.
        /// </summary>
        public HudTicks ArcTicks(RectTransform face, int divisions, int major)
        {
            var rt = Stretch(Node(face, "Ticks"));
            rt.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            float diameter = Mathf.Min(face.rect.width, face.rect.height);
            if (diameter <= 0f) diameter = Mathf.Min(face.sizeDelta.x, face.sizeDelta.y);
            var ticks = AddTicks(rt);
            ticks.Arc(HudDial.Sweep, DialLit(diameter) + ArcGap, divisions, major);
            return ticks;
        }

        HudTicks AddTicks(RectTransform rt)
        {
            var ticks = AddGraphic<HudTicks>(rt);
            ticks.raycastTarget = false;
            ticks.color = RailColor;
            ticks.Style(Theme.RailWidth, LiveColor, EdgeColor, LineGlow);
            return ticks;
        }

        /// <summary>A bracket at each corner of <paramref name="parent"/>, in the live colour if asked.</summary>
        public void Brackets(RectTransform parent, float arm, bool live = false)
        {
            for (var which = Corner.TopLeft; which <= Corner.BottomRight; which++)
            {
                var bracket = Bracket(parent, which, arm);
                if (!live) continue;
                foreach (var line in bracket.GetComponentsInChildren<Image>(true)) line.color = LiveColor;
            }
        }

        /// <summary>
        /// A <c>+</c> registration mark in the middle of its parent, ignored by rows and columns; move
        /// it by its anchors. A <paramref name="size"/> of 0 takes the size from the theme's gap.
        /// </summary>
        public Image Cross(Transform parent, float size = 0f)
        {
            if (size <= 0f) size = Theme.Gap * CrossGaps;
            var image = AddImage(Node(parent, "Cross"));
            image.sprite = ShapeSprites.Cross();
            image.color = RailColor;
            image.raycastTarget = false;
            image.rectTransform.sizeDelta = new Vector2(size, size);
            image.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            return image;
        }

        /// <summary>
        /// A tiled fill stretched over <paramref name="area"/>, beneath what is already there.
        /// <see cref="PatternKind.None"/> gives a disabled image.
        /// </summary>
        public Image Pattern(RectTransform area, PatternKind kind, Color tint)
        {
            var image = AddImage(Stretch(Node(area, "Pattern")));
            image.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            image.rectTransform.SetAsFirstSibling();
            image.raycastTarget = false;
            image.color = tint;
            image.enabled = kind != PatternKind.None;
            if (kind == PatternKind.None) return image;
            image.sprite = kind == PatternKind.Checker ? ShapeSprites.Checker() : ShapeSprites.Halftone();
            image.type = Image.Type.Tiled;
            return image;
        }

        /// <summary>As above, with the pattern as <see cref="ThemeTokens.PanelPattern"/> names it.</summary>
        public Image Pattern(RectTransform area, PanelPattern kind, Color tint)
        {
            return Pattern(area, (PatternKind)(int)kind, tint);
        }
    }
}
