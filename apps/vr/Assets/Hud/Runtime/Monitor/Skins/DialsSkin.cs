using System.Collections.Generic;
using Hud.Core;
using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// A ring gauge per reading in a grid against the section's outer edge, the figure inside and the
    /// label under it. Network speed has no maximum, so it is a plain figure in a cell of the same size.
    /// </summary>
    public sealed class DialsSkin : IResourceSkin
    {
        /// <summary>Share of the diameter the widest figure may take across the middle.</summary>
        const float FigureShare = 0.76f;
        /// <summary>Least diameter in figure lines, so that a rate fits on two.</summary>
        const float MinLines = 2.2f;
        /// <summary>Largest diameter in list rows.</summary>
        const float MaxRows = 3.25f;

        /// <summary>Space between rows, as a share of the theme's gap: the label already parts them.</summary>
        const float RowGapShare = 0.5f;
        /// <summary>Quarters around the ring. No tick comes to three or nine o'clock, where the figure
        /// is widest.</summary>
        const int RingSteps = 4, HalfSteps = 2;

        sealed class Entry
        {
            public ReadingText Text;
            public HudDial Dial;    // null for a plain figure
        }

        readonly List<Entry> entries = new List<Entry>();
        ResourceSkinContext context;
        float[] labelWidths;
        float captionHeight, figureHeight;

        public void Build(ResourceSkinContext skinContext)
        {
            context = skinContext;
            entries.Clear();
            var ui = context.Ui;
            float width = context.ContentSize.x, height = context.ContentSize.y, gap = ui.Theme.Gap;
            captionHeight = SkinParts.LineHeight(context, TextStyle.Small);
            figureHeight = SkinParts.LineHeight(context, TextStyle.Body);
            labelWidths = new float[context.Ids.Count];
            for (int i = 0; i < labelWidths.Length; i++)
                labelWidths[i] = SkinParts.Width(context, TextStyle.Small, ResourceCatalog.Find(context.Ids[i]).Label);

            // A rate has no ring around it, so its two lines may use the whole cell.
            float ringed = SkinParts.Width(context, TextStyle.Body, SkinParts.Ringed) / FigureShare;
            float plain = SkinParts.Width(context, TextStyle.Body, SkinParts.StackedRates);
            float smallest = Mathf.Ceil(Mathf.Max(Mathf.Max(ringed, plain), figureHeight * MinLines));
            smallest = Mathf.Floor(Mathf.Min(smallest, height - captionHeight, width));

            // As many as fit at the smallest size, then as large as that many allow.
            int count = context.Ids.Count;
            while (count > 1 && !Fits(count, smallest)) count--;
            float diameter = smallest, largest = ui.Theme.RowHeight * MaxRows;
            while (diameter + 1f <= largest && Fits(count, diameter + 1f)) diameter += 1f;

            float cell = CellWidth(count, diameter), cellHeight = diameter + captionHeight;
            int columns = Mathf.Clamp(Mathf.FloorToInt((width + gap) / (cell + gap)), 1, count);
            int rows = (count + columns - 1) / columns;
            float rowGap = gap * RowGapShare, blockHeight = rows * cellHeight + (rows - 1) * rowGap;
            for (int i = 0; i < count; i++)
            {
                // Each row is aligned on its own, so a short last row still hugs the edge.
                int row = i / columns, inRow = Mathf.Min(columns, count - row * columns);
                var origin = SkinParts.Origin(context, inRow * cell + (inRow - 1) * gap, blockHeight);
                AddCell(context.Ids[i], origin.x + (i - row * columns) * (cell + gap),
                    origin.y + row * (cellHeight + rowGap), cell, diameter);
            }
        }

        float CellWidth(int count, float diameter)
        {
            float cell = diameter;
            for (int i = 0; i < count; i++) cell = Mathf.Max(cell, labelWidths[i]);
            return cell;
        }

        bool Fits(int count, float diameter)
        {
            float gap = context.Ui.Theme.Gap, rowGap = gap * RowGapShare;
            int columns = Mathf.FloorToInt((context.ContentSize.x + gap) / (CellWidth(count, diameter) + gap));
            int rows = Mathf.FloorToInt((context.ContentSize.y + rowGap) / (diameter + captionHeight + rowGap));
            return columns * rows >= count;
        }

        void AddCell(string id, float x, float y, float cell, float diameter)
        {
            var definition = ResourceCatalog.Find(id);
            var entry = new Entry();
            if (SkinParts.IsRate(definition))
            {
                var plain = SkinParts.Label(context, "Value " + id, "", TextStyle.Body,
                    TextAlignmentOptions.Center, x, y, cell, diameter);
                entry.Text = new ReadingText(id, plain, null, true);
            }
            else
            {
                float left = x + (cell - diameter) * 0.5f;
                entry.Dial = context.Ui.Dial(context.Root, diameter);
                SkinParts.Place(entry.Dial.Root, left, y, diameter, diameter);
                context.Ui.ArcTicks(entry.Dial.Root, RingSteps, HalfSteps);
                var value = entry.Dial.Value;
                value.name = "Value " + id;
                // One line across the middle, leaving the gap of the ring free for the alert mark.
                var rt = value.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(diameter, figureHeight);
                float markHeight = (diameter - figureHeight) * 0.5f;
                var mark = SkinParts.Label(context, "Mark " + id, SkinParts.AlertMark, TextStyle.Body,
                    TextAlignmentOptions.Center, left, y + diameter - markHeight, diameter, markHeight);
                entry.Text = new ReadingText(id, value, mark);
            }
            SkinParts.Label(context, "Label " + id, definition.Label, TextStyle.Small,
                TextAlignmentOptions.Center, x, y + diameter, cell, captionHeight);
            entries.Add(entry);
        }

        public void Show(ResourceSnapshot snapshot)
        {
            var ui = context.Ui;
            for (int i = 0; i < entries.Count; i++)
            {
                bool high;
                var reading = entries[i].Text.Show(ui, snapshot, out high);
                var dial = entries[i].Dial;
                if (dial == null) continue;
                dial.SetColor(high ? ui.Alert : ui.Primary);
                dial.Set(reading != null && reading.Fraction.HasValue ? reading.Fraction.Value : 0f);
            }
        }
    }
}
