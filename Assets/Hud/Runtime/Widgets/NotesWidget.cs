using System;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using HudUi = Hud.Ui;

namespace Hud
{
    /// <summary>
    /// One named notes list, shared by all profiles: plain notes and tick-box items, added and edited
    /// with the system keyboard. The placement option "list" says which list is shown.
    /// </summary>
    public sealed class NotesWidget : WidgetBase
    {
        const string ListOption = "list";
        const string DefaultList = "To-do";
        const float RowHeight = 32f;
        const float RowSpacing = 3f;
        const float TitleHeight = 24f;
        const float MarkerWidth = 14f;
        const float BulletSize = 5f;

        NoteList list;
        TMP_Text count;
        Button clearDone;
        int signature;
        int page;           // only a view position, so losing it when the widget is rebuilt is fine
        bool disposed;

        protected override void Build()
        {
            list = State.Notes.GetOrCreate(Ctx.Placement.Option(ListOption, DefaultList));
            signature = Signature(list);
            clearDone = null;

            var column = Ui.Column(Root, RowSpacing);
            float buttonHeight = Ui.FontSize(TextStyle.Small) + 10f;
            float headerHeight = Mathf.Max(TitleHeight, buttonHeight);
            BuildHeader(column, headerHeight);

            // Room for the button is kept even while it is hidden, so ticking never moves the lines.
            bool edge = Ctx.Size == SlotSize.Edge;
            float footer = edge ? buttonHeight + 2f * RowSpacing : 0f;
            float available = Ctx.ContentSize.y - headerHeight - footer;
            int capacity = Mathf.Max(2, Mathf.FloorToInt(available / (RowHeight + RowSpacing)));

            BuildLines(column, capacity);

            if (edge)
            {
                HudUi.Spacer(column);
                clearDone = Ui.Button(column, "CLEAR DONE", ClearDone);
            }
            RefreshSummary();
        }

        public override void Tick(HudTime now)
        {
            // Another widget showing the same list, or anything else, may have changed it.
            if (!State.Notes.Lists.Contains(list) || Signature(list) != signature) Rebuild();
        }

        public override void Dispose() { disposed = true; }

        // ---- Building --------------------------------------------------------------------

        void BuildHeader(RectTransform column, float height)
        {
            var row = Ui.Row(column, 6f);
            HudUi.Layout(row, height: height);
            PressableText(row, list.Name, TextStyle.Title, height, NextList);
            count = Ui.Label(row, "", TextStyle.Small);
            Ui.Button(row, "+", AddLine);
        }

        void BuildLines(RectTransform column, int capacity)
        {
            int total = list.Lines.Count;
            if (total == 0)
            {
                Ui.Label(column, "No notes. Press + to add.", TextStyle.Small);
                page = 0;
                return;
            }

            // When the list overflows, the last row is given to the paging control.
            bool paged = total > capacity;
            int pageSize = paged ? capacity - 1 : capacity;
            if (!paged || page * pageSize >= total) page = 0;

            int first = page * pageSize;
            int end = Mathf.Min(total, first + pageSize);
            for (int i = first; i < end; i++) BuildLine(column, list.Lines[i]);

            if (!paged) return;
            var more = Ui.Row(column);
            HudUi.Layout(more, height: RowHeight);
            PressableText(more, "+" + (total - (end - first)) + " more", TextStyle.Small, RowHeight, NextPage);
        }

        void BuildLine(RectTransform column, NoteLine line)
        {
            if (line == null) return;
            var row = Ui.Row(column, 7f);
            HudUi.Layout(row, height: RowHeight);

            TMP_Text text = null;
            if (line.IsCheckbox)
            {
                Button box = null;
                box = Ui.Checkbox(row, line.Done, () => Toggle(line, box, text), MarkerWidth);
            }
            else
            {
                var marker = HudUi.Node(row, "Bullet");
                HudUi.Layout(marker, width: MarkerWidth, height: MarkerWidth);
                var bullet = Ui.Block(marker, Ui.Primary).rectTransform;
                bullet.anchorMin = bullet.anchorMax = new Vector2(0.5f, 0.5f);
                bullet.sizeDelta = new Vector2(BulletSize, BulletSize);
            }

            text = PressableText(row, line.Text, TextStyle.Body, RowHeight, () => EditLine(line));
            if (line.IsCheckbox && line.Done) text.color = Ui.Muted;
        }

        /// <summary>A label that takes the rest of its row and can be pressed with the ray.</summary>
        TMP_Text PressableText(Transform row, string value, TextStyle style, float height, Action onPress)
        {
            var hit = Ui.Block(row, Color.clear);
            hit.raycastTarget = true;
            HudUi.Layout(hit, height: height, flexWidth: 1f);

            var label = Ui.Label(hit.transform, value, style);
            HudUi.Stretch(label.rectTransform);
            label.alignment = TextAlignmentOptions.Left;    // left, vertically centred

            var button = hit.gameObject.AddComponent<Button>();
            button.targetGraphic = label;                   // the text dims under the ray
            var nav = button.navigation;
            nav.mode = Navigation.Mode.None;
            button.navigation = nav;
            button.onClick.AddListener(() => onPress());
            return label;
        }

        /// <summary>The ticked count and whether there is anything to clear.</summary>
        void RefreshSummary()
        {
            int boxes = 0, done = 0;
            for (int i = 0; i < list.Lines.Count; i++)
            {
                var line = list.Lines[i];
                if (line == null || !line.IsCheckbox) continue;
                boxes++;
                if (line.Done) done++;
            }
            count.text = boxes > 0 ? done + "/" + boxes : "";
            if (clearDone != null) clearDone.gameObject.SetActive(done > 0);
        }

        // ---- Actions ---------------------------------------------------------------------

        void Toggle(NoteLine line, Button box, TMP_Text text)
        {
            if (!State.Notes.ToggleLine(list.Name, list.Lines.IndexOf(line))) return;
            Ctx.SaveState();
            HudUi.SetChecked(box, line.Done);
            text.color = line.Done ? Ui.Muted : Ui.Text;
            signature = Signature(list);
            RefreshSummary();
        }

        void NextList()
        {
            var names = State.Notes.ListNames();
            if (names.Count < 2) return;
            int at = names.IndexOf(list.Name);
            page = 0;
            Ctx.SetOption(ListOption, names[(at + 1) % names.Count]);
            Rebuild();
        }

        void NextPage()
        {
            page++;         // Build wraps it back to the first page
            Rebuild();
        }

        void AddLine()
        {
            string name = list.Name;
            Ctx.Service<TextEntryService>().Request("", value =>
            {
                if (!State.Notes.AddLine(name, value, true)) return;
                Ctx.SaveState();
                // The keyboard can outlive the widget (profile or theme switch).
                if (!disposed) Rebuild();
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
                if (!disposed) Rebuild();
            });
        }

        void ClearDone()
        {
            if (State.Notes.ClearDone(list.Name) == 0) return;
            Ctx.SaveState();
            Rebuild();
        }

        static int Signature(NoteList notes)
        {
            unchecked
            {
                int hash = notes.Lines.Count;
                hash = hash * 31 + notes.Name.GetHashCode();
                for (int i = 0; i < notes.Lines.Count; i++)
                {
                    var line = notes.Lines[i];
                    if (line == null) continue;
                    hash = hash * 31 + line.Text.GetHashCode();
                    hash = hash * 31 + (line.IsCheckbox ? 2 : 0) + (line.Done ? 1 : 0);
                }
                return hash;
            }
        }
    }
}
