using System;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>A segmented gauge per reading. Network speed has no maximum, so only its figure shows.</summary>
    public sealed class BarsSkin : TableSkin
    {
        /// <summary>Gauge thickness in theme gaps.</summary>
        const float ThicknessGaps = 1.5f;
        /// <summary>Shortest continuous gauge, in list rows.</summary>
        const float MinRows = 1.5f;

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
