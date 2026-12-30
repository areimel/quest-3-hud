using System.Collections.Generic;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class NoteSyncTests
    {
        [TestCase("Bench", "bench")]
        [TestCase("To-do", "to-do")]
        [TestCase("  Été 2026! ", "t-2026")]
        [TestCase("a -- b", "a-b")]
        [TestCase("!!!", "list")]
        [TestCase("", "list")]
        [TestCase(null, "list")]
        [TestCase("abcdefghijklmnopqrstuvwxyz01234 tail", "abcdefghijklmnopqrstuvwxyz01234")]
        [TestCase("abcdefghijklmnopqrstuvwxyz0123456789", "abcdefghijklmnopqrstuvwxyz012345")]
        public void SlugId_FollowsTheSharedRule(string name, string id)
        {
            Assert.That(NotesBook.SlugId(name), Is.EqualTo(id));
        }

        [Test]
        public void NewLists_GetUniqueIds()
        {
            var book = NotesBook.CreateDefault();
            book.AddList("Bench!");
            var other = book.GetOrCreate("(bench)");

            Assert.That(book.Lists.ConvertAll(l => l.Id), Is.EqualTo(new[] { "bench", "to-do", "bench-2", "bench-3" }));
            Assert.That(other.Id, Is.EqualTo("bench-3"));
        }

        [Test]
        public void Normalise_AssignsMissingAndRepairsDuplicateIds()
        {
            var state = new AppState
            {
                Notes = new NotesBook
                {
                    Lists =
                    {
                        new NoteList { Name = "Parts" },
                        new NoteList { Name = "Bench", Id = "x" },
                        null,
                        new NoteList { Name = "Lab", Id = "X" },
                        new NoteList { Name = "Other", Id = "parts" }
                    }
                }
            };

            state.Normalise();

            Assert.That(state.Notes.Lists.ConvertAll(l => l.Id), Is.EqualTo(new[] { "parts-2", "x", "lab", "parts" }));
        }

        [Test]
        public void Id_SurvivesARename_AndResolveFindsNameThenId()
        {
            var book = NotesBook.CreateDefault();
            var bench = book.Lists[0];

            Assert.That(book.RenameList("Bench", "Lab"), Is.True);
            book.AssignIds();

            Assert.That(bench.Id, Is.EqualTo("bench"));
            Assert.That(book.Resolve("LAB"), Is.SameAs(bench));
            Assert.That(book.Resolve("Bench"), Is.SameAs(bench));
            Assert.That(book.Resolve("missing"), Is.Null);
            Assert.That(book.Resolve(""), Is.Null);
            Assert.That(book.Resolve(null), Is.Null);

            // A list now named Bench wins over the id.
            book.AddList("Bench");
            Assert.That(book.Resolve("Bench"), Is.SameAs(book.Lists[2]));
        }

        [Test]
        public void Apply_UpdatesInPlaceAndChangesTheStamp()
        {
            var book = NotesBook.CreateDefault();
            var bench = book.Lists[0];
            var kept = bench.Lines[1];
            var before = NotesView.Stamp(bench);

            var applied = book.Apply("bench", "Lab", new[] { kept, new NoteLine { Text = " new\nline " } });

            Assert.That(applied, Is.SameAs(bench));
            Assert.That(book.Lists.Count, Is.EqualTo(2));
            Assert.That(bench.Name, Is.EqualTo("Lab"));
            Assert.That(bench.Lines[0], Is.SameAs(kept));
            Assert.That(bench.Lines[1].Text, Is.EqualTo("new line"));
            Assert.That(NotesView.Stamp(bench), Is.Not.EqualTo(before));
        }

        [Test]
        public void Apply_InsertsAndEnforcesTheLimits()
        {
            var book = NotesBook.CreateDefault();
            var lines = new List<NoteLine> { null, new NoteLine { Text = "  " } };
            for (var i = 0; i < NotesBook.MaxLinesPerList + 5; i++)
            {
                lines.Add(new NoteLine { Text = new string('x', 100) });
            }

            var added = book.Apply("from-pc", "bench", lines);
            var longName = book.Apply("long", new string('n', 40), null);
            var clash = book.Apply("long-2", new string('n', 40), null);

            Assert.That(added.Id, Is.EqualTo("from-pc"));
            Assert.That(added.Name, Is.EqualTo("bench 2"));
            Assert.That(added.Lines.Count, Is.EqualTo(NotesBook.MaxLinesPerList));
            Assert.That(added.Lines[0].Text.Length, Is.EqualTo(NotesBook.MaxLineLength));
            Assert.That(longName.Name.Length, Is.EqualTo(24));
            Assert.That(clash.Name, Is.EqualTo(new string('n', 22) + " 2"));
            Assert.That(book.Apply(" ", "Nameless", null), Is.Null);
            Assert.That(book.Lists.Count, Is.EqualTo(5));
        }

        [Test]
        public void RemoveById_NeverRemovesTheLastOne()
        {
            var book = NotesBook.CreateDefault();

            Assert.That(book.RemoveById("missing"), Is.False);
            Assert.That(book.RemoveById("BENCH"), Is.True);
            Assert.That(book.RemoveById("to-do"), Is.False);
            Assert.That(book.Lists.Count, Is.EqualTo(1));
        }

        [Test]
        public void HudJson_RoundTripsIds_AndReadsOldFiles()
        {
            var json = HudJson.Write(NotesBook.CreateDefault());
            NotesBook copy, old;

            StringAssert.Contains("\"id\": \"bench\"", json);
            Assert.That(HudJson.TryRead(json, out copy), Is.True);
            Assert.That(copy.Lists[0].Id, Is.EqualTo("bench"));
            Assert.That(HudJson.TryRead("{\"lists\":[{\"name\":\"A\"}]}", out old), Is.True);
            Assert.That(old.Lists[0].Id, Is.EqualTo(""));
        }
    }
}
