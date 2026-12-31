using System;
using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    /// <summary>
    /// Reading an arriving body: the typed value to apply, or why not. Parse the body text only with
    /// <see cref="LinkMessages.TryParseObject"/>. Nothing given here is changed.
    /// </summary>
    public static partial class HudDocuments
    {
        static readonly char[] CrLf = { '\r', '\n' };
        static readonly char[] AnyBreak = { '\r', '\n', '\u0085', '\u2028', '\u2029' };

        /// <param name="existing">The stored profile of that id, or null; its note pages are kept.</param>
        /// <param name="storedIds">Every profile id, to refuse one that differs only in case.</param>
        public static DocumentRead<Profile> ReadProfile(string documentId, JObject body, Profile existing,
            IEnumerable<string> storedIds)
        {
            return Read<Profile>(documentId, DocumentIds.ProfileKind, body, check =>
            {
                string id = ReadId(check, documentId, body);
                check.Integer(body, "version", "version", Profile.CurrentVersion, Profile.CurrentVersion);
                var profile = new Profile
                {
                    Id = id,
                    Name = check.Text(body, "name", "name", LinkLimits.MaxProfileNameLength, 1),
                    ThemeId = check.Text(body, "themeId", "themeId", LinkLimits.MaxProfileNameLength, 1),
                    Follow = ReadFollow(check, check.Child(body, "follow", "follow"))
                };
                var groupIds = new HashSet<string>(StringComparer.Ordinal);
                profile.Groups = ReadGroups(check, body, "groups", true, groupIds);
                if (BodyCheck.Get(body, "unplaced") != null)
                    profile.Unplaced = ReadGroups(check, body, "unplaced", false, groupIds);
                return profile;
            }, profile =>
            {
                if (storedIds != null)
                    foreach (string stored in storedIds)
                        if (SameId(stored, profile.Id) && !string.Equals(stored, profile.Id, StringComparison.Ordinal))
                            return DocumentRead<Profile>.Rejected(RejectCodes.Conflict, "id: differs only in case");
                profile.Normalise();
                KeepPages(profile, existing);
                return DocumentRead<Profile>.Accepted(profile);
            });
        }

        /// <summary>The list as it arrived; hand it to <see cref="NotesBook.Apply"/>, which repairs it.</summary>
        public static DocumentRead<NoteList> ReadNotes(string documentId, JObject body)
        {
            return Read<NoteList>(documentId, DocumentIds.NotesKind, body, check =>
            {
                var list = new NoteList
                {
                    Id = ReadId(check, documentId, body),
                    Name = check.Text(body, "name", "name", NotesBook.MaxNameLength, 0, AnyBreak)
                };
                foreach (JToken token in check.List(body, "lines", "lines", NotesBook.MaxLinesPerList))
                {
                    JObject line = check.Child(token, "lines");
                    list.Lines.Add(new NoteLine
                    {
                        Text = check.Text(line, "text", "lines.text", NotesBook.MaxLineLength, 0, AnyBreak),
                        IsCheckbox = check.Bool(line, "isCheckbox", "lines.isCheckbox"),
                        Done = check.Bool(line, "done", "lines.done")
                    });
                }
                return list;
            });
        }

        /// <summary>
        /// True when the headset had to rename an arriving list because another has its name, so that it
        /// must send the list back with a new revision (protocol 5.4).
        /// </summary>
        public static bool WasRenamed(NoteList incoming, NoteList applied)
        {
            string wanted = LineText.Joined(incoming.Name, NotesBook.MaxNameLength);
            return wanted.Length > 0 && applied != null && !string.Equals(applied.Name, wanted, StringComparison.Ordinal);
        }

        /// <param name="existing">The present timer, whose local default mode key is kept.</param>
        public static DocumentRead<TimerState> ReadTimer(string documentId, JObject body, TimerState existing, long offsetMs)
        {
            return Read<TimerState>(documentId, DocumentIds.Timer, body, check => new TimerState
            {
                Mode = check.Choice<TimerMode>(body, "mode", "mode"),
                Running = check.Bool(body, "running", "running"),
                DurationMs = check.Integer(body, "durationMs", "durationMs", TimerEngine.MinLengthMs, LinkLimits.MaxTimerMs),
                AnchorUtcMs = ToLocal(check.Integer(body, "anchorUtcMs", "anchorUtcMs", 0, long.MaxValue), offsetMs),
                AccumulatedMs = check.Integer(body, "accumulatedMs", "accumulatedMs", 0, long.MaxValue),
                Label = check.Text(body, "label", "label", LinkLimits.MaxTimerLabelLength, 0, CrLf),
                Phase = check.Choice<PomodoroPhase>(body, "phase", "phase"),
                WorkMs = check.Integer(body, "workMs", "workMs", TimerEngine.MinLengthMs, LinkLimits.MaxTimerMs),
                BreakMs = check.Integer(body, "breakMs", "breakMs", TimerEngine.MinLengthMs, LinkLimits.MaxTimerMs),
                CompletedPomodoros = (int)check.Integer(body, "completedPomodoros", "completedPomodoros", 0, int.MaxValue),
                AlertPending = check.Bool(body, "alertPending", "alertPending"),
                AlertDueUtcMs = ToLocal(check.Integer(body, "alertDueUtcMs", "alertDueUtcMs", 0, long.MaxValue), offsetMs),
                DefaultModeKey = existing?.DefaultModeKey ?? ""
            });
        }

        public static DocumentRead<WeatherSettings> ReadWeather(string documentId, JObject body)
        {
            return Read<WeatherSettings>(documentId, DocumentIds.Weather, body, check => Clean(new WeatherSettings
            {
                PlaceName = check.Text(body, "placeName", "placeName", LinkLimits.MaxPlaceNameLength, 0, CrLf),
                Latitude = check.Number(body, "latitude", "latitude", -90, 90),
                Longitude = check.Number(body, "longitude", "longitude", -180, 180),
                HasLocation = check.Bool(body, "hasLocation", "hasLocation"),
                Unit = check.Choice<TemperatureUnit>(body, "unit", "unit")
            }));
        }

        public static DocumentRead<PrefsBody> ReadPrefs(string documentId, JObject body)
        {
            return Read<PrefsBody>(documentId, DocumentIds.Prefs, body, check =>
            {
                JObject visor = check.Child(body, "visor", "visor");
                return new PrefsBody
                {
                    ActiveProfileId = check.SafeId(body, "activeProfileId", "activeProfileId"),
                    Use24Hour = check.Bool(body, "use24Hour", "use24Hour"),
                    Brightness = (float)check.Number(body, "brightness", "brightness",
                        Bound(AppState.MinBrightness), Bound(AppState.MaxBrightness)),
                    EffectsEnabled = check.Bool(body, "effectsEnabled", "effectsEnabled"),
                    SoundEnabled = check.Bool(body, "soundEnabled", "soundEnabled"),
                    BrightRoom = check.Bool(body, "brightRoom", "brightRoom"),
                    Glow = OptionalLevel(check, body, "glow"),
                    DisplayTexture = OptionalLevel(check, body, "displayTexture"),
                    Glass = OptionalLevel(check, body, "glass"),
                    Motes = OptionalLevel(check, body, "motes"),
                    Visor = new VisorSettings
                    {
                        CurveRadius = (float)check.Number(visor, "curveRadius", "visor.curveRadius",
                            Bound(VisorSettings.MinCurveRadius), Bound(VisorSettings.MaxCurveRadius))
                    }
                };
            });
        }

        /// <summary>Null when absent, which an older PC's body is; a value that is there must be a level.</summary>
        static EffectLevel? OptionalLevel(BodyCheck check, JObject body, string name)
        {
            if (BodyCheck.Get(body, name) == null) return null;
            return check.Choice<EffectLevel>(body, name, name);
        }

        /// <param name="existing">
        /// The saved scan of that id, or null. For a saved one only the description, notes and tags are
        /// taken, and its picture file is kept.
        /// </param>
        public static DocumentRead<IncomingScan> ReadScan(string documentId, JObject body, ScanEntry existing)
        {
            return Read<IncomingScan>(documentId, DocumentIds.ScanKind, body, check =>
            {
                JObject d = check.Child(body, "description", "description");
                var description = new ScanDescription
                {
                    Name = check.Text(d, "name", "description.name", ScanDescription.MaxNameLength, 0, CrLf),
                    Category = check.Text(d, "category", "description.category", ScanDescription.MaxCategoryLength, 0, CrLf),
                    Summary = check.Text(d, "summary", "description.summary", ScanDescription.MaxSummaryLength, 0, CrLf)
                };
                foreach (JToken token in check.List(d, "details", "description.details", ScanDescription.MaxDetails))
                    description.Details.Add(check.TextOf(token, "description.details", ScanDescription.MaxDetailLength, 0, CrLf));

                var entry = new ScanEntry
                {
                    Id = ReadId(check, documentId, body),
                    SavedUtcMs = check.Integer(body, "savedUtcMs", "savedUtcMs", 0, long.MaxValue),
                    Label = check.Text(body, "label", "label", LinkLimits.MaxScanLabelLength, 0, CrLf),
                    Confidence = (float)check.Number(body, "confidence", "confidence", 0, 1),
                    DistanceMetres = (float)check.Number(body, "distanceMetres", "distanceMetres", 0, LinkLimits.MaxScanDistanceMetres),
                    Description = description,
                    Notes = check.Text(body, "notes", "notes", ScanEntry.MaxNotesLength)
                };
                foreach (JToken token in check.List(body, "tags", "tags", ScanEntry.MaxTags))
                    entry.Tags.Add(check.TextOf(token, "tags", ScanEntry.MaxTagLength, 0, CrLf));

                ScanPictureInfo picture = null;
                if (BodyCheck.Get(body, "picture") != null)
                {
                    JObject p = check.Child(body, "picture", "picture");
                    picture = new ScanPictureInfo
                    {
                        Sha256 = check.Text(p, "sha256", "picture.sha256", int.MaxValue),
                        Bytes = check.Integer(p, "bytes", "picture.bytes", 0, long.MaxValue)
                    };
                    if (!IsSha256(picture.Sha256)) check.Invalid("picture.sha256");
                }

                entry.Description.Normalise();
                entry.CleanNotesAndTags();
                if (existing != null)
                {
                    entry.SavedUtcMs = existing.SavedUtcMs;
                    entry.Label = existing.Label;
                    entry.Confidence = existing.Confidence;
                    entry.DistanceMetres = existing.DistanceMetres;
                    entry.ImageFile = existing.ImageFile;
                }
                return new IncomingScan { Entry = entry, Picture = picture };
            });
        }

        /// <summary>Why a tombstone is unacceptable, or null. Timer, weather and prefs cannot be deleted.</summary>
        public static string CheckDelete(string documentId)
        {
            switch (DocumentIds.KindOf(documentId))
            {
                case null: return RejectCodes.UnknownKind;
                case DocumentIds.ProfileKind:
                case DocumentIds.NotesKind:
                case DocumentIds.ScanKind: return null;
                default: return RejectCodes.Invalid;
            }
        }

        // ---- Shared

        static DocumentRead<T> Read<T>(string documentId, string kind, JObject body, Func<BodyCheck, T> parse,
            Func<T, DocumentRead<T>> finish = null) where T : class
        {
            string actual = DocumentIds.KindOf(documentId);
            if (actual == null) return DocumentRead<T>.Rejected(RejectCodes.UnknownKind, "unknown document id");
            if (actual != kind) return DocumentRead<T>.Rejected(RejectCodes.Invalid, "body: for another kind");
            if (body == null) return DocumentRead<T>.Rejected(RejectCodes.Invalid, "body: missing");

            var check = new BodyCheck();
            T value;
            try
            {
                if (Encoding.UTF8.GetByteCount(body.ToString(Formatting.None)) > LinkProtocol.MaxDocumentBytes)
                    return DocumentRead<T>.Rejected(RejectCodes.TooLarge, "body: too large");
                value = parse(check);
            }
            catch (Exception e) when (e is JsonException || e is ArgumentException || e is InvalidCastException
                || e is FormatException || e is OverflowException)
            {
                // The exception's message can quote content, so it is dropped.
                return DocumentRead<T>.Rejected(RejectCodes.Invalid, "body: unreadable");
            }
            if (check.Code != null) return DocumentRead<T>.Rejected(check.Code, check.Message);
            return finish != null ? finish(value) : DocumentRead<T>.Accepted(value);
        }

        static string ReadId(BodyCheck check, string documentId, JObject body)
        {
            string id = check.SafeId(body, "id", "id");
            if (id != DocumentIds.PartOf(documentId)) check.Mismatched();
            return id;
        }

        static bool IsSha256(string text)
        {
            if (text.Length != 64) return false;
            foreach (char c in text)
                if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f')) return false;
            return true;
        }
    }
}
