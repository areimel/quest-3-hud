using System.Globalization;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using HudUi = Hud.Ui;

namespace Hud
{
    /// <summary>
    /// One named notes list, shared by all profiles: plain notes and tick-box items, added and edited
    /// with the system keyboard. The placement option "list" says which list is shown, and "page" which
    /// page of it.
    /// </summary>
    public sealed class NotesWidget : WidgetBase
    {
        const string ListOption = "list";
        const string PageOption = "page";
        const string DefaultList = "To-do";
        /// <summary>A plain note's tick, as a share of the tick box's width.</summary>
        const float TickShare = 0.6f;
        /// <summary>The done gauge's length in list rows, and its thickness in theme gaps.</summary>
        const float GaugeRows = 2.5f, GaugeGaps = 0.5f;

        NoteList list;
        TMP_Text count;
        RectTransform progress;    // the count over its gauge
        HudBar progressBar;
        Button clearDone;
        int stamp;

        float BoxSize { get { return Ui.FontSize(TextStyle.Small); } }

        /// <summary>Keeps the text clear of the tick box's target, which is a control wide.</summary>
        float MarkerGap { get { return Mathf.Max(Ui.Theme.Gap, (Ui.Theme.ControlHeight - BoxSize) * 0.5f); } }

        bool RightSide { get { return HudUi.AlignFor(Ctx.Section) == TextAlignmentOptions.Right; } }

        TextAnchor RowAnchor { get { return RightSide ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft; } }

        protected override void Build()
        {
            // Never creates: that would bring back a list deleted on the PC. The book always has one.
            list = State.Notes.Resolve(Ctx.Placement.Option(ListOption, DefaultList)) ?? State.Notes.Lists[0];
            stamp = NotesView.Stamp(list);

            float spacing = Ui.Theme.Gap * 0.5f;
            var column = Ui.Column(Root, spacing, HudUi.AnchorFor(Ctx.Section));
            float available = Ctx.ContentSize.y - Ui.Theme.RowHeight - Ui.Theme.ControlHeight - 2f * spacing;
            var heights = MeasureRows(column);
            int asked;
            int.TryParse(Ctx.Placement.Option(PageOption, "0"), NumberStyles.Integer, CultureInfo.InvariantCulture, out asked);
            var page = NotesView.Page(heights, available, spacing, asked);

            // Controls sit on the side away from the visor's edge, so the list itself hugs it.
            bool sill = VisorFrame.OnSill(Ctx.Section);
            if (sill) BuildControls(column, page);
            BuildHeader(column);
            if (list.Lines.Count == 0) BuildEmpty(column);
            for (int i = page.First; i < page.First + page.Count; i++) BuildLine(column, list.Lines[i], heights[i]);
            if (!sill) BuildControls(column, page);
            RefreshSummary();
        }

        public override void Tick(HudTime now)
        {
            // Another widget showing the same list, or anything else, may have changed it.
            if (!State.Notes.Lists.Contains(list) || NotesView.Stamp(list) != stamp) Rebuild();
        }

        // ---- Building --------------------------------------------------------------------

        float TextWidth { get { return Ctx.ContentSize.x - BoxSize - MarkerGap; } }

        /// <summary>The height each line needs, with its text wrapped onto at most two rows.</summary>
        float[] MeasureRows(Transform parent)
        {
            var probe = Ui.Label(parent, "", TextStyle.Body);
            probe.textWrappingMode = TextWrappingModes.Normal;
            float tallest = probe.GetPreferredValues("Ag\nAg").y;    // two rows

            var heights = new float[list.Lines.Count];
            for (int i = 0; i < heights.Length; i++)
            {
                var line = list.Lines[i];
                if (line == null) continue;
                float wanted = probe.GetPreferredValues(line.Text, TextWidth, float.MaxValue).y;
                float text = Mathf.Ceil(Mathf.Min(wanted, tallest));
                float least = line.IsCheckbox ? Ui.Theme.ControlHeight : Ui.Theme.RowHeight;
                heights[i] = Mathf.Max(least, text);
            }

            // Detached first: a destroyed object stays in the layout until the end of the frame.
            probe.transform.SetParent(null, false);
            Object.Destroy(probe.gameObject);
            return heights;
        }

        void BuildHeader(Transform column)
        {
            var row = Ui.Row(column, Ui.Theme.Gap, RowAnchor);
            HudUi.Layout(row, height: Ui.Theme.RowHeight);
            var title = Ui.Label(row, list.Name, TextStyle.Title, HudUi.AlignFor(Ctx.Section));
            HudUi.Layout(title, height: Ui.Theme.RowHeight);
            if (State.Notes.ListNames().Count > 1) Ui.Pressable(title, NextList);
            BuildProgress(row);
            Underline(row);
        }

        /// <summary>The ticked count over a small gauge of the same, no taller than the header.</summary>
        void BuildProgress(Transform row)
        {
            progress = Ui.Column(row, 0f, RowAnchor);
            progress.name = "Done";
            HudUi.Layout(progress, width: Ui.Theme.RowHeight * GaugeRows, flexWidth: 0f, flexHeight: 0f);
            count = Ui.Label(progress, "", TextStyle.Small, HudUi.AlignFor(Ctx.Section));
            progressBar = Ui.Bar(progress, Ui.Theme.Gap * GaugeGaps);
        }

