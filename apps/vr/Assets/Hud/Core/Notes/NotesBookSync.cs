using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>The part of the book that deals in list ids, which is how the PC app addresses a list.</summary>
    public sealed partial class NotesBook
    {
        /// <summary>The list with that name, else with that id, ignoring case; null if there is neither.</summary>
        public NoteList Resolve(string option)
        {
            return Find(option) ?? FindById(option);
        }

        /// <summary>The id a list of that name gets, before any suffix that keeps it unique.</summary>
        public static string SlugId(string name)
        {
            return LineText.Slug(name, MaxIdLength, "list");
        }

        /// <summary>
        /// Drops null lists and gives an id to each list that has none, or one an earlier list has.
        /// </summary>
        public void AssignIds()
        {
            Lists.RemoveAll(list => list == null);
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            // Every id worth keeping is claimed first, so that no new one can take it.
            var lacking = Lists.FindAll(list => list.Id.Length == 0 || !used.Add(list.Id));
            foreach (var list in lacking)
            {
                list.Id = LineText.Unique(SlugId(list.Name), "-", int.MaxValue, used.Contains);
                used.Add(list.Id);
            }
        }

        /// <summary>
        /// Makes the list with that id hold this name and these lines, adding it if there is none, as when
        /// the PC app sends a list. A name another list has gets a number. Null only if the id is blank.
        /// </summary>
        public NoteList Apply(string id, string name, IList<NoteLine> lines)
        {
            var list = Put(id, name, lines);
            if (list != null)
            {
                MakeNamesUnique(new List<NoteList> { list });
            }

            return list;
        }

        /// <summary>
        /// <see cref="Apply"/> without the number: the name may clash until <see cref="MakeNamesUnique"/>
        /// is called, once every list that arrived with it is in place.
        /// </summary>
        public NoteList Put(string id, string name, IList<NoteLine> lines)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return null;
            }

            var list = FindById(id);
            var cleaned = CleanName(name);
            if (cleaned.Length == 0)
            {
                cleaned = list != null ? list.Name : FallbackListName;
            }

            var kept = CleanLines(lines, list);
            if (list == null)
            {
                list = new NoteList { Id = id };
                Lists.Add(list);
            }

            list.Name = cleaned;
            list.Lines = kept;
            return list;
        }

        /// <summary>
        /// Gives a number to each arrived list whose name is taken. Lists that did not arrive keep their
        /// names; among the arrived ones the earlier keeps a name two of them have.
        /// </summary>
        public void MakeNamesUnique(List<NoteList> arrived)
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var list in Lists)
            {
                if (list != null && !arrived.Contains(list))
                {
                    taken.Add(list.Name);
                }
            }

            // Every free name is claimed first, so that no number can take one.
            var clashing = new List<NoteList>();
            foreach (var list in arrived)
            {
                if (!taken.Add(list.Name))
                {
                    clashing.Add(list);
                }
            }

            foreach (var list in clashing)
            {
                list.Name = LineText.Unique(list.Name, " ", MaxNameLength, taken.Contains);
                taken.Add(list.Name);
            }
        }

        /// <summary>Like <see cref="RemoveList"/>, for a list the PC app has deleted.</summary>
        public bool RemoveById(string id)
        {
            return Drop(FindById(id));
        }

        private NoteList FindById(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            return Lists.Find(list => list != null && string.Equals(list.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Cleaned copies within the limits. A line the list already holds unchanged keeps its object, so
        /// that an edit in progress on it still finds it.
        /// </summary>
        private static List<NoteLine> CleanLines(IList<NoteLine> lines, NoteList current)
        {
            var kept = new List<NoteLine>();
            if (lines == null)
            {
                return kept;
            }

            foreach (var line in lines)
            {
                var text = line == null ? "" : CleanLine(line.Text);
                if (text.Length == 0 || kept.Count >= MaxLinesPerList)
                {
                    continue;
                }

                var same = current?.Lines.Find(old => old != null && old.Text == text
                    && old.IsCheckbox == line.IsCheckbox && old.Done == line.Done && !kept.Contains(old));
                kept.Add(same ?? new NoteLine { Text = text, IsCheckbox = line.IsCheckbox, Done = line.Done });
            }

            return kept;
        }
    }
}
