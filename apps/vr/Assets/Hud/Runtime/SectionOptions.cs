using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// The options view of a <see cref="SectionOverlay"/>: one option of the selected group at a time,
    /// its values, and the way back. Values that would not fit the section are shown in pages. It only
    /// remembers which option and page are showing; <see cref="EditMode"/> makes the changes.
    /// </summary>
    internal sealed class SectionOptions
    {
        struct Entry
        {
            public int Index;    // of the widget in its group
            public string Title;
            public WidgetOption Option;
        }

        readonly EditMode edit;
        readonly Action redraw;
        string shownGroup;
        int option, page;

        public SectionOptions(EditMode edit, Action redraw)
        {
            this.edit = edit;
            this.redraw = redraw;
        }

        /// <summary>Starts again from the first option the next time.</summary>
        public void Reset() { shownGroup = null; }

        /// <summary>Draws into the overlay's empty column, which fills <paramref name="content"/>.</summary>
        public void Draw(Ui ui, RectTransform content, ButtonRows rows, float rowGap)
        {
            var group = edit.Selected;
            if (group.Id != shownGroup)
            {
                shownGroup = group.Id;
                option = page = 0;
            }
            var entries = Entries(group);
            option %= entries.Count;
            var entry = entries[option];
            var shown = entry.Option;

            // Stands where the section's name is in other states, to leave the height to the values.
            // In the main hue, to read as the heading of the values under it.
            var title = ui.Label(rows.NewRow(), entry.Title, TextStyle.Small, color: ui.Primary);

            var valueRows = new List<RectTransform> { rows.NewRow() };
            var chosen = shown.Chosen(group.Widgets[entry.Index]);
            for (int i = 0; i < shown.Values.Count; i++)
            {
                string value = shown.Values[i];
                rows.Put(shown.Labels[i], () => edit.SetOption(entry.Index, shown.Key, value), chosen.Contains(value));
                if (rows.Row != valueRows[valueRows.Count - 1]) valueRows.Add(rows.Row);
            }

            // The title and the buttons below take their rows; the values have what is left.
            float height = ui.Theme.ControlHeight;
            float room = content.rect.height - LayoutUtility.GetPreferredHeight(title.rectTransform)
                - height - 2f * rowGap;
            int perPage = Mathf.Max(1, Mathf.FloorToInt((room + rowGap) / (height + rowGap)));
            int pages = (valueRows.Count + perPage - 1) / perPage;
            page %= pages;
            for (int i = 0; i < valueRows.Count; i++)
                if (i / perPage != page) Ui.Remove(valueRows[i]);
            if (pages > 1) title.text = entry.Title + " " + (page + 1) + "/" + pages;

            rows.NewRow();
            rows.Put("Back", edit.CloseOptions);
            if (entries.Count > 1)
                rows.Put(entries[(option + 1) % entries.Count].Option.Name + " >", () =>
                {
                    option++;
                    page = 0;
                    redraw();
                });
            if (pages > 1) rows.Put("More", () => { page++; redraw(); });
        }

        /// <summary>Every option of every widget in the group. A widget that appears twice is numbered.</summary>
        static List<Entry> Entries(WidgetGroup group)
        {
            var entries = new List<Entry>();
            for (int i = 0; i < group.Widgets.Count; i++)
            {
                string id = group.Widgets[i].Widget;
                var definition = WidgetRegistry.Find(id);
                if (definition == null) continue;
                string name = definition.Name;
                if (group.Widgets.FindAll(widget => widget.Widget == id).Count > 1)
                    name += " " + (group.Widgets.GetRange(0, i).FindAll(widget => widget.Widget == id).Count + 1);
                foreach (var each in definition.Options)
                    entries.Add(new Entry { Index = i, Title = name + ": " + each.Name, Option = each });
            }
            return entries;
        }
    }
}
