using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>The ring gauge and the history graph.</summary>
    public sealed partial class Ui
    {
        /// <summary>Lit thickness of a dial's ring as a share of its diameter.</summary>
        const float DialThickness = 0.1f;
        /// <summary>How much of the lit thickness the unlit ring keeps, as on a bar.</summary>
        const float DialUnlit = 0.3f;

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

            float lit = Mathf.Max(Theme.RailWidth * 2f, diameter * DialThickness);
            float unlit = lit * DialUnlit;
            var track = DialRing(face, ShapeSprites.Ring(diameter, unlit, (lit - unlit) * 0.5f), RailColor);
            track.fillAmount = HudDial.Sweep;
            var fill = DialRing(face, ShapeSprites.Ring(diameter, lit), Primary);

            var value = Label(face, "", TextStyle.Body, TextAlignmentOptions.Center);
            value.overflowMode = TextOverflowModes.Overflow;
            Stretch(value.rectTransform);
            return new HudDial(root, value, fill);
        }

        /// <summary>A ring that fills clockwise, turned so that it starts at the bottom left.</summary>
        Image DialRing(RectTransform face, Sprite sprite, Color color)
        {
            var image = Block(face, color);
            image.sprite = sprite;
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Radial360;
            image.fillOrigin = (int)Image.Origin360.Bottom;
            image.fillClockwise = true;
            var rt = Stretch(image.rectTransform);
            // Half the gap, clockwise from the bottom.
            rt.localRotation = Quaternion.Euler(0f, 0f, -180f * (1f - HudDial.Sweep));
            return image;
        }

        /// <summary>A history graph that takes the spare width of its row or column.</summary>
        public HudTrace Trace(Transform parent, float height)
        {
            var rt = Node(parent, "Trace");
            var trace = rt.gameObject.AddComponent<HudTrace>();
            if (bent)
            {
                trace.material = VisorMaterials.Ui;
                rt.gameObject.AddComponent<VisorMeshEffect>();
            }
            trace.color = Primary;
            trace.raycastTarget = false;
            trace.Style(Theme.RailWidth, RailColor);
            rt.gameObject.AddComponent<PatchArea>();
            Layout(rt, height: height, flexWidth: 1f, flexHeight: 0f);
            return trace;
        }
    }
}
