using System;
using System.Collections.Generic;
using System.Globalization;

namespace Hud.Core
{
    /// <summary>Where the server's description of a scan has got to.</summary>
    public enum DescribeStatus { None, Pending, Done, Failed }

    /// <summary>What the describing server said about a scanned object.</summary>
    public sealed class ScanDescription
    {
        public const int MaxNameLength = 60;
        public const int MaxCategoryLength = 40;
        public const int MaxSummaryLength = 400;
        public const int MaxDetails = 6;
        public const int MaxDetailLength = 160;

        public string Name { get; set; } = "";
        public string Category { get; set; } = "";
        public string Summary { get; set; } = "";
        public List<string> Details { get; set; } = new List<string>();

        public bool IsEmpty
        {
            get
            {
                if (!string.IsNullOrWhiteSpace(Name) || !string.IsNullOrWhiteSpace(Category)
                    || !string.IsNullOrWhiteSpace(Summary)) return false;
                return Details == null || Details.TrueForAll(string.IsNullOrWhiteSpace);
            }
        }

        /// <summary>Trims and limits everything, since the text comes from a model that may ramble.</summary>
        public void Normalise()
        {
            Name = LineText.Flat(Name, MaxNameLength);
            Category = LineText.Flat(Category, MaxCategoryLength);
            Summary = LineText.Flat(Summary, MaxSummaryLength);
            var kept = new List<string>();
            if (Details != null)
                foreach (string detail in Details)
                {
                    string line = LineText.Flat(detail, MaxDetailLength);
                    if (line.Length > 0 && kept.Count < MaxDetails) kept.Add(line);
                }
            Details = kept;
        }
    }

    /// <summary>One completed scan, as shown in the readout. Not persisted; see <see cref="ScanEntry"/>.</summary>
    public sealed class ScanResult
    {
        public string Label { get; set; } = "";
        public float Confidence { get; set; }

        /// <summary>0 when unknown.</summary>
        public float DistanceMetres { get; set; }

        public DescribeStatus Status { get; set; }
        public ScanDescription Description { get; set; } = new ScanDescription();
        public string Error { get; set; } = "";
    }

    /// <summary>Wearer-facing strings for scans.</summary>
    public static class ScanFormat
    {
        public const string UnknownTitle = "Unknown object";

        /// <summary>The described name if there is one, else the detector's label.</summary>
        public static string Title(string label, ScanDescription description)
        {
            if (description != null && !string.IsNullOrWhiteSpace(description.Name)) return description.Name.Trim();
            if (string.IsNullOrWhiteSpace(label)) return UnknownTitle;
            string text = label.Trim();
            return char.ToUpperInvariant(text[0]) + text.Substring(1);
        }

        /// <param name="confidence">0 to 1.</param>
        public static string Confidence(float confidence)
        {
            float c = float.IsNaN(confidence) ? 0f : Math.Max(0f, Math.Min(1f, confidence));
            return ((int)Math.Round(c * 100.0, MidpointRounding.AwayFromZero)).ToString(CultureInfo.InvariantCulture) + "%";
        }

        /// <summary>Centimetres under a metre, else metres; empty when the distance is unknown.</summary>
        public static string Distance(float metres)
        {
            if (!(metres > 0f) || float.IsInfinity(metres)) return "";
            int cm = (int)Math.Round(Math.Min(metres, 1000f) * 100.0, MidpointRounding.AwayFromZero);
            if (cm <= 0) return "";
            if (cm < 100) return cm.ToString(CultureInfo.InvariantCulture) + " cm";
            return metres.ToString("0.0", CultureInfo.InvariantCulture) + " m";
        }

        /// <summary>Like "29 Dec 2026" in the wearer's time; empty when the time is unknown.</summary>
        public static string Date(long utcMs, TimeSpan localOffset)
        {
            if (utcMs <= 0) return "";
            try
            {
                DateTime local = DateTimeOffset.FromUnixTimeMilliseconds(utcMs).UtcDateTime.Add(localOffset);
                return local.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
            }
            catch (ArgumentOutOfRangeException) { return ""; }
        }

        /// <summary>Short facts on one line, trimmed and joined with commas; blank ones are left out.</summary>
        public static string Facts(params string[] parts)
        {
            var kept = new List<string>();
            foreach (string part in parts)
                if (!string.IsNullOrWhiteSpace(part)) kept.Add(part.Trim());
            return string.Join(", ", kept);
        }

        /// <summary>A saved entry's tags on one line; empty when it has none.</summary>
        public static string Tags(IReadOnlyList<string> tags)
        {
            if (tags == null) return "";
            var kept = new List<string>();
            foreach (string tag in tags)
                if (!string.IsNullOrWhiteSpace(tag)) kept.Add(tag.Trim());
            return kept.Count > 0 ? "Tags: " + string.Join(", ", kept) : "";
        }

        /// <summary>A saved description in full: the summary, then a line per detail.</summary>
        public static string Body(ScanDescription description)
        {
            string text = Described(description);
            return text.Length > 0 ? text : "No description was saved.";
        }

        /// <summary>The description, then the wearer's notes under their own heading.</summary>
        public static string Body(ScanDescription description, string notes)
        {
            if (string.IsNullOrWhiteSpace(notes)) return Body(description);
            string noted = "Notes:\n" + notes.Trim();
            string text = Described(description);
            return text.Length > 0 ? text + "\n\n" + noted : noted;
        }

        static string Described(ScanDescription description)
        {
            var lines = new List<string>();
            if (description != null)
            {
                if (!string.IsNullOrWhiteSpace(description.Summary)) lines.Add(description.Summary.Trim());
                if (description.Details != null)
                    foreach (string detail in description.Details)
                        if (!string.IsNullOrWhiteSpace(detail)) lines.Add("- " + detail.Trim());
            }
            return string.Join("\n", lines);
        }
    }
}
