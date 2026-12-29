using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    public sealed class WidgetDefinition
    {
        public readonly string Id;
        public readonly string Name;
        /// <summary>The section forms this widget has a layout for.</summary>
        public readonly SlotSize Sizes;
        public readonly Func<WidgetBase> Create;
        readonly Vector2? corner, edge, strip;

        /// <summary>
        /// Each form the widget supports is given as the least room it needs there, panel padding
        /// included, in canvas units. A form left out is not supported.
        /// </summary>
        public WidgetDefinition(string id, string name, Func<WidgetBase> create,
            Vector2? corner = null, Vector2? edge = null, Vector2? strip = null)
        {
            Id = id; Name = name; Create = create;
            this.corner = corner; this.edge = edge; this.strip = strip;
            Sizes = (corner.HasValue ? SlotSize.Corner : SlotSize.None)
                | (edge.HasValue ? SlotSize.Edge : SlotSize.None)
                | (strip.HasValue ? SlotSize.Strip : SlotSize.None);
        }

        public Vector2? MinSize(SlotSize form)
        {
            switch (form)
            {
                case SlotSize.Corner: return corner;
                case SlotSize.Edge: return edge;
                case SlotSize.Strip: return strip;
                default: return null;
            }
        }
    }

    /// <summary>
    /// The single list of widgets that exist. Adding a widget is one class plus one line here.
    /// The sizes say where it may be placed (PRD section 6.1). Alone, a widget must fit every section
    /// of a form it supports: 244 x 139 for corners, 174 x 296 for edges and 314 x 104 for strips.
    /// </summary>
    public static class WidgetRegistry
    {
        public static readonly IReadOnlyList<WidgetDefinition> All = new[]
        {
            new WidgetDefinition("clock", "Clock", () => new ClockWidget(),
                corner: new Vector2(180f, 100f), strip: new Vector2(240f, 50f)),
            new WidgetDefinition("timers", "Timers", () => new TimersWidget(),
                corner: new Vector2(240f, 138f), edge: new Vector2(172f, 210f), strip: new Vector2(312f, 60f)),
            new WidgetDefinition("battery", "Battery", () => new BatteryWidget(),
                corner: new Vector2(205f, 112f), strip: new Vector2(312f, 50f)),
            new WidgetDefinition("notes", "Notes", () => new NotesWidget(),
                corner: new Vector2(160f, 118f), edge: new Vector2(160f, 152f)),
            new WidgetDefinition("weather", "Weather", () => new WeatherWidget(),
                corner: new Vector2(230f, 138f), strip: new Vector2(312f, 76f)),
            new WidgetDefinition("heading", "Heading", () => new HeadingWidget(),
                strip: new Vector2(280f, 76f)),
        };

        public static WidgetDefinition Find(string id)
        {
            for (int i = 0; i < All.Count; i++)
                if (string.Equals(All[i].Id, id, StringComparison.OrdinalIgnoreCase)) return All[i];
            return null;
        }

        /// <summary>Matches <see cref="WidgetFit"/>, for <see cref="ProfileEditor"/> and the app's layout.</summary>
        public static bool Fit(string widgetId, SlotSize form, out float minWidth, out float minHeight)
        {
            var def = Find(widgetId);
            var size = def != null ? def.MinSize(form) : null;
            minWidth = size.HasValue ? size.Value.x : 0f;
            minHeight = size.HasValue ? size.Value.y : 0f;
            return size.HasValue;
        }

        /// <summary>Whether the widget has a layout for this slot's form. For edit mode, until it handles groups.</summary>
        public static bool Fits(string widgetId, SlotId slot)
        {
            var def = Find(widgetId);
            return def != null && SlotLayout.Fits(def.Sizes, slot);
        }
    }
}
