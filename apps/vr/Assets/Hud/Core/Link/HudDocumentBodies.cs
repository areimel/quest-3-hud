using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>The <c>prefs</c> document: the shared preferences of <see cref="AppState"/>.</summary>
    public sealed class PrefsBody
    {
        public string ActiveProfileId { get; set; } = "";
        public bool Use24Hour { get; set; }
        public float Brightness { get; set; }
        public bool EffectsEnabled { get; set; }
        public bool SoundEnabled { get; set; }
        public bool BrightRoom { get; set; }
        /// <summary>The four effect levels are null when an older PC left them out.</summary>
        public EffectLevel? Glow { get; set; }
        public EffectLevel? DisplayTexture { get; set; }
        public EffectLevel? Glass { get; set; }
        public EffectLevel? Motes { get; set; }
        public VisorSettings Visor { get; set; } = new VisorSettings();

        /// <summary>
        /// Sets every preference but the active profile, which the caller switches to (or keeps, if it
        /// does not have it).
        /// </summary>
        public void ApplyTo(AppState state)
        {
            state.Use24Hour = Use24Hour;
            state.Brightness = Brightness;
            state.EffectsEnabled = EffectsEnabled;
            state.SoundEnabled = SoundEnabled;
            state.BrightRoom = BrightRoom;
            if (Glow.HasValue) state.Glow = Glow.Value;
            if (DisplayTexture.HasValue) state.DisplayTexture = DisplayTexture.Value;
            if (Glass.HasValue) state.Glass = Glass.Value;
            if (Motes.HasValue) state.Motes = Motes.Value;
            if (state.Visor == null) state.Visor = new VisorSettings();
            state.Visor.CurveRadius = Visor.CurveRadius;
        }
    }

    /// <summary>What the PC needs to know of a scan's picture. It is not part of the content hash.</summary>
    public sealed class ScanPictureInfo
    {
        /// <summary>Lowercase hex of the JPEG file.</summary>
        public string Sha256 { get; set; } = "";
        public long Bytes { get; set; }

        public static ScanPictureInfo Of(byte[] jpeg)
        {
            if (jpeg == null || jpeg.Length == 0) return null;
            return new ScanPictureInfo { Sha256 = LinkProof.Hex(LinkProof.Sha256(jpeg)), Bytes = jpeg.Length };
        }
    }

    /// <summary>The <c>scan/&lt;id&gt;</c> document. The local picture file name is not in it.</summary>
    public sealed class ScanBody
    {
        public string Id { get; set; } = "";
        public long SavedUtcMs { get; set; }
        public string Label { get; set; } = "";
        public float Confidence { get; set; }
        public float DistanceMetres { get; set; }
        public ScanDescription Description { get; set; } = new ScanDescription();
        public string Notes { get; set; } = "";
        public List<string> Tags { get; set; } = new List<string>();
        public ScanPictureInfo Picture { get; set; }
    }

    /// <summary>A scan that arrived: what to hand to the catalog, and its picture's metadata.</summary>
    public sealed class IncomingScan
    {
        public ScanEntry Entry { get; set; }

        /// <summary>Null when the scan has no picture.</summary>
        public ScanPictureInfo Picture { get; set; }
    }

    /// <summary>A typed value to apply, or the code and message for <c>sync.reject</c>.</summary>
    public sealed class DocumentRead<T> where T : class
    {
        public T Value { get; }
        public string Code { get; }

        /// <summary>Names the field; never quotes content.</summary>
        public string Message { get; }

        public bool Ok { get { return Code == null; } }

        DocumentRead(T value, string code, string message)
        {
            Value = value;
            Code = code;
            Message = message;
        }

        public static DocumentRead<T> Accepted(T value) { return new DocumentRead<T>(value, null, null); }

        public static DocumentRead<T> Rejected(string code, string message)
        {
            return new DocumentRead<T>(null, code, message);
        }
    }

    /// <summary>The headset's current content, as the documents are made from it.</summary>
    public sealed class HudContent
    {
        public AppState State { get; set; }
        public IReadOnlyList<Profile> Profiles { get; set; } = new List<Profile>();
        public IReadOnlyList<ScanEntry> Scans { get; set; } = new List<ScanEntry>();

        /// <summary>Metadata of a scan's picture, null if it has none. May be left unset.</summary>
        public System.Func<ScanEntry, ScanPictureInfo> PictureOf { get; set; }
    }
}
