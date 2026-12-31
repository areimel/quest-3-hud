using System;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>A segmented gauge per reading over a scale of quarters. Network speed has no maximum, so
    /// only its figure shows.</summary>
    public sealed class BarsSkin : TableSkin
    {
        /// <summary>Gauge thickness in theme gaps.</summary>
        const float ThicknessGaps = 1.5f;
        /// <summary>Shortest continuous gauge, in list rows.</summary>
        const float MinRows = 1.5f;
        /// <summary>Height of the scale in theme gaps, and the least that still reads.</summary>
        const float ScaleGaps = 0.5f, MinScaleGaps = 0.85f, ClearGaps = 0.35f;
        /// <summary>Quarters, with a long tick at each end and the middle.</summary>
        const int ScaleSteps = 4, HalfSteps = 2;

        protected override bool Graphs(ResourceDefinition definition)
        {
            return !SkinParts.IsRate(definition);
        }

        protected override float MinLength(Ui ui, bool strip)
        {
            // Each segment keeps at least a unit of light beside the gap to its neighbour.
            if (ui.Theme.BarSegments > 0) return ui.Theme.BarSegments * (ui.Theme.RailWidth + 1f);
            return ui.Theme.RowHeight * MinRows;
        }

        protected override float Thickness(Ui ui, float room)
        {
            return Mathf.Min(ui.Theme.Gap * ThicknessGaps, room);
        }

        protected override void AddScale(Ui ui, RectTransform rect, float below)
        {
            if (below < ui.Theme.Gap * MinScaleGaps) return;
            // A clear strip keeps the ticks from reading as part of the bar.
            float clear = ui.Theme.Gap * ClearGaps;
            float height = Mathf.Min(ui.Theme.Gap * ScaleGaps, below - clear);
            var rt = (RectTransform)ui.Ruler(rect, false, 0f, height, ScaleSteps, HalfSteps).transform;
            // Hung from the gauge's lower edge, as long as it is.
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -clear);
            rt.sizeDelta = new Vector2(0f, height);
        }

        protected override Action<ResourceReading, bool> CreateGraphic(Ui ui, Transform parent, float thickness,
            out RectTransform rect)
        {
            var bar = ui.Gauge(parent, false, thickness);
            rect = bar.Root;
            return (reading, high) =>
            {
                bar.SetColor(high ? ui.Alert : ui.Primary);
                bar.Set(reading != null && reading.Fraction.HasValue ? reading.Fraction.Value : 0f);
            };
        }
    }
}
