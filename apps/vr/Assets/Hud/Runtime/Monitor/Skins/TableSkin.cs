using System;
using System.Collections.Generic;
using Hud.Core;
using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// Readings as label, graphic and figure: a row each in corners and on the sides, in tidy columns,
    /// or compact cells side by side in a strip. What the graphic is belongs to the skin.
    /// </summary>
    public abstract class TableSkin : IResourceSkin
    {
        /// <summary>Longest graphic and tallest row, in list rows.</summary>
        const float MaxLengthRows = 5f, MaxHeightRows = 1.5f;
        /// <summary>A row hairline's opacity as a share of a rail's.</summary>
        const float HairlineStrength = 0.4f;

        sealed class Entry
        {
            public ReadingText Text;
            public Action<ResourceReading, bool> Graphic;    // null where there is no room or no gauge
        }

        readonly List<Entry> entries = new List<Entry>();
        ResourceSkinContext context;

        /// <summary>Whether this reading gets a graphic.</summary>
        protected abstract bool Graphs(ResourceDefinition definition);

        /// <summary>The least length at which the graphic still reads.</summary>
        protected abstract float MinLength(Ui ui, bool strip);

        /// <summary>The graphic's thickness, given the height there is for it.</summary>
        protected abstract float Thickness(Ui ui, float room);

        /// <summary>Creates the graphic and returns what writes a reading (null if unknown) into it.</summary>
        protected abstract Action<ResourceReading, bool> CreateGraphic(Ui ui, Transform parent, float thickness,
            out RectTransform rect);

        /// <summary>
        /// Lets a skin mark a scale under its placed graphic, within the <paramref name="below"/> units
        /// that are free there.
        /// </summary>
        protected virtual void AddScale(Ui ui, RectTransform rect, float below) { }

        public void Build(ResourceSkinContext skinContext)
        {
            context = skinContext;
            entries.Clear();
            if (context.Size == SlotSize.Strip) BuildStrip(); else BuildRows();
        }

        public void Show(ResourceSnapshot snapshot)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                bool high;
                var reading = entries[i].Text.Show(context.Ui, snapshot, out high);
                if (entries[i].Graphic != null) entries[i].Graphic(reading, high);
            }
        }

        void BuildRows()
        {
            var ui = context.Ui;
            float width = context.ContentSize.x, height = context.ContentSize.y;
            float gap = ui.Theme.Gap, spacing = gap * 0.5f;
            float line = Mathf.Max(SkinParts.LineHeight(context, TextStyle.Small),
                SkinParts.LineHeight(context, TextStyle.Body));
            int count = Mathf.Clamp(Mathf.FloorToInt((height + spacing) / (line + spacing)), 1, context.Ids.Count);
            float row = Mathf.Clamp((height - spacing * (count - 1)) / count, line,
                Mathf.Max(line, ui.Theme.RowHeight * MaxHeightRows));

            // Columns only as wide as what is shown needs. A rate's figure is much wider than the others
            // and never high, so its row has its own split and does not shorten the other graphics.
            float labelWidth = 0f, valueWidth = 0f, rateWidth = 0f;
            bool ratesGraphed = false;
            for (int i = 0; i < count; i++)
            {
                var definition = ResourceCatalog.Find(context.Ids[i]);
                labelWidth = Mathf.Max(labelWidth, SkinParts.Width(context, TextStyle.Small, definition.Label));
                float figure = SkinParts.Width(context, TextStyle.Body, SkinParts.Widest(definition));
                if (!SkinParts.IsRate(definition)) valueWidth = Mathf.Max(valueWidth, figure);
                else
                {
                    rateWidth = Mathf.Max(rateWidth, figure);
                    ratesGraphed = Graphs(definition);
                }
            }
            float mark = SkinParts.Width(context, TextStyle.Body, SkinParts.AlertMark) + spacing;

            // Label, graphic, mark, figure; or label, graphic, figure for a rate.
            float start = labelWidth + gap, minimum = MinLength(ui, false);
            float valuePart = valueWidth > 0f ? mark + valueWidth : 0f;
            float wanted = valuePart > 0f ? Mathf.Max(minimum, ui.Theme.RowHeight * MaxLengthRows) + gap + valuePart : 0f;
            float wantedByRates = rateWidth + (ratesGraphed ? minimum + gap : 0f);
            float block = Mathf.Min(width, start + Mathf.Max(wanted, wantedByRates));
            float length = valuePart > 0f ? block - start - gap - valuePart : 0f;
            float rateLength = ratesGraphed ? block - start - gap - rateWidth : 0f;
            if (length < minimum) length = 0f;
            if (rateLength < minimum) rateLength = 0f;
            if (length <= 0f && rateLength <= 0f) block = Mathf.Min(width, start + Mathf.Max(valuePart, rateWidth));

            var origin = SkinParts.Origin(context, block, count * row + (count - 1) * spacing);
            float right = origin.x + block;
            for (int i = 0; i < count; i++)
            {
                var definition = ResourceCatalog.Find(context.Ids[i]);
                string id = definition.Id;
                float y = origin.y + i * (row + spacing);
                SkinParts.Label(context, "Label " + id, definition.Label, TextStyle.Small,
                    TextAlignmentOptions.Left, origin.x, y, labelWidth, row);

                bool rate = SkinParts.IsRate(definition);
                TMP_Text alert = null;
                float from = right - (rate ? rateWidth : valueWidth);
                if (!rate)
                    alert = SkinParts.Label(context, "Mark " + id, SkinParts.AlertMark, TextStyle.Body,
                        TextAlignmentOptions.Center, from - mark, y, mark, row);
                var value = SkinParts.Label(context, "Value " + id, "", TextStyle.Body,
                    TextAlignmentOptions.Right, from, y, right - from, row);

                var entry = new Entry { Text = new ReadingText(id, value, alert) };
                float graphic = rate ? rateLength : length;
                if (graphic > 0f && Graphs(definition))
                {
                    float thickness = Thickness(ui, row - spacing);
                    RectTransform rect;
                    entry.Graphic = CreateGraphic(ui, context.Root, thickness, out rect);
                    SkinParts.Place(rect, origin.x + start, y + (row - thickness) * 0.5f, graphic, thickness);
                    AddScale(ui, rect, (row - thickness) * 0.5f);
                }
                if (i < count - 1) AddHairline(ui, origin.x, y + row + spacing * 0.5f, block);
                entries.Add(entry);
            }
        }

        /// <summary>A faint line between two rows, so the eye keeps to one from label to figure.</summary>
        void AddHairline(Ui ui, float x, float middle, float width)
        {
            var line = ui.Rail(context.Root);
            var color = line.color;
            color.a *= HairlineStrength;
            line.color = color;
            var rt = line.rectTransform;
            float height = rt.sizeDelta.y;
            SkinParts.Place(rt, x, middle - height * 0.5f, width, height);
        }

        /// <summary>Cells of label over figure over graphic, as many as fit side by side.</summary>
        void BuildStrip()
        {
            var ui = context.Ui;
            float width = context.ContentSize.x, gap = ui.Theme.Gap, cellGap = gap * 1.5f;
            float labelHeight = SkinParts.LineHeight(context, TextStyle.Small);
            float valueHeight = SkinParts.LineHeight(context, TextStyle.Body);
            float room = context.ContentSize.y - labelHeight - valueHeight;
            float thickness = room > 0f ? Thickness(ui, room) : 0f;
            if (thickness < gap * 0.5f) thickness = 0f;
            float mark = SkinParts.Width(context, TextStyle.Body, SkinParts.AlertMark) + gap * 0.5f;

            var widths = new List<float>();
            float used = 0f;
            for (int i = 0; i < context.Ids.Count; i++)
            {
                var definition = ResourceCatalog.Find(context.Ids[i]);
                bool graphed = Graphs(definition);
                float cell = Mathf.Max(SkinParts.Width(context, TextStyle.Small, definition.Label),
                    SkinParts.Width(context, TextStyle.Body, SkinParts.Widest(definition)) + (graphed ? mark : 0f));
                if (graphed && thickness > 0f) cell = Mathf.Max(cell, MinLength(ui, true));
                cell = Mathf.Min(cell, width);
                float needed = used + (i > 0 ? cellGap : 0f) + cell;
                if (i > 0 && needed > width) break;
                used = needed;
                widths.Add(cell);
            }

            var origin = SkinParts.Origin(context, used, labelHeight + valueHeight + thickness);
            float x = origin.x, figureY = origin.y + labelHeight;
            for (int i = 0; i < widths.Count; i++)
            {
                var definition = ResourceCatalog.Find(context.Ids[i]);
                string id = definition.Id;
                bool graphed = Graphs(definition);
                float cell = widths[i];
                SkinParts.Label(context, "Label " + id, definition.Label, TextStyle.Small,
                    TextAlignmentOptions.Center, x, origin.y, cell, labelHeight);

                TMP_Text alert = null;
                float inset = 0f;
                if (graphed)
                {
                    alert = SkinParts.Label(context, "Mark " + id, SkinParts.AlertMark, TextStyle.Body,
                        TextAlignmentOptions.Center, x, figureY, mark, valueHeight);
                    inset = mark;
                }
                var value = SkinParts.Label(context, "Value " + id, "", TextStyle.Body,
                    TextAlignmentOptions.Center, x + inset, figureY, cell - inset, valueHeight);

                var entry = new Entry { Text = new ReadingText(id, value, alert) };
                if (graphed && thickness > 0f)
                {
                    RectTransform rect;
                    entry.Graphic = CreateGraphic(ui, context.Root, thickness, out rect);
                    SkinParts.Place(rect, x, figureY + valueHeight, cell, thickness);
                    AddScale(ui, rect, context.ContentSize.y - figureY - valueHeight - thickness);
                }
                entries.Add(entry);
                x += cell + cellGap;
            }
        }
    }
}
