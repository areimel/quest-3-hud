using System;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// A compass tape that scrolls as the head turns. "North" is whatever direction the wearer set,
    /// because the headset has no real compass. Strip slots only.
    /// </summary>
    public sealed class HeadingWidget : WidgetBase
    {
        const float WindowDegrees = 90f;
        const int StepDegrees = 15;
        const int PoolSize = 9;              // a 90 degree window shows at most 7 ticks
        const float Gap = 8f;
        const float FadeFraction = 0.35f;    // outer part of each half of the tape that fades out

        sealed class TickMark
        {
            public GameObject Root;
            public RectTransform Rect;
            public Image Line;
            public TMP_Text Label;
            public string Shown;
        }

        readonly TickMark[] pool = new TickMark[PoolSize];
        TMP_Text bearing, cardinal;
        Camera head;
        float tapeWidth;
        int shownBearing;
        string shownCardinal;

        protected override void Build()
        {
            shownBearing = -1;
            shownCardinal = null;
            float scale = Ui.Theme.FontScale;

            // Right end: the button, with the numeric readout to its left.
            var button = Ui.Button(Root, "SET N", SetNorth);
            float buttonWidth = Mathf.Max(52f, global::Hud.Ui.Layout(button).preferredWidth);
            Place((RectTransform)button.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                Vector2.zero, new Vector2(buttonWidth, 28f));

            float readoutWidth = 64f * scale;
            var readout = global::Hud.Ui.Node(Root, "Readout");
            Place(readout, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f),
                new Vector2(-(buttonWidth + Gap), 0f), new Vector2(readoutWidth, 56f));
            bearing = Ui.Label(readout, "---", TextStyle.Value, TextAlignmentOptions.Center);
            Place(bearing.rectTransform, Centre, new Vector2(0.5f, 0f),
                new Vector2(0f, -6f), new Vector2(readoutWidth, 34f * scale));
            cardinal = Ui.Label(readout, "", TextStyle.Body, TextAlignmentOptions.Center, Ui.Muted);
            Place(cardinal.rectTransform, Centre, new Vector2(0.5f, 1f),
                new Vector2(0f, -7f), new Vector2(readoutWidth, 20f * scale));

            tapeWidth = Mathf.Max(100f, Ctx.ContentSize.x - buttonWidth - readoutWidth - 2f * Gap);
            var tape = global::Hud.Ui.Node(Root, "Tape");
            Place(tape, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f),
                Vector2.zero, new Vector2(tapeWidth, 56f));

            for (int i = 0; i < pool.Length; i++) pool[i] = CreateTick(tape, scale);

            var marker = Ui.Block(tape, Ui.Accent);
            Place(marker.rectTransform, Centre, new Vector2(0.5f, 0f),
                new Vector2(0f, 14f), new Vector2(3f, 9f));
        }

        static Vector2 Centre { get { return new Vector2(0.5f, 0.5f); } }

        static void Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }

        TickMark CreateTick(RectTransform tape, float scale)
        {
            var rt = global::Hud.Ui.Node(tape, "Tick");
            Place(rt, Centre, Centre, Vector2.zero, Vector2.zero);

            var line = Ui.Block(rt, Ui.Muted);
            Place(line.rectTransform, Centre, new Vector2(0.5f, 1f),
                new Vector2(0f, 12f), new Vector2(2f, 10f));

            var label = Ui.Label(rt, "", TextStyle.Title, TextAlignmentOptions.Center);
            Place(label.rectTransform, Centre, new Vector2(0.5f, 1f),
                new Vector2(0f, -8f), new Vector2(34f * scale, 18f * scale));

            rt.gameObject.SetActive(false);
            return new TickMark { Root = rt.gameObject, Rect = rt, Line = line, Label = label, Shown = "" };
        }

        public override void Frame(HudTime now)
        {
            if (!FindHead())
            {
                ShowNoHeading();
                return;
            }

            float heading = HeadingMath.Heading(HeadPose.Yaw(head.transform), State.NorthYawDegrees);
            DrawTape(heading);

            // Rounded the same way FormatBearing does it, so the string is only built on a change.
            int degrees = (int)Math.Round(heading, MidpointRounding.AwayFromZero) % 360;
            if (degrees != shownBearing)
            {
                shownBearing = degrees;
                bearing.text = HeadingMath.FormatBearing(heading);
            }

            string point = HeadingMath.Cardinal(heading);
            if (point != shownCardinal)
            {
                shownCardinal = point;
                cardinal.text = point;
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
            bearing.text = "---";
            cardinal.text = "";
            for (int i = 0; i < pool.Length; i++) pool[i].Root.SetActive(false);
        }

        void DrawTape(float heading)
        {
            var visible = HeadingMath.VisibleTicks(heading, WindowDegrees, StepDegrees);
            float halfWidth = tapeWidth * 0.5f;

            for (int i = 0; i < pool.Length; i++)
            {
                var tick = pool[i];
                bool used = i < visible.Count;
                if (tick.Root.activeSelf != used) tick.Root.SetActive(used);
                if (!used) continue;

                var mark = visible[i];
                float x = mark.OffsetDegrees / WindowDegrees * tapeWidth;
                tick.Rect.anchoredPosition = new Vector2(x, 0f);
                float alpha = Mathf.Clamp01((1f - Mathf.Abs(x) / halfWidth) / FadeFraction);

                var lineColor = mark.Major ? Ui.Primary : Ui.Muted;
                lineColor.a *= alpha;
                tick.Line.color = lineColor;
                tick.Line.rectTransform.sizeDelta = new Vector2(2f, mark.Major ? 18f : 10f);

                var labelColor = Ui.Primary;
                labelColor.a *= alpha;
                tick.Label.color = labelColor;
                if (tick.Shown != mark.Label)
                {
                    tick.Shown = mark.Label;
                    tick.Label.text = mark.Label;
                }
            }
        }

        void SetNorth()
        {
            if (!FindHead()) return;
            State.NorthYawDegrees = HeadPose.Yaw(head.transform);
            Ctx.SaveState();
        }
    }
}
