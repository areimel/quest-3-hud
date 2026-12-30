using System;
using Newtonsoft.Json;

namespace Hud.Core
{
    /// <summary>
    /// When a document was last edited, in link time, and by which device (protocol section 6).
    /// Written as <c>t</c> and <c>d</c>. The greater one wins.
    /// </summary>
    public sealed class Revision : IComparable<Revision>, IEquatable<Revision>
    {
        /// <summary>A later time than this (year 2100) is invalid.</summary>
        public const long MaxTime = 4102444800000L;

        /// <summary>How far ahead of link time an incoming revision may be (protocol section 11).</summary>
        public const long MaxFutureSkewMs = 10 * 60 * 1000;

        public long T { get; set; }
        public string D { get; set; } = "";

        public Revision() { }

        public Revision(long t, string d)
        {
            T = t;
            D = d ?? "";
        }

        /// <summary>Content as the app first made it, which any real edit beats.</summary>
        public static Revision Untouched(string device) { return new Revision(0, device); }

        [JsonIgnore]
        public bool IsUntouched { get { return T == 0; } }

        [JsonIgnore]
        public bool IsValid { get { return T >= 0 && T <= MaxTime && D != null; } }

        /// <summary>
        /// The revision of an edit made now. It always follows <paramref name="previous"/>, even when the
        /// clock is behind. Automatic timer changes pass 0 for <paramref name="now"/>. The time never
        /// exceeds <see cref="MaxTime"/>.
        /// </summary>
        public static Revision Next(Revision previous, long now, string device)
        {
            // Compared before adding one, so that a huge stored time cannot overflow.
            long after = previous == null ? now : previous.T >= MaxTime ? MaxTime : Math.Max(now, previous.T + 1);
            return new Revision(Math.Min(after, MaxTime), device);
        }

        /// <summary>By time, then by device id code unit by code unit; null is older than anything.</summary>
        public static int Compare(Revision a, Revision b)
        {
            if (ReferenceEquals(a, b)) return 0;
            if (a == null) return -1;
            if (b == null) return 1;
            int byTime = a.T.CompareTo(b.T);
            return byTime != 0 ? byTime : Math.Sign(string.CompareOrdinal(a.D ?? "", b.D ?? ""));
        }

        public int CompareTo(Revision other) { return Compare(this, other); }

        public bool Equals(Revision other) { return other != null && Compare(this, other) == 0; }

        public override bool Equals(object obj) { return Equals(obj as Revision); }

        public override int GetHashCode() { return T.GetHashCode() ^ (D ?? "").GetHashCode(); }

        public override string ToString() { return T + "/" + D; }
    }
}
