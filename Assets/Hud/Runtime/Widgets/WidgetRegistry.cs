using System;
using System.Collections.Generic;
using Hud.Core;

namespace Hud
{
    public sealed class WidgetDefinition
    {
        public readonly string Id;
        public readonly string Name;
        public readonly SlotSize Sizes;
        public readonly Func<WidgetBase> Create;

        public WidgetDefinition(string id, string name, SlotSize sizes, Func<WidgetBase> create)
        {
            Id = id; Name = name; Sizes = sizes; Create = create;
        }
    }

    /// <summary>
    /// The single list of widgets that exist. Adding a widget is one class plus one line here.
    /// The slot sizes say where it may be placed (PRD section 6.1).
    /// </summary>
    public static class WidgetRegistry
    {
        public static readonly IReadOnlyList<WidgetDefinition> All = new[]
        {
            new WidgetDefinition("clock", "Clock", SlotSize.Corner | SlotSize.Strip, () => new ClockWidget()),
            new WidgetDefinition("timers", "Timers", SlotSize.Any, () => new TimersWidget()),
            new WidgetDefinition("battery", "Battery", SlotSize.Corner | SlotSize.Strip, () => new BatteryWidget()),
            new WidgetDefinition("notes", "Notes", SlotSize.Corner | SlotSize.Edge, () => new NotesWidget()),
            new WidgetDefinition("weather", "Weather", SlotSize.Corner | SlotSize.Strip, () => new WeatherWidget()),
            new WidgetDefinition("heading", "Heading", SlotSize.Strip, () => new HeadingWidget()),
        };

        public static WidgetDefinition Find(string id)
        {
            for (int i = 0; i < All.Count; i++)
                if (string.Equals(All[i].Id, id, StringComparison.OrdinalIgnoreCase)) return All[i];
            return null;
        }

        /// <summary>Whether the widget with this id may be placed in <paramref name="slot"/>.</summary>
        public static bool Fits(string widgetId, SlotId slot)
        {
            var def = Find(widgetId);
            return def != null && SlotLayout.Fits(def.Sizes, slot);
        }
    }
}