        /// <summary>A hairline between the header and the list, taking no height from either.</summary>
        void Underline(RectTransform header)
        {
            var line = Ui.Divider(header);
            line.GetComponent<LayoutElement>().ignoreLayout = true;
            var rt = line.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(0f, -Ui.Theme.Gap * 0.25f);
            rt.sizeDelta = new Vector2(0f, rt.sizeDelta.y);
        }

        void BuildEmpty(Transform column)
        {
            var hint = Ui.Label(column, "No notes yet. Press + to add one.", TextStyle.Small, HudUi.AlignFor(Ctx.Section));
            hint.textWrappingMode = TextWrappingModes.Normal;
        }

        void BuildLine(Transform column, NoteLine line, float height)
        {
            if (line == null) return;
            var row = Ui.Row(column, MarkerGap, RowAnchor);
            HudUi.Layout(row, height: height);

            TMP_Text text = null;
            if (line.IsCheckbox)
            {
                Button box = null;
                box = Ui.Checkbox(row, line.Done, () => Toggle(line, box, text), BoxSize);
            }
            else
            {
                var marker = HudUi.Node(row, "Marker");
                HudUi.Layout(marker, width: BoxSize, height: BoxSize);
                Ui.Tick(marker, false, BoxSize * TickShare);
            }

            text = Ui.Label(row, line.Text, TextStyle.Body, HudUi.AlignFor(Ctx.Section));
            text.textWrappingMode = TextWrappingModes.Normal;
            HudUi.Layout(text, width: TextWidth, height: height);
            if (line.IsCheckbox && line.Done) text.color = Ui.Muted;
            Ui.Pressable(text, () => EditLine(line));
            if (RightSide) text.transform.SetAsFirstSibling();    // the marker goes on the outer side
        }

        void BuildControls(Transform column, NotePage page)
        {
            var row = Ui.Row(column, Ui.Theme.Gap, RowAnchor);
            HudUi.Layout(row, height: Ui.Theme.ControlHeight);
            var add = Ui.Button(row, "+", AddLine);
            if (page.Pages > 1)
            {
                int next = (page.Index + 1) % page.Pages;
                var turn = Ui.Button(row, (page.Index + 1) + " of " + page.Pages, () => ShowPage(next));
                if (RightSide) turn.transform.SetAsFirstSibling();
            }
            // Hidden rather than left out, so that ticking a box never moves the lines.
            clearDone = Ui.Button(row, "Clear done", ClearDone);
            if (RightSide) clearDone.transform.SetAsFirstSibling();
            else add.transform.SetAsFirstSibling();
        }

        /// <summary>The ticked count and whether there is anything to clear.</summary>
        void RefreshSummary()
        {
            int boxes, done;
            NotesView.CountBoxes(list, out boxes, out done);
            count.text = boxes > 0 ? done + "/" + boxes : "";
            progress.gameObject.SetActive(boxes > 0);
            progressBar.Set(boxes > 0 ? done / (float)boxes : 0f);
            clearDone.gameObject.SetActive(done > 0);
        }

        // ---- Actions ---------------------------------------------------------------------

        void Toggle(NoteLine line, Button box, TMP_Text text)
        {
            if (!State.Notes.ToggleLine(list.Name, list.Lines.IndexOf(line))) return;
            Ctx.SaveState();
            HudUi.SetChecked(box, line.Done);
            text.color = line.Done ? Ui.Muted : Ui.Text;
            stamp = NotesView.Stamp(list);
            RefreshSummary();
        }

        void NextList()
        {
            var names = State.Notes.ListNames();
            if (names.Count < 2) return;
            int at = names.IndexOf(list.Name);
            Ctx.Placement.Options.Remove(PageOption);    // saved by the call below
            Ctx.SetOption(ListOption, names[(at + 1) % names.Count]);
            Rebuild();
        }

        void ShowPage(int page)
        {
            Ctx.SetOption(PageOption, page.ToString(CultureInfo.InvariantCulture));
            Rebuild();
        }

        void AddLine()
        {
            var target = list;
            Ctx.Service<TextEntryService>().Request("", value =>
            {
                // The name is read now: the list may have been renamed while the keyboard was open.
                if (!State.Notes.AddLine(target.Name, value, true)) return;
                Ctx.SaveState();
                // The keyboard can outlive the widget (profile or theme switch).
                // A page number past the end shows the last page, where the new line is.
                if (IsAlive) ShowPage(NotesBook.MaxLinesPerList);
            });
        }

        void EditLine(NoteLine line)
        {
            var edited = list;
            Ctx.Service<TextEntryService>().Request(line.Text, value =>
            {
                // Looked up again: the list may have changed while the keyboard was open.
                if (!State.Notes.EditLine(edited.Name, edited.Lines.IndexOf(line), value)) return;
                Ctx.SaveState();
                if (IsAlive) Rebuild();
            });
        }

        void ClearDone()
        {
            if (State.Notes.ClearDone(list.Name) == 0) return;
            Ctx.SaveState();
            Rebuild();
        }
    }
}
