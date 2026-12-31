using System;
using Hud.Core;
using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The saved scans on the tool panel: a paged list, and one entry's picture and description. Its
    /// bottom edge is fixed, like the readout's. It owns one node and touches only that.
    /// </summary>
    public sealed class CatalogPanel : ICatalogPanel
    {
        const float Width = HudRig.ToolPanelSize, MaxHeight = HudRig.ToolPanelSize;
        const float Inner = Width - 2f * Ui.Padding;
        const int MaxRows = 4;
        /// <summary>Arm of the brackets round an entry's picture, as a share of a control's height.</summary>
        const float PictureArm = 0.3f;
        /// <summary>Room at the left of a list row, in theme gaps, clear of the button's side tab.</summary>
        const float TabClearance = 1.5f;

        readonly HudApp app;

        CatalogService catalog;     // set while shown
        Action onClosed;
        RectTransform root;
        string openId;              // null shows the list
        int listPage, textPage;
        bool armed;                 // delete loses work, so it takes two presses

        public CatalogPanel(HudApp app)
        {
            this.app = app;
        }

        /// <summary>Opens at the first page of the list. Close calls <paramref name="closed"/>.</summary>
        public void Show(Action closed)
        {
            Hide();
            onClosed = closed;
            listPage = textPage = 0;
            openId = null;
            armed = false;
            catalog = app.Services.Get<CatalogService>();
            catalog.Changed += CatalogChanged;
            Redraw();
        }

        /// <summary>Takes the panel down without calling the close callback.</summary>
        public void Hide()
        {
            if (catalog != null) catalog.Changed -= CatalogChanged;
            catalog = null;
            Ui.Remove(root);
            root = null;
            onClosed = null;
        }

        /// <summary>Draws again with the current theme. Does nothing while hidden.</summary>
        public void Redraw()
        {
            if (catalog == null) return;
            var ui = app.FlatUi;
            var panel = app.Rig != null ? app.Rig.ToolPanel : null;
            if (ui == null || panel == null) return;

            if (root == null)
            {
                root = Ui.Node(panel, "Catalog");
                root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 0f);
                root.anchoredPosition = Vector2.zero;
            }
            Ui.Clear(root);

            float gap = ui.Theme.Gap, rowSize = 2f * ui.Theme.RowHeight;
            float chrome = ui.DialogChrome + ui.Theme.ControlHeight + gap;
            int rows = Mathf.Clamp(Mathf.FloorToInt((MaxHeight - chrome + gap) / (rowSize + gap)), 1, MaxRows);
            float listHeight = rows * rowSize + (rows - 1) * gap;
            root.sizeDelta = new Vector2(Width, chrome + listHeight);

            ScanEntry entry = openId != null ? catalog.Find(openId) : null;
            if (entry == null)
            {
                openId = null;
                armed = false;
            }
            var dialog = entry == null
                ? ui.Dialog(root, "Catalog", catalog.Entries.Count + " saved")
                : ui.Dialog(root, entry.Title, ScanFormat.Facts(
                    ScanFormat.Confidence(entry.Confidence), ScanFormat.Distance(entry.DistanceMetres)));

            var column = ui.Column(dialog.Content, gap);
            var body = ui.Column(column, gap);
            Ui.Layout(body, height: listHeight, flexHeight: 0f);
            var footer = FixedRow(ui, column, ui.Theme.ControlHeight);

            if (entry == null) DrawList(ui, body, footer, rowSize, listHeight);
            else DrawEntry(ui, body, footer, entry, listHeight);
        }

        // ---- List ------------------------------------------------------------------------

        void DrawList(Ui ui, RectTransform body, RectTransform footer, float rowSize, float listHeight)
        {
            var entries = catalog.Entries;

            var heights = new float[entries.Count];
            for (int i = 0; i < heights.Length; i++) heights[i] = rowSize;
            NotePage page = NotesView.Page(heights, listHeight, ui.Theme.Gap, listPage);
            listPage = page.Index;

            for (int i = page.First; i < page.First + page.Count; i++) DrawRow(ui, body, entries[i], rowSize);
            if (entries.Count == 0)
            {
                var empty = ui.Label(body, "Nothing saved yet. Scan something and press Save.", TextStyle.Small);
                empty.textWrappingMode = TextWrappingModes.Normal;
                empty.overflowMode = TextOverflowModes.Overflow;
            }

            Pager(ui, footer, page.Index, page.Pages, index => listPage = index);
            Ui.Spacer(footer);
            ui.Button(footer, "Close", Close);
        }

        void DrawRow(Ui ui, RectTransform body, ScanEntry entry, float rowSize)
        {
            string id = entry.Id;
            var button = ui.Button(body, "", () => OpenEntry(id));
            button.name = "Entry " + id;
            Ui.Layout(button, height: rowSize, flexWidth: 1f);

            float gap = ui.Theme.Gap, inset = gap * 0.5f, side = rowSize - gap;
            var row = ui.Row(button.transform, gap);
            Ui.Stretch(row, gap * TabClearance, inset, inset, inset);
            ui.Picture(row, catalog.Thumbnail(entry), side, side);
            var text = ui.Column(row, 0f);
            Ui.Layout(text, width: 0f, flexWidth: 1f);
            Line(ui, text, entry.Title, TextStyle.Body);
            Line(ui, text, Date(entry), TextStyle.Small);
        }

        // ---- One entry -------------------------------------------------------------------

        void DrawEntry(Ui ui, RectTransform body, RectTransform footer, ScanEntry entry, float listHeight)
        {
            float side = 3f * ui.Theme.RowHeight;
            var top = ui.Row(body, ui.Theme.Gap);
            var picture = ui.Picture(top, catalog.Thumbnail(entry), side, side);
            ui.Brackets(picture, ui.Theme.ControlHeight * PictureArm);
            var facts = ui.Column(top, 0f);
            Ui.Layout(facts, width: 0f, flexWidth: 1f);
            var description = entry.Description;
            float factsHeight = 0f;
            if (description != null) factsHeight += Fact(ui, facts, description.Category);
            factsHeight += Fact(ui, facts, Date(entry));
            factsHeight += Fact(ui, facts, ScanFormat.Tags(entry.Tags));

            // The facts can be taller than the picture in a theme with low rows.
            float topHeight = Mathf.Max(side, factsHeight);
            Ui.Layout(top, height: topHeight, flexHeight: 0f);
            float textHeight = listHeight - topHeight - ui.Theme.Gap;
            var holder = Ui.Node(body, "Text");
            Ui.Layout(holder, height: textHeight, flexHeight: 0f);
            var label = ui.Label(holder, ScanFormat.Body(description, entry.Notes), TextStyle.Body);
            // Sized by hand: layout has not run yet, and the page count needs the size now.
            var rt = label.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(Inner, textHeight);
            label.textWrappingMode = TextWrappingModes.Normal;
            label.alignment = TextAlignmentOptions.TopLeft;
            label.overflowMode = TextOverflowModes.Page;
            label.ForceMeshUpdate(true);
            int pages = Mathf.Max(1, label.textInfo.pageCount);
            textPage = Mathf.Clamp(textPage, 0, pages - 1);
            label.pageToDisplay = textPage + 1;

            ui.Button(footer, "Back", () =>
            {
                openId = null;
                armed = false;
                Redraw();
            });
            Pager(ui, footer, textPage, pages, index => textPage = index);
            Ui.Spacer(footer);
            ui.Button(footer, armed ? "Sure?" : "Delete", Delete, armed);
        }

        // ---- Presses ---------------------------------------------------------------------

        /// <summary>What "Sure?" was asked about may be different now, so it has to be asked again.</summary>
        void CatalogChanged()
        {
            armed = false;
            Redraw();
        }

        void OpenEntry(string id)
        {
            openId = id;
            textPage = 0;
            armed = false;
            Redraw();
        }

        void Delete()
        {
            if (!armed)
            {
                armed = true;
                Redraw();
                return;
            }
            armed = false;
            if (catalog.Delete(openId)) openId = null;
            else app.Alerts.Notify("Could not delete that scan.");
            Redraw();
        }

        void Close()
        {
            var closed = onClosed;
            Hide();
            if (closed != null) closed();
        }

        // ---- Pieces ----------------------------------------------------------------------

        static RectTransform FixedRow(Ui ui, RectTransform column, float height)
        {
            var row = ui.Row(column, ui.Theme.Gap);
            Ui.Layout(row, height: height, flexHeight: 0f);
            return row;
        }

        /// <summary>
        /// A label that is never squeezed below its line: the ellipsis would hide it entirely in a font
        /// with tall lines.
        /// </summary>
        static TMP_Text Line(Ui ui, Transform parent, string text, TextStyle style)
        {
            var label = ui.Label(parent, text, style);
            Ui.Layout(label, height: Mathf.Ceil(label.preferredHeight));
            return label;
        }

        /// <summary>The height it takes; 0 for a blank one, which is left out.</summary>
        static float Fact(Ui ui, RectTransform column, string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0f;
            return Mathf.Ceil(Line(ui, column, text.Trim(), TextStyle.Small).preferredHeight);
        }

        /// <summary>Previous and next, wrapping at the ends; nothing when there is one page.</summary>
        void Pager(Ui ui, RectTransform footer, int index, int pages, Action<int> turn)
        {
            if (pages <= 1) return;
            Action<int> go = step =>
            {
                armed = false;
                turn((index + step + pages) % pages);
                Redraw();
            };
            ui.Button(footer, "<", () => go(-1));
            Line(ui, footer, (index + 1) + " of " + pages, TextStyle.Small);
            ui.Button(footer, ">", () => go(1));
        }

        static string Date(ScanEntry entry)
        {
            try
            {
                var at = DateTimeOffset.FromUnixTimeMilliseconds(entry.SavedUtcMs);
                return ScanFormat.Date(entry.SavedUtcMs, TimeZoneInfo.Local.GetUtcOffset(at));
            }
            catch (ArgumentOutOfRangeException) { return ""; }
        }
    }
}
