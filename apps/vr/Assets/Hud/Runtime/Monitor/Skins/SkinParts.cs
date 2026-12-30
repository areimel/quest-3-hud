using Hud.Core;
using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>Measuring and placing, shared by the resource skins.</summary>
    static class SkinParts
    {
        public const string AlertMark = "!";

        static readonly string[] Percents = { "100%", ResourceFormat.Unknown };
        // A battery that reaches three digits has other problems.
        static readonly string[] Degrees = { "88\u00B0C", ResourceFormat.Unknown };
        /// <summary>The widest texts inside a ring.</summary>
        public static readonly string[] Ringed = { Percents[0], Degrees[0] };
        /// <summary>The widest texts of a rate with its unit on a second line.</summary>
        public static readonly string[] StackedRates = { "99.9", "kB/s", "MB/s" };
        static readonly string[] Rates = { "999 kB/s", "99.9 MB/s", ResourceFormat.Unknown };

        /// <summary>Whether this is a speed, which has no maximum and a wide figure.</summary>
        public static bool IsRate(ResourceDefinition definition)
        {
            return definition.Unit == ResourceCatalog.BytesPerSecond;
        }

        /// <summary>The widest texts a reading of this kind is expected to show.</summary>
        public static string[] Widest(ResourceDefinition definition)
        {
            if (IsRate(definition)) return Rates;
            return definition.Unit == ResourceCatalog.Celsius ? Degrees : Percents;
        }

        /// <summary>The width of the widest of the texts, rounded up.</summary>
        public static float Width(ResourceSkinContext context, TextStyle style, params string[] texts)
        {
            return Mathf.Ceil(Measure(context, style, texts).x) + 1f;
        }

        /// <summary>The height of one line of text in the theme's font.</summary>
        public static float LineHeight(ResourceSkinContext context, TextStyle style)
        {
            return Mathf.Ceil(Measure(context, style, "Ag").y);
        }

        static Vector2 Measure(ResourceSkinContext context, TextStyle style, params string[] texts)
        {
            var probe = context.Ui.Label(context.Root, "", style);
            var size = Vector2.zero;
            foreach (string text in texts) size = Vector2.Max(size, probe.GetPreferredValues(text));
            Ui.Remove(probe.transform);
            return size;
        }

        /// <summary>A label in a rectangle of its own, measured from the content area's top left.</summary>
        public static TMP_Text Label(ResourceSkinContext context, string name, string text, TextStyle style,
            TextAlignmentOptions align, float x, float y, float width, float height)
        {
            var label = context.Ui.Label(context.Root, text, style, align);
            label.name = name;
            // Sized by hand from measurements, and an ellipsis would hide a whole value in a tall font.
            label.overflowMode = TextOverflowModes.Overflow;
            Place(label.rectTransform, x, y, width, height);
            return label;
        }

        public static void Place(RectTransform rt, float x, float y, float width, float height)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition = new Vector2(x, -y);
        }

        /// <summary>
        /// The top left corner, down being positive, of a block of this size: against the section's
        /// outer edge, hanging from the brow or sitting on the sill.
        /// </summary>
        public static Vector2 Origin(ResourceSkinContext context, float width, float height)
        {
            int anchor = (int)Ui.AnchorFor(context.Section);
            return new Vector2((context.ContentSize.x - width) * (anchor % 3) * 0.5f,
                (context.ContentSize.y - height) * (anchor / 3) * 0.5f);
        }
    }
}
