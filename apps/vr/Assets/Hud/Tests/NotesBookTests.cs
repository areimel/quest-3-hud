using Hud.Core;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Hud.Tests
{
    public class NotesBookTests
    {
        private static NotesBook EmptyList()
        {
            var book = new NotesBook();
            book.AddList("Bench");
            return book;
        }

        [Test]
        public void CreateDefault_HasBenchAndTodoWithSampleLines()
        {
            var book = NotesBook.CreateDefault();

            Assert.That(book.ListNames(), Is.EqualTo(new[] { "Bench", "To-do" }));
            foreach (var list in book.Lists)
            {
                Assert.That(list.Lines.Count, Is.InRange(2, 3));
                Assert.That(list.Lines.Exists(l => l.IsCheckbox), Is.True);
                Assert.That(list.Lines.Exists(l => !l.IsCheckbox), Is.True);
            }
        }

        [Test]
        public void GetOrCreate_IsCaseInsensitiveAndCreatesOnce()
        {
            var book = EmptyList();

            Assert.That(book.GetOrCreate("BENCH"), Is.SameAs(book.Lists[0]));
            var parts = book.GetOrCreate("Parts");
            Assert.That(book.GetOrCreate(" parts "), Is.SameAs(parts));
            Assert.That(book.Lists.Count, Is.EqualTo(2));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("   ")]
        public void GetOrCreate_BlankNameGivesTodo(string name)
        {
            var book = new NotesBook();

            Assert.That(book.GetOrCreate(name).Name, Is.EqualTo("To-do"));
        }

        [Test]
        public void AddLine_TrimsAndCollapsesNewlines()
        {
            var book = EmptyList();

            Assert.That(book.AddLine("bench", "  one\r\n\ntwo\nthree  ", true), Is.True);

            var line = book.Lists[0].Lines[0];
            Assert.That(line.Text, Is.EqualTo("one two three"));
            Assert.That(line.IsCheckbox, Is.True);
            Assert.That(line.Done, Is.False);
        }

        [Test]
        public void AddLine_TruncatesLongText()
        {
            var book = EmptyList();

            book.AddLine("Bench", new string('a', 200), false);

            Assert.That(book.Lists[0].Lines[0].Text.Length, Is.EqualTo(NotesBook.MaxLineLength));
        }

        [Test]
        public void AddLine_RejectsBlankTextAndMissingList()
        {
            var book = EmptyList();

            Assert.That(book.AddLine("Bench", " \n ", false), Is.False);
            Assert.That(book.AddLine("Bench", null, false), Is.False);
            Assert.That(book.AddLine("Nope", "text", false), Is.False);
            Assert.That(book.AddLine(null, "text", false), Is.False);
            Assert.That(book.Lists.Count, Is.EqualTo(1));
            Assert.That(book.Lists[0].Lines, Is.Empty);
        }

        [Test]
        public void AddLine_StopsAtTheLineLimit()
        {
            var book = EmptyList();
            for (var i = 0; i < NotesBook.MaxLinesPerList; i++)
            {
                Assert.That(book.AddLine("Bench", "line " + i, false), Is.True);
            }

            Assert.That(book.AddLine("Bench", "one too many", false), Is.False);
            Assert.That(book.Lists[0].Lines.Count, Is.EqualTo(NotesBook.MaxLinesPerList));
        }

        [Test]
        public void EditLine_CleansTextAndBlankDeletes()
        {
            var book = EmptyList();
            book.AddLine("Bench", "first", false);
            book.AddLine("Bench", "second", false);

            Assert.That(book.EditLine("Bench", 0, "  new\ntext "), Is.True);
            Assert.That(book.Lists[0].Lines[0].Text, Is.EqualTo("new text"));

            Assert.That(book.EditLine("Bench", 0, "  "), Is.True);
            Assert.That(book.Lists[0].Lines.Count, Is.EqualTo(1));
            Assert.That(book.Lists[0].Lines[0].Text, Is.EqualTo("second"));
        }

        [Test]
        public void ToggleLine_OnlyAffectsCheckboxes()
        {
            var book = EmptyList();
            book.AddLine("Bench", "box", true);
            book.AddLine("Bench", "plain", false);

            Assert.That(book.ToggleLine("Bench", 0), Is.True);
            Assert.That(book.Lists[0].Lines[0].Done, Is.True);
            Assert.That(book.ToggleLine("Bench", 0), Is.True);
            Assert.That(book.Lists[0].Lines[0].Done, Is.False);
            Assert.That(book.ToggleLine("Bench", 1), Is.False);
            Assert.That(book.Lists[0].Lines[1].Done, Is.False);
        }

        [TestCase(-1)]
        [TestCase(1)]
        public void LineOperations_OutOfRangeReturnFalse(int index)
        {
            var book = EmptyList();
            book.AddLine("Bench", "box", true);

            Assert.That(book.EditLine("Bench", index, "x"), Is.False);
            Assert.That(book.ToggleLine("Bench", index), Is.False);
            Assert.That(book.RemoveLine("Bench", index), Is.False);
            Assert.That(book.Lists[0].Lines.Count, Is.EqualTo(1));
        }

        [Test]
        public void ClearDone_RemovesOnlyTickedCheckboxes()
        {
            var book = EmptyList();
            book.AddLine("Bench", "done", true);
            book.AddLine("Bench", "open", true);
            book.AddLine("Bench", "plain", false);
            book.ToggleLine("Bench", 0);

            Assert.That(book.ClearDone("bench"), Is.EqualTo(1));
            Assert.That(book.Lists[0].Lines.Count, Is.EqualTo(2));
            Assert.That(book.ClearDone("missing"), Is.EqualTo(0));
        }

        [Test]
        public void AddList_RejectsDuplicatesAndBlanksAndCapsLength()
        {
            var book = EmptyList();

            Assert.That(book.AddList(" bench "), Is.False);
            Assert.That(book.AddList("  "), Is.False);
            Assert.That(book.AddList(new string('n', 40)), Is.True);
            Assert.That(book.Lists[1].Name.Length, Is.EqualTo(24));
        }

        [Test]
        public void RemoveList_NeverRemovesTheLastOne()
        {
            var book = NotesBook.CreateDefault();

            Assert.That(book.RemoveList("missing"), Is.False);
            Assert.That(book.RemoveList("BENCH"), Is.True);
            Assert.That(book.RemoveList("To-do"), Is.False);
            Assert.That(book.ListNames(), Is.EqualTo(new[] { "To-do" }));
        }

        [Test]
        public void RenameList_EnforcesUniqueNames()
        {
            var book = NotesBook.CreateDefault();

            Assert.That(book.RenameList("Bench", "to-DO"), Is.False);
            Assert.That(book.RenameList("Bench", " "), Is.False);
            Assert.That(book.RenameList("missing", "Other"), Is.False);
            Assert.That(book.RenameList("Bench", "BENCH"), Is.True);
            Assert.That(book.RenameList("bench", " Lab "), Is.True);
            Assert.That(book.ListNames(), Is.EqualTo(new[] { "Lab", "To-do" }));
        }

        [Test]
        public void Json_RoundTripKeepsEverythingWithoutDuplicating()
        {
            var book = NotesBook.CreateDefault();
            book.ToggleLine("Bench", 1);

            var json = JsonConvert.SerializeObject(book);
            var copy = JsonConvert.DeserializeObject<NotesBook>(json);

            Assert.That(JsonConvert.SerializeObject(copy), Is.EqualTo(json));
            Assert.That(copy.Lists.Count, Is.EqualTo(2));
            Assert.That(copy.Lists[0].Lines[1].Done, Is.True);
        }

        [Test]
        public void Json_NullCollectionsBecomeEmpty()
        {
            var empty = JsonConvert.DeserializeObject<NotesBook>("{\"Lists\":null}");
            var noLines = JsonConvert.DeserializeObject<NotesBook>("{\"Lists\":[{\"Name\":\"A\",\"Lines\":null}]}");

            Assert.That(empty.Lists, Is.Not.Null.And.Empty);
            Assert.That(noLines.Lists[0].Lines, Is.Not.Null.And.Empty);
        }

        [TestCase(0, 0, 3)]
        [TestCase(1, 3, 2)]
        [TestCase(2, 5, 1)]
        public void Page_SplitsByHeightAndSpacing(int page, int first, int count)
        {
            // Rows of 30 with a spacing of 5: three fill 100 exactly; a tall row then takes more room.
            var heights = new[] { 30f, 30f, 30f, 50f, 30f, 90f };

            var shown = NotesView.Page(heights, 100f, 5f, page);

            Assert.That(shown.First, Is.EqualTo(first));
            Assert.That(shown.Count, Is.EqualTo(count));
            Assert.That(shown.Index, Is.EqualTo(page));
            Assert.That(shown.Pages, Is.EqualTo(3));
        }

        [TestCase(-1, 0)]
        [TestCase(99, 1)]
        public void Page_ClampsThePageNumber(int asked, int index)
        {
            var shown = NotesView.Page(new[] { 30f, 30f }, 30f, 5f, asked);

            Assert.That(shown.Index, Is.EqualTo(index));
            Assert.That(shown.First, Is.EqualTo(index));
            Assert.That(shown.Count, Is.EqualTo(1));
        }

        [Test]
        public void Page_AlwaysShowsARowAndCopesWithNone()
        {
            var tall = NotesView.Page(new[] { 80f, 80f }, 40f, 5f, 0);
            var none = NotesView.Page(new float[0], 40f, 5f, 3);

            Assert.That(tall.Count, Is.EqualTo(1));
            Assert.That(tall.Pages, Is.EqualTo(2));
            Assert.That(none.Count, Is.EqualTo(0));
            Assert.That(none.Index, Is.EqualTo(0));
            Assert.That(none.Pages, Is.EqualTo(1));
        }

        [Test]
        public void CountBoxesAndStamp_FollowTheList()
        {
            var book = EmptyList();
            book.AddLine("Bench", "box", true);
            book.AddLine("Bench", "plain", false);
            var list = book.Lists[0];
            var before = NotesView.Stamp(list);
            Assert.That(NotesView.Stamp(list), Is.EqualTo(before));

            book.ToggleLine("Bench", 0);

            int boxes, done;
            NotesView.CountBoxes(list, out boxes, out done);
            Assert.That(boxes, Is.EqualTo(1));
            Assert.That(done, Is.EqualTo(1));
            Assert.That(NotesView.Stamp(list), Is.Not.EqualTo(before));
        }
    }
}
