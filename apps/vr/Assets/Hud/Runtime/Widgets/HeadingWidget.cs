using System;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// A compass tape that slides as the head turns, with the bearing under its centre marker (over it
    /// on the sill). The headset has no compass of its own: "north" is the direction the wearer set, or
    /// with a paired phone the one aligned to its compass or found from walking. Strip sections only.
    /// </summary>
    public sealed class HeadingWidget : WidgetBase
    {
        /// <summary>Degrees of turn shown across the full content width.</summary>
        const float TapeDegrees = 120f;
        const int StepDegrees = 15;
        const float FadeFraction = 0.35f;     // outer part of each half of the tape that fades out
        const float MinorTickRatio = 0.5f;    // of a cardinal or intercardinal tick
        const float LineRatio = 1.25f;        // line height for a font size
        const float MarkerScale = 1.5f;       // of the theme's gap, the live marker's length
        const float MarkerWeight = 2f;        // of a tape tick's thickness
        const float CrossOffset = 2.5f;       // theme gaps from the marker to each registration mark
        const string NoBearing = "---";

        struct Mark
        {
            public GameObject Root;
            public RectTransform Rect;
            public CanvasRenderer Line, Letters;    // Letters is null between the 45 degree marks
        }

        // One per bearing, so turning never changes any text and allocates nothing.
        readonly Mark[] marks = new Mark[360 / StepDegrees];
        PhoneSensorService service;
        TMP_Text bearing, cardinal, source;    // cardinal and source are null where not shown
        bool builtAlign, builtCaption;
        NorthSource shownSource;
        RectTransform tape;
        Camera head;
        float tapeHalfWidth, unitsPerDegree, edge;
        int shownBearing;
        string shownCardinal;

        bool AlignShown { get { return service.IsPresent && State.UsePhoneNorth; } }

        bool CaptionShown
        {
            get
            {
                var from = service.NorthSource;
                return AlignShown || from == NorthSource.Aligned || from == NorthSource.Walking;
            }
        }

        protected override void Build()
        {
            service = Ctx.Service<PhoneSensorService>();
            builtAlign = AlignShown;
            builtCaption = CaptionShown;
            cardinal = source = null;
            shownBearing = -1;
            shownCardinal = null;
            // Everything is measured from the visor's outer edge: the top, or the bottom on the sill.
            edge = Ctx.Anchor == SectionAnchor.Bottom ? 0f : 1f;

            float gap = Ui.Theme.Gap;
            float letterHeight = Ui.FontSize(TextStyle.Small) * LineRatio;
            float letterWidth = Ui.FontSize(TextStyle.Small) * 2f;
            float width = Ctx.ContentSize.x;
            unitsPerDegree = width / TapeDegrees;
            tapeHalfWidth = (width - letterWidth) * 0.5f;    // letters stay inside the content

            float depth = gap + letterHeight;
            // The marks slide, so the tape has one steady patch rather than one that follows them.
            tape = global::Hud.Ui.Node(Root, "Tape");
            tape.gameObject.AddComponent<PatchArea>();
            Place(tape, 0f, 0f, new Vector2(width, depth));

            // The line the marks hang from.
            var baseline = Ui.Rail(tape).rectTransform;
            Place(baseline, 0f, 0f, new Vector2(width, baseline.sizeDelta.y));

            for (int i = 0; i < marks.Length; i++)
                marks[i] = CreateMark(i * StepDegrees, gap, letterWidth, letterHeight);

            // As long as the height allows, so that the value row below stays inside.
            float rowHeight = Mathf.Max(ValueHeight, Ui.Theme.ControlHeight);
            float captionHeight = builtCaption ? letterHeight : 0f;
            float reach = Mathf.Clamp(Ctx.ContentSize.y - depth - rowHeight - captionHeight, gap, gap * MarkerScale);
            var marker = Ui.Tick(Root, true, reach);
            Ui.SetLive(marker.GetComponent<Image>(), true);
            Place(marker, 0f, depth, new Vector2(marker.sizeDelta.x * MarkerWeight, reach));

            // Registration marks either side fix the eye on where the tape is read.
            for (int side = -1; side <= 1; side += 2)
                Place(Ui.Cross(Root, reach).rectTransform, side * gap * CrossOffset, depth, new Vector2(reach, reach));

            BuildValueRow(depth + reach);
        }

        /// <summary>With a caption under it the bearing gives up its spare line height: figures have no descenders.</summary>
        float ValueHeight
        {
            get
            {
                float font = Ui.FontSize(TextStyle.Value);
                return builtCaption ? Mathf.Max(font, Ui.Theme.ControlHeight) : font * LineRatio;
            }
        }

        void BuildValueRow(float depth)
        {
            float gap = Ui.Theme.Gap;
            var button = Ui.Button(Root, "Set north", SetNorth);
            float buttonHeight = global::Hud.Ui.Layout(button).preferredHeight;
            float valueHeight = ValueHeight;
            float rowHeight = Mathf.Max(valueHeight, buttonHeight);
            float buttonDepth = depth + (rowHeight - buttonHeight) * 0.5f;
            PlaceButton(button, 1f, buttonDepth);

            bearing = Ui.Label(Root, NoBearing, TextStyle.Value, TextAlignmentOptions.Center);
            bearing.name = "Value bearing";
            // Sized by hand, so the kit's ellipsis would hide the whole value in a font with tall lines.
            bearing.overflowMode = TextOverflowModes.Overflow;
            float valueWidth = bearing.GetPreferredValues("000\u00B0").x;
            float valueDepth = depth + (rowHeight - valueHeight) * 0.5f;
            Place(bearing.rectTransform, 0f, valueDepth, new Vector2(valueWidth + gap, valueHeight));

            float alignWidth = 0f;
            if (builtAlign)
            {
                var align = Ui.Button(Root, "Align", () => service.Align());
                alignWidth = global::Hud.Ui.Layout(align).preferredWidth;
                PlaceButton(align, 0f, buttonDepth);
            }

            // Before the value, so the button keeps the whole far end of the row.
            var letters = Ui.Label(Root, "", TextStyle.Small, TextAlignmentOptions.Right);
            float captionWidth = letters.GetPreferredValues("NW").x + gap;
            // How far the letters' outer side is from the centre; Align takes the near end of the row.
            float lettersReach = valueWidth * 0.5f + gap + captionWidth;
            if (builtAlign && alignWidth + lettersReach > Ctx.ContentSize.x * 0.5f)
                global::Hud.Ui.Remove(letters.transform);
            else
            {
                cardinal = letters;
                Place(cardinal.rectTransform, -(valueWidth + captionWidth) * 0.5f - gap, valueDepth,
                    new Vector2(captionWidth, valueHeight));
            }

            if (builtCaption) BuildSource(valueDepth + valueHeight);
        }

        void PlaceButton(Button button, float side, float depth)
        {
            var size = global::Hud.Ui.Layout(button);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(side, edge);
            rect.sizeDelta = new Vector2(size.preferredWidth, size.preferredHeight);
            rect.anchoredPosition = new Vector2(0f, FromEdge(depth));
        }

        /// <summary>Where north came from, under the bearing.</summary>
        void BuildSource(float depth)
        {
            shownSource = service.NorthSource;
            source = Ui.Label(Root, Describe(shownSource), TextStyle.Small, TextAlignmentOptions.Center);
            source.name = "Source";
            source.overflowMode = TextOverflowModes.Overflow;
            Place(source.rectTransform, 0f, depth,
                new Vector2(Ctx.ContentSize.x, Ui.FontSize(TextStyle.Small) * LineRatio));
        }

        string Describe(NorthSource from)
        {
            switch (from)
            {
                case NorthSource.ByHand: return "North set by hand";
                case NorthSource.Aligned: return "North from phone";
                case NorthSource.Walking: return "North from walking";
                // A north set by hand in an earlier session is still the one drawn.
                default: return State.NorthYawDegrees != 0f ? "North set by hand" : "North not set";
            }
        }

        Mark CreateMark(int degrees, float tickLength, float letterWidth, float letterHeight)
        {
            var node = global::Hud.Ui.Node(tape, "Mark");
            Place(node, 0f, 0f, Vector2.zero);

            bool named = degrees % 45 == 0;
            var line = Ui.Tick(node, true, named ? tickLength : tickLength * MinorTickRatio);
            Place(line, 0f, 0f, line.sizeDelta);

            CanvasRenderer letters = null;
            if (named)
            {
                var label = Ui.Label(node, HeadingMath.Cardinal(degrees), TextStyle.Small,
                    TextAlignmentOptions.Center, degrees % 90 == 0 ? Ui.Text : Ui.Muted);
                label.overflowMode = TextOverflowModes.Overflow;
                Place(label.rectTransform, 0f, tickLength, new Vector2(letterWidth, letterHeight));
                letters = label.canvasRenderer;
            }

            node.gameObject.SetActive(false);
            return new Mark
            {
                Root = node.gameObject, Rect = node,
                Line = line.GetComponent<Image>().canvasRenderer, Letters = letters
            };
        }

        float FromEdge(float depth) { return edge > 0f ? -depth : depth; }

        /// <summary>Places an element by its offset from the centre and its depth in from the outer edge.</summary>
        void Place(RectTransform rt, float x, float depth, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, edge);
            rt.sizeDelta = size;
            rt.anchoredPosition = new Vector2(x, FromEdge(depth));
        }

        public override void Frame(HudTime now)
        {
            if (!FindHead())
            {
                ShowNoHeading();
                return;
            }

            float heading = HeadingMath.Heading(HeadPose.Yaw(head.transform), service.NorthYawDegrees);
            DrawTape(heading);

            // Rounded the same way FormatBearing does it, so the string is only built on a change.
            int degrees = (int)Math.Round(heading, MidpointRounding.AwayFromZero) % 360;
            if (degrees != shownBearing)
            {
                shownBearing = degrees;
                bearing.text = HeadingMath.FormatBearing(heading);
            }

            string point = HeadingMath.Cardinal(heading);
            if (cardinal != null && point != shownCardinal)
            {
                shownCardinal = point;
                cardinal.text = point;
            }
        }

        public override void Tick(HudTime now)
        {
            if (builtAlign != AlignShown || builtCaption != CaptionShown) Rebuild();
            else if (source != null && shownSource != service.NorthSource)
            {
                shownSource = service.NorthSource;
                source.text = Describe(shownSource);
            }
        }

        bool FindHead()
        {
            if (head == null) head = Camera.main;
            return head != null;
        }

        void ShowNoHeading()
        {
            if (shownBearing == -1) return;
            shownBearing = -1;
            shownCardinal = null;
            bearing.text = NoBearing;
            if (cardinal != null) cardinal.text = "";
            for (int i = 0; i < marks.Length; i++) marks[i].Root.SetActive(false);
        }

        void DrawTape(float heading)
        {
            for (int i = 0; i < marks.Length; i++)
            {
                var mark = marks[i];
                float x = HeadingMath.DeltaDegrees(heading, i * StepDegrees) * unitsPerDegree;
                bool shown = Mathf.Abs(x) < tapeHalfWidth;
                if (mark.Root.activeSelf != shown) mark.Root.SetActive(shown);
                if (!shown) continue;

                mark.Rect.anchoredPosition = new Vector2(x, 0f);
                // Renderer alpha fades without rebuilding any mesh.
                float alpha = Mathf.Clamp01((1f - Mathf.Abs(x) / tapeHalfWidth) / FadeFraction);
                mark.Line.SetAlpha(alpha);
                if (mark.Letters != null) mark.Letters.SetAlpha(alpha);
            }
        }

        void SetNorth() { service.SetNorthByHand(); }
    }
}
