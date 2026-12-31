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
        /// <summary>What the wearer can change in edit mode. Empty for most widgets.</summary>
        public readonly IReadOnlyList<WidgetOption> Options;
        readonly Vector2? corner, edge, strip;

        /// <summary>
        /// Each form the widget supports is given as the least room it needs there, panel padding
        /// included, in canvas units. A form left out is not supported.
        /// </summary>
        public WidgetDefinition(string id, string name, Func<WidgetBase> create,
            Vector2? corner = null, Vector2? edge = null, Vector2? strip = null,
            IReadOnlyList<WidgetOption> options = null)
        {
            Id = id; Name = name; Create = create;
            Options = options ?? Array.Empty<WidgetOption>();
            this.corner = corner; this.edge = edge; this.strip = strip;
            Sizes = (corner.HasValue ? SlotSize.Corner : SlotSize.None)
                | (edge.HasValue ? SlotSize.Edge : SlotSize.None)
                | (strip.HasValue ? SlotSize.Strip : SlotSize.None);
        }

        /// <summary>
        /// The layout this widget uses in a section of the given form, or None if it cannot go there.
        /// A side section is as wide as a corner, so a widget with no tall layout uses its corner
        /// layout there; that lets small readouts stack beside a list.
        /// </summary>
        public SlotSize FormIn(SlotSize sectionForm)
        {
            if ((Sizes & sectionForm) != 0) return sectionForm;
            return sectionForm == SlotSize.Edge && corner.HasValue ? SlotSize.Corner : SlotSize.None;
        }

        /// <summary>The least room needed in a section of the given form.</summary>
        public Vector2? MinSize(SlotSize sectionForm)
        {
            switch (FormIn(sectionForm))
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
    /// The sizes say where it may be placed and how much room it needs, so several can share a section.
    /// </summary>
    public static class WidgetRegistry
    {
        public static readonly IReadOnlyList<WidgetDefinition> All = new[]
        {
            new WidgetDefinition("clock", "Clock", () => new ClockWidget(),
                corner: new Vector2(150f, 115f), strip: new Vector2(225f, 62f)),
            new WidgetDefinition("timers", "Timers", () => new TimersWidget(),
                corner: new Vector2(230f, 136f), edge: new Vector2(220f, 235f), strip: new Vector2(320f, 76f)),
            new WidgetDefinition("battery", "Battery", () => new BatteryWidget(),
                corner: new Vector2(135f, 90f), strip: new Vector2(285f, 62f)),
            new WidgetDefinition("notes", "Notes", () => new NotesWidget(),
                corner: new Vector2(210f, 138f), edge: new Vector2(210f, 138f)),
            new WidgetDefinition("weather", "Weather", () => new WeatherWidget(),
                corner: new Vector2(220f, 116f), strip: new Vector2(310f, 96f)),
            new WidgetDefinition("heading", "Heading", () => new HeadingWidget(),
                strip: new Vector2(290f, 92f)),
            new WidgetDefinition("resources", "Resources", () => new ResourcesWidget(),
                corner: new Vector2(210f, 116f), edge: new Vector2(210f, 200f), strip: new Vector2(320f, 76f),
                options: new[]
                {
                    WidgetOption.Choice(ResourcesWidget.SkinKey, "Skin", ResourceSkins.DefaultName, ResourceSkins.Names),
                    WidgetOption.Many(ResourcesWidget.ShowKey, "Readings", ResourceCatalog.Ids, ResourceLabels()),
                }),
            new WidgetDefinition("location", "Location", () => new LocationWidget(),
                corner: new Vector2(220f, 116f), strip: new Vector2(320f, 76f)),
            new WidgetDefinition("motion", "Motion", () => new MotionWidget(),
                corner: new Vector2(200f, 100f), strip: new Vector2(300f, 100f)),
            new WidgetDefinition("phone", "Phone", () => new PhoneWidget(),
                corner: new Vector2(200f, 100f), strip: new Vector2(300f, 84f)),
        };

        /// <summary>A method, so that it is ready whenever the list above is made.</summary>
        static string[] ResourceLabels()
        {
            var labels = new string[ResourceCatalog.All.Count];
            for (int i = 0; i < labels.Length; i++) labels[i] = ResourceCatalog.All[i].Label;
            return labels;
        }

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

    }
}
