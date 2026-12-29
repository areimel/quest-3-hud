using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>The run of lines shown on one page of a note list.</summary>
    public struct NotePage
    {
        public int First, Count, Index, Pages;
    }

    /// <summary>What a notes display needs to know about a list, kept apart from how it is drawn.</summary>
    public static class NotesView
    {
        /// <summary>Absorbs float rounding so that an exact fit is not refused.</summary>
        private const float Tolerance = 0.01f;

        /// <summary>
        /// Splits rows of differing heights into pages no taller than <paramref name="available"/> and
        /// returns the requested one, clamped to the pages that exist. A page always holds at least one
        /// row, even one that is too tall for it.
        /// </summary>
        public static NotePage Page(IReadOnlyList<float> rowHeights, float available, float spacing, int page)
        {
            var starts = new List<int> { 0 };
            float used = 0f;
            for (int i = 0; i < rowHeights.Count; i++)
            {
                if (i > starts[starts.Count - 1] && used + spacing + rowHeights[i] > available + Tolerance)
                {
                    starts.Add(i);
                    used = 0f;
                }

                used += (i > starts[starts.Count - 1] ? spacing : 0f) + rowHeights[i];
            }

            int index = page < 0 ? 0 : (page >= starts.Count ? starts.Count - 1 : page);
            int end = index + 1 < starts.Count ? starts[index + 1] : rowHeights.Count;
            return new NotePage { First = starts[index], Count = end - starts[index], Index = index, Pages = starts.Count };
        }

        /// <summary>How many tick-box items a list has, and how many of them are ticked.</summary>
        public static void CountBoxes(NoteList list, out int boxes, out int done)
        {
            boxes = done = 0;
            foreach (var line in list.Lines)
            {
                if (line == null || !line.IsCheckbox) continue;
                boxes++;
                if (line.Done) done++;
            }
        }

        /// <summary>A cheap value that changes when anything shown about the list changes.</summary>
        public static int Stamp(NoteList list)
        {
            unchecked
            {
                int hash = list.Lines.Count;
                hash = hash * 31 + list.Name.GetHashCode();
                foreach (var line in list.Lines)
                {
                    if (line == null) continue;
                    hash = hash * 31 + line.Text.GetHashCode();
                    hash = hash * 31 + (line.IsCheckbox ? 2 : 0) + (line.Done ? 1 : 0);
                }

                return hash;
            }
        }
    }
}
