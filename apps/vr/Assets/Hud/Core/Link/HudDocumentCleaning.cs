using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Hud.Core
{
    /// <summary>Cleaned copies for writing, and the small conversions writing and reading share.</summary>
    public static partial class HudDocuments
    {
        static bool SameId(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        static JObject ToObject<T>(T value)
        {
            JObject json;
            // Not JObject.FromObject or Parse: text that looks like a date has to stay text.
            LinkMessages.TryParseObject(HudJson.Write(value), out json);
            return json;
        }

        static JToken Sorted(JToken token)
        {
            if (token is JArray array)
            {
                var items = new JArray();
                foreach (JToken item in array) items.Add(Sorted(item));
                return items;
            }
            if (!(token is JObject map)) return token.DeepClone();
            var names = new List<string>();
            foreach (var pair in map) names.Add(pair.Key);
            names.Sort(StringComparer.Ordinal);
            var result = new JObject();
            foreach (string name in names) result.Add(name, Sorted(map[name]));
            return result;
        }

        static long Clamp(long value, long min, long max) { return Math.Max(min, Math.Min(max, value)); }

        static float Within(float value, float min, float max, float fallback)
        {
            return float.IsNaN(value) || float.IsInfinity(value) ? fallback : FollowMath.Clamp(value, min, max);
        }

        /// <summary>Headset clock to link time; 0 means none and stays 0.</summary>
        static long ToWire(long local, long offsetMs) { return local <= 0 ? 0 : Math.Max(0, local + offsetMs); }

        static long ToLocal(long wire, long offsetMs) { return wire <= 0 ? 0 : Math.Max(0, wire - offsetMs); }

        static FollowSettings CleanFollow(FollowSettings from)
        {
            var d = new FollowSettings();
            if (from == null) return d;
            var clean = new FollowSettings
            {
                Mode = from.Mode,
                SwayStrength = Within(from.SwayStrength, 0f, FollowSettings.MaxSwayStrength, d.SwayStrength),
                DeadZoneDegrees = Within(from.DeadZoneDegrees, 0f, 60f, d.DeadZoneDegrees),
                PitchDeadZoneDegrees = Within(from.PitchDeadZoneDegrees, 0f, 45f, d.PitchDeadZoneDegrees),
                EaseSeconds = Within(from.EaseSeconds, 0.05f, 3f, d.EaseSeconds),
                Distance = Within(from.Distance, FollowSettings.MinDistance, FollowSettings.MaxDistance, d.Distance),
                Scale = Within(from.Scale, FollowSettings.MinScale, FollowSettings.MaxScale, d.Scale)
            };
            return clean;
        }

        static List<WidgetGroup> CopyGroups(List<WidgetGroup> groups)
        {
            var copies = new List<WidgetGroup>();
            if (groups == null) return copies;
            foreach (WidgetGroup group in groups)
            {
                if (group?.Widgets == null) continue;
                var copy = new WidgetGroup
                {
                    Id = LineText.Truncate(group.Id ?? "", MaxGroupId),
                    Section = LineText.Truncate(group.Section ?? "", MaxSectionName)
                };
                foreach (WidgetPlacement w in group.Widgets)
                {
                    if (copy.Widgets.Count >= MaxGroupWidgets) break;
                    if (w == null || string.IsNullOrEmpty(w.Widget) || w.Widget.Length > MaxWidgetId) continue;
                    copy.Widgets.Add(new WidgetPlacement { Widget = w.Widget, Options = CopyOptions(w) });
                }
                if (copy.Widgets.Count > 0) copies.Add(copy);
            }
            return copies;
        }

        static Dictionary<string, string> CopyOptions(WidgetPlacement placement)
        {
            var kept = new Dictionary<string, string>();
            if (placement.Options == null) return kept;
            foreach (var pair in placement.Options)
            {
                if (kept.Count >= MaxOptions) break;
                if (string.IsNullOrEmpty(pair.Key) || pair.Key.Length > MaxOptionKey) continue;
                if (placement.Widget == NotesWidget && pair.Key == PageOption) continue;
                kept[pair.Key] = LineText.Truncate(pair.Value ?? "", MaxOptionValue);
            }
            return kept;
        }

        static ScanDescription CopyDescription(ScanDescription from)
        {
            var copy = new ScanDescription();
            if (from != null)
            {
                copy.Name = from.Name;
                copy.Category = from.Category;
                copy.Summary = from.Summary;
                if (from.Details != null) copy.Details = new List<string>(from.Details);
            }
            copy.Normalise();
            return copy;
        }

        static WeatherSettings Clean(WeatherSettings from)
        {
            bool has = from.HasLocation;
            return new WeatherSettings
            {
                HasLocation = has,
                Unit = from.Unit,
                PlaceName = has ? LineText.Flat(from.PlaceName, MaxPlaceName) : "",
                Latitude = has ? Coordinate(from.Latitude, 90) : 0,
                Longitude = has ? Coordinate(from.Longitude, 180) : 0
            };
        }

        static double Coordinate(double value, double limit)
        {
            return double.IsNaN(value) || double.IsInfinity(value) ? 0 : Math.Max(-limit, Math.Min(limit, value));
        }
    }
}
