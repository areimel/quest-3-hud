using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>Bars, the ring gauge and the history graph.</summary>
    public sealed partial class Ui
    {
        /// <summary>Lit thickness of a dial's ring as a share of its diameter.</summary>
        const float DialThickness = 0.1f;
        /// <summary>How much of the lit thickness the unlit ring keeps, as on a bar.</summary>
        const float DialUnlit = 0.3f;
        /// <summary>Share of the lit ring's thickness that is its bright core.</summary>
        const float DialCore = 0.36f;
        /// <summary>Reach of the light beside a dial's ring, as a share of its lit thickness.</summary>
        const float DialReach = 0.9f;
        /// <summary>Opacity of the dark edge that keeps lit shapes visible against a bright wall.</summary>
        const float EdgeAlpha = 0.45f;

        Color EdgeColor
        {
            get
            {
                var edge = PatchColor;
                edge.a = EdgeAlpha;
                return edge;
            }
        }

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

            var mesh = AddGraphic<HudBarMesh>(root);
            mesh.raycastTarget = false;
            mesh.color = color;
            mesh.Style(vertical, Theme.BarSegments, Theme.SegmentGap, RailColor, EdgeColor, Text, Theme.BarCore, LineGlow);
            // The mesh is no ink to PatchFit, so the whole gauge asks for its smoke.
            root.gameObject.AddComponent<PatchArea>();
            return new HudBar(root, mesh);
        }

        float DialLit(float diameter) { return Mathf.Max(Theme.RailWidth * 2f, diameter * DialThickness); }

        /// <summary>A square ring gauge of a fixed size, with a value label in the middle.</summary>
        public HudDial Dial(Transform parent, float diameter)
        {
            var root = Node(parent, "Dial");
            root.sizeDelta = new Vector2(diameter, diameter);
            Layout(root, width: diameter, height: diameter, flexWidth: 0f, flexHeight: 0f);

            // A column stretches its children sideways, so the ring keeps its own square in the middle.
            var face = Node(root, "Face");
            face.sizeDelta = new Vector2(diameter, diameter);
            face.gameObject.AddComponent<PatchArea>();

            float lit = DialLit(diameter), unlit = lit * DialUnlit, core = lit * DialCore;
            float reach = lit * DialReach, outer = diameter + 2f * reach, glow = LineGlow;

            var track = DialRing(face, ShapeSprites.LitRing(outer, unlit, reach + (lit - unlit) * 0.5f, 0f), RailColor, reach);
            track.fillAmount = HudDial.Sweep;
            var fill = DialRing(face, ShapeSprites.LitRing(outer, lit, reach, glow), Primary, reach);
            var heart = DialRing(face, ShapeSprites.Ring(diameter, core, (lit - core) * 0.5f), CoreOf(Primary), 0f);
            var reveal = face.gameObject.AddComponent<RevealFill>();
            reveal.Bind(fill, heart);

            var value = Label(face, "", TextStyle.Body, TextAlignmentOptions.Center);
            value.overflowMode = TextOverflowModes.Overflow;
            Stretch(value.rectTransform);
            return new HudDial(this, root, value, fill, heart, reveal);
        }

        /// <summary>
        /// A ring that fills clockwise, turned so that it starts at the bottom left. Its square may
        /// reach <paramref name="outset"/> beyond the face, to hold light.
        /// </summary>
        Image DialRing(RectTransform face, Sprite sprite, Color color, float outset)
        {
            var image = Block(face, color);
            image.sprite = sprite;
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Radial360;
            image.fillOrigin = (int)Image.Origin360.Bottom;
            image.fillClockwise = true;
            var rt = Stretch(image.rectTransform, -outset, -outset, -outset, -outset);
            // Half the gap, clockwise from the bottom.
            rt.localRotation = Quaternion.Euler(0f, 0f, -180f * (1f - HudDial.Sweep));
            return image;
        }

        /// <summary>A history graph that takes the spare width of its row or column.</summary>
        public HudTrace Trace(Transform parent, float height)
        {
            var rt = Node(parent, "Trace");
            var trace = AddGraphic<HudTrace>(rt);
            trace.color = Primary;
            trace.raycastTarget = false;
            trace.Style(Theme.RailWidth, RailColor, EdgeColor, Text, Theme.BarCore, LineGlow);
            rt.gameObject.AddComponent<PatchArea>();
            Layout(rt, height: height, flexWidth: 1f, flexHeight: 0f);
            return trace;
        }
    }
}
