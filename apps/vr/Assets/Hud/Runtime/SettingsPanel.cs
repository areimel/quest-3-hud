using System;
using System.Collections.Generic;
using System.Linq;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The settings shown in the middle of the view during edit mode (PRD section 6.6): profile and
    /// theme, follow behaviour, the visor's look, its effects, the shared preferences, the scan server,
    /// the PC, the phone and the stick menus, one <see cref="ISettingsPage"/> per page under a title strip. Every change applies
    /// and saves at once.
    /// </summary>
    public sealed class SettingsPanel
    {
        const float Depth = 0.92f;
        const int SortingOrder = 20;
        const float MaxWidth = 360f;
        /// <summary>A page's dot in the title strip; the current one is a longer bar.</summary>
        const float PipSize = 5f, CurrentPipWidth = 12f, PipGap = 3f, PipAlpha = 0.45f;
        static readonly string[] FooterNames = { "Previous", "More", "Done" };

        readonly HudApp app;
        readonly Action onDone;
        readonly ISettingsPage[] pages;
        readonly LogsSettingsPage logs;
        RectTransform canvas;
        int page;                // kept across rebuilds, so the wearer does not lose their place

        public SettingsPanel(HudApp app, Action onDone)
        {
            this.app = app;
            this.onDone = onDone;
            pages = new ISettingsPage[]
            {
                new ProfileSettingsPage(app, Refresh),
                new MotionSettingsPage(app, Refresh),
                new DisplaySettingsPage(app, Refresh),
                new EffectsSettingsPage(app),
                new GeneralSettingsPage(app),
                new ScanSettingsPage(app, Refresh),
                logs = new LogsSettingsPage(app, Refresh),
                new PairingSettingsPage(app, Refresh),
                new PhoneSettingsPage(app, Refresh),
                new MenusSettingsPage(app, Refresh)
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
            Listen(true);
            Disarm();
            Refresh();
        }

        public void Hide()
        {
            if (canvas == null) return;
            Listen(false);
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
                pages.SelectMany(p => p.SliderValues), pages.SelectMany(p => p.ButtonNames).Concat(FooterNames),
                out labelWidth, out controlWidth);

            // Every page is as tall as the longest, so that the footer stays under the ray.
            var content = pages.Select(p => p.Rows()).ToArray();
            int rowCount = content.Max(list => list.Count) + 1;       // and the footer
            float height = rowCount * SettingsRows.Height(ui) + ui.DialogChrome;

            string number = (page + 1) + "/" + pages.Length;
            var dialog = SettingsRows.Plate(ui, canvas, new Vector2(width, height), pages[page].Title, number);
            Pips(ui, dialog.Note);
            var column = ui.Column(dialog.Content, 0f);
            var rows = new SettingsRows(ui, column, labelWidth, controlWidth, Disarm);
            foreach (var row in content[page]) row(rows);
            Ui.Spacer(column);

            var footer = rows.Line();
            rows.Share(footer, "Previous", () => Turn(-1));
            rows.Share(footer, "More", () => Turn(1));
            rows.Share(footer, "Done", onDone, true);
        }

        /// <summary>The log's tick is the panel's only per-frame hook, for the page that shows the log.</summary>
        void Listen(bool on)
        {
            var log = app.Services.Get<HudLogService>();
            if (log == null) return;
            log.Ticked -= OnTick;
            if (on) log.Ticked += OnTick;
        }

        void OnTick(HudTime now)
        {
            if (pages[page] == logs && logs.IsStale(now)) Refresh();
        }

        /// <summary>Moves by one page, round at either end.</summary>
        void Turn(int step)
        {
            page = (page + step + pages.Length) % pages.Length;
            Refresh();
        }

        /// <summary>One mark a page beside the number; the current one differs in length and colour.</summary>
        void Pips(Ui ui, Component note)
        {
            var row = ui.Row(note.transform.parent, PipGap, TextAnchor.MiddleRight);
            row.SetSiblingIndex(note.transform.GetSiblingIndex());
            var resting = ui.Primary;
            resting.a *= PipAlpha;
            for (int i = 0; i < pages.Length; i++)
            {
                bool current = i == page;
                var pip = ui.Block(row, current ? ui.LiveColor : resting);
                Ui.Layout(pip, width: current ? CurrentPipWidth : PipSize, height: PipSize);
            }
        }

        /// <summary>Cancels every half-made two-press action.</summary>
        void Disarm()
        {
            foreach (var settingsPage in pages) settingsPage.Disarm();
        }
    }
}
