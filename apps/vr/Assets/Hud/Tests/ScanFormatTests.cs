using System;
using System.Collections.Generic;
using Hud.Core;
using NUnit.Framework;

namespace Hud.Tests
{
    public class ScanFormatTests
    {
        [Test]
        public void Title_PrefersTheDescribedName()
        {
            Assert.AreEqual("Mug", ScanFormat.Title("cup", new ScanDescription { Name = " Mug " }));
            Assert.AreEqual("Cell phone", ScanFormat.Title("cell phone", new ScanDescription()));
            Assert.AreEqual("Cup", ScanFormat.Title("cup", null));
            Assert.AreEqual(ScanFormat.UnknownTitle, ScanFormat.Title(null, null));
        }

        [TestCase(0.87f, "87%")]
        [TestCase(1.5f, "100%")]
        [TestCase(-1f, "0%")]
        [TestCase(float.NaN, "0%")]
        public void Confidence_IsAPercentage(float value, string expected)
        {
            Assert.AreEqual(expected, ScanFormat.Confidence(value));
        }

        [TestCase(1.4f, "1.4 m")]
        [TestCase(0.85f, "85 cm")]
        [TestCase(0.999f, "1.0 m")]
        [TestCase(0f, "")]
        [TestCase(-2f, "")]
        [TestCase(float.NaN, "")]
        public void Distance_ReadsNaturally(float metres, string expected)
        {
            Assert.AreEqual(expected, ScanFormat.Distance(metres));
        }

        [Test]
        public void Date_UsesTheGivenOffset()
        {
            long ms = new DateTimeOffset(2026, 12, 29, 23, 30, 0, TimeSpan.Zero).ToUnixTimeMilliseconds();

            Assert.AreEqual("29 Dec 2026", ScanFormat.Date(ms, TimeSpan.Zero));
            Assert.AreEqual("30 Dec 2026", ScanFormat.Date(ms, TimeSpan.FromHours(1)));
            Assert.AreEqual("", ScanFormat.Date(0, TimeSpan.Zero));
            Assert.AreEqual("", ScanFormat.Date(long.MaxValue, TimeSpan.Zero));
        }

        [Test]
        public void Facts_JoinsWhatThereIs()
        {
            Assert.AreEqual("Kitchenware, 87%, 1.4 m", ScanFormat.Facts(" Kitchenware ", "87%", "1.4 m"));
            Assert.AreEqual("87%", ScanFormat.Facts(null, "87%", "", "  "));
            Assert.AreEqual("", ScanFormat.Facts(null, ""));
            Assert.AreEqual("", ScanFormat.Facts());
        }

        [Test]
        public void Body_IsTheSummaryThenTheDetails()
        {
            var d = new ScanDescription { Summary = " A mug. ", Details = new List<string> { " Ceramic ", null, "  ", "Blue" } };

            Assert.AreEqual("A mug.\n- Ceramic\n- Blue", ScanFormat.Body(d));
            Assert.AreEqual("A mug.", ScanFormat.Body(new ScanDescription { Summary = "A mug.", Details = null }));
        }

        [Test]
        public void Body_SaysWhenNothingWasSaved()
        {
            Assert.AreEqual("No description was saved.", ScanFormat.Body(null));
            Assert.AreEqual("No description was saved.", ScanFormat.Body(new ScanDescription { Name = "Mug" }));
        }

        [Test]
        public void Body_PutsTheNotesAfterTheDescription()
        {
            var d = new ScanDescription { Summary = "A mug.", Details = new List<string> { "Blue" } };

            Assert.AreEqual("A mug.\n- Blue\n\nNotes:\nLeft drawer.\nChipped.",
                ScanFormat.Body(d, " Left drawer.\nChipped. "));
            Assert.AreEqual("Notes:\nMine.", ScanFormat.Body(null, "Mine."));
            Assert.AreEqual(ScanFormat.Body(d), ScanFormat.Body(d, "  "));
            Assert.AreEqual(ScanFormat.Body(null), ScanFormat.Body(null, null));
        }

        [Test]
        public void Tags_AreOneLine()
        {
            Assert.AreEqual("Tags: tool, bench", ScanFormat.Tags(new List<string> { "tool", " ", "bench" }));
            Assert.AreEqual("", ScanFormat.Tags(new List<string>()));
            Assert.AreEqual("", ScanFormat.Tags(null));
        }

        [Test]
        public void Description_Normalise_TrimsAndCaps()
        {
            var d = new ScanDescription { Name = "  Mug ", Category = null, Summary = new string('s', 500), Details = null };
            d.Normalise();
            Assert.AreEqual("Mug", d.Name);
            Assert.AreEqual("", d.Category);
            Assert.AreEqual(ScanDescription.MaxSummaryLength, d.Summary.Length);
            Assert.IsEmpty(d.Details);

            d.Details.Add(null);
            d.Details.Add("  ");
            for (int i = 0; i < 9; i++) d.Details.Add(new string('d', 200));
            d.Normalise();
            Assert.AreEqual(ScanDescription.MaxDetails, d.Details.Count);
            Assert.AreEqual(ScanDescription.MaxDetailLength, d.Details[0].Length);
        }

        [Test]
        public void Description_IsEmpty()
        {
            Assert.IsTrue(new ScanDescription().IsEmpty);
            Assert.IsTrue(new ScanDescription { Details = null }.IsEmpty);
            Assert.IsFalse(new ScanDescription { Summary = "x" }.IsEmpty);
        }
    }
}
