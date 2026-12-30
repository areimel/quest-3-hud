using System;
using System.Collections.Generic;
using System.Linq;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The settings shown in the middle of the view during edit mode (PRD section 6.6): profile,
    /// theme, follow behaviour, the visor's look, the shared preferences, the scan server and the PC, one
    /// <see cref="ISettingsPage"/> per page. Every change applies and saves at once.
    /// </summary>
    public sealed class SettingsPanel
    {
        const float Depth = 0.92f;
        const int SortingOrder = 20;
        const float MaxWidth = 360f;

        /// <summary>
        /// The page whose height sets where the panel's top edge sits (the look page, whose row
        /// count never changes). Add new pages after it.
        /// </summary>
        const int AnchorPage = 1;

        readonly HudApp app;
        readonly Action onDone;
        readonly ISettingsPage[] pages;
        RectTransform canvas;
        int page;                // kept across rebuilds, so the wearer does not lose their place

        public SettingsPanel(HudApp app, Action onDone)
        {
            this.app = app;
            this.onDone = onDone;
            pages = new ISettingsPage[]
            {
                new ProfileSettingsPage(app, Refresh),
                new LookSettingsPage(app, Refresh),
                new ScanSettingsPage(app, Refresh),
                new PairingSettingsPage(app, Refresh)
            };
        }

        public void Show()
        {
            if (canvas == null)
            {
                var centre = SectionLayout.Get(SectionId.Centre).Rect;
                canvas = app.Rig.AddCanvas("Settings", new FlatRect(centre.X, centre.Y, MaxWidth, centre.Height),
                    Depth, SortingOrder);
            }
            canvas.gameObject.SetActive(true);
            Disarm();
            Refresh();
        }

        public void Hide()
        {
            if (canvas == null) return;
            page = 0;
            Ui.Clear(canvas);
            canvas.gameObject.SetActive(false);
        }

        /// <summary>Rebuilds the panel from current values. Does nothing while hidden.</summary>
        public void Refresh()
        {
            if (canvas == null || !canvas.gameObject.activeSelf) return;
            Ui.Clear(canvas);
            var ui = app.Ui;
            float labelWidth, controlWidth;
            float width = SettingsRows.Measure(ui, canvas, MaxWidth,
                pages.SelectMany(p => p.Labels), pages.SelectMany(p => p.CycleValues),
                pages.SelectMany(p => p.StepperValues), pages.SelectMany(p => p.ButtonNames),
                out labelWidth, out controlWidth);

            // Every page is as tall as the longest, so that More and Back stay under the ray. The
            // top edge stays put when the follow mode adds or removes a row.
            var content = pages.Select(p => p.Rows()).ToArray();
            int rowCount = content.Max(list => list.Count) + 1;       // and the footer
            float pitch = SettingsRows.Height(ui);
            float height = rowCount * pitch + 2f * Ui.Padding;
            float top = ((content[AnchorPage].Count + 1) * pitch + 2f * Ui.Padding) / 2f;
            canvas.sizeDelta = new Vector2(width, height + pitch);

            var column = SettingsRows.Plate(ui, canvas, new Vector2(width, height), top, pitch);
            var rows = new SettingsRows(ui, column, labelWidth, controlWidth, Disarm);
            foreach (var row in content[page]) row(rows);
            Ui.Spacer(column);

            var footer = rows.Line();
            rows.Share(footer, page < pages.Length - 1 ? "More" : "Back", () =>
            {
                page = (page + 1) % pages.Length;
                Refresh();
            });
            rows.Share(footer, "Done", onDone, true);
        }

        /// <summary>Cancels every half-made two-press action.</summary>
        void Disarm()
        {
            foreach (var settingsPage in pages) settingsPage.Disarm();
        }
    }
}
