using System;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>The last minute of each reading as a small graph, network speed against its recent peak.</summary>
    public sealed class TraceSkin : TableSkin
    {
        /// <summary>Shortest graph, in list rows: in a row, and in a strip's cell.</summary>
        const float MinRows = 1.5f, MinStripRows = 2.25f;
        /// <summary>Tallest graph, in list rows.</summary>
        const float MaxHeightRows = 1.5f;

        protected override bool Graphs(ResourceDefinition definition) { return true; }

        protected override float MinLength(Ui ui, bool strip)
        {
            return ui.Theme.RowHeight * (strip ? MinStripRows : MinRows);
        }

        protected override float Thickness(Ui ui, float room)
        {
            return Mathf.Min(ui.Theme.RowHeight * MaxHeightRows, room);
        }

        protected override Action<ResourceReading, bool> CreateGraphic(Ui ui, Transform parent, float thickness,
            out RectTransform rect)
        {
            var trace = ui.Trace(parent, thickness);
            rect = (RectTransform)trace.transform;
            return (reading, high) =>
            {
                ui.SetAlert(trace, high);
                trace.Set(reading != null ? reading.History : null);
            };
        }
    }
}
