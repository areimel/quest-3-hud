using System;
using System.Collections.Generic;
using Hud.Core;
using TMPro;
using UnityEngine;
using HudUi = Hud.Ui;

namespace Hud
{
    /// <summary>Current conditions, today's range and the next few hours, plus a place picker.</summary>
    public sealed class WeatherWidget : WidgetBase
    {
        const int HoursShown = 3;
        const int ResultsShown = 3;
        const float ButtonHeight = 22f;

        enum Mode { Normal, Picking }

        WeatherService service;
        Mode mode;
        bool searching, disposed;
        int searchId;
        List<PlaceResult> results;
        string pickerMessage;

        TMP_Text place, temperature, condition, range, status;
        readonly TMP_Text[] hours = new TMP_Text[HoursShown];

        // What is on screen, so text is only rebuilt when something changes.
        bool builtLocation, builtReport;
        long shownFetched, shownMinute;
        string shownError, shownPlace;
        bool shownFetching, shown24;

        bool Strip { get { return Ctx.Size == SlotSize.Strip; } }

        protected override void Build()
        {
            service = Ctx.Service<WeatherService>();
            place = temperature = condition = range = status = null;
            Array.Clear(hours, 0, hours.Length);
            shownMinute = -1;
            builtLocation = State.Weather.HasLocation;
            builtReport = service.Report != null;

            if (mode == Mode.Picking) BuildPicker();
            else if (!builtLocation) BuildUnset();
            else if (Strip) BuildStrip();
            else BuildCorner();
        }

        public override void Dispose() { disposed = true; }

        // ---- Layouts ---------------------------------------------------------------------

        void BuildUnset()
        {
            var outer = Strip
                ? Ui.Row(Root, 12f, TextAnchor.MiddleCenter)
                : Ui.Column(Root, 6f, TextAnchor.MiddleLeft);
            Ui.Label(outer, "Weather", TextStyle.Title);
            Ui.Label(outer, "No location set", TextStyle.Small);
            var buttonRow = Strip ? outer : Ui.Row(outer);
            AddButton(buttonRow, "SET PLACE", AskForPlace, true);
        }

        void BuildCorner()
        {
            var column = Ui.Column(Root, 3f, TextAnchor.MiddleLeft);
            var top = Ui.Row(column, 6f);
            place = Ui.Label(top, "", TextStyle.Title);
            HudUi.Layout(place, flexWidth: 1f);
            AddButton(top, "SET", AskForPlace);

            if (!builtReport)
            {
                status = Ui.Label(column, "", TextStyle.Small);
                return;
            }

            var now = Ui.Row(column, 10f);
            temperature = Ui.Label(now, "", TextStyle.Hero);
            condition = Ui.Label(now, "", TextStyle.Body);

            var middle = Ui.Row(column, 10f);
            range = Ui.Label(middle, "", TextStyle.Body);
            status = Ui.Label(middle, "", TextStyle.Small);

            var next = Ui.Row(column, 14f);
            for (int i = 0; i < HoursShown; i++) hours[i] = Ui.Label(next, "", TextStyle.Small);
        }

        void BuildStrip()
        {
            var row = Ui.Row(Root, 10f, TextAnchor.MiddleLeft);

            var left = Ui.Column(row, 2f, TextAnchor.MiddleLeft);
            HudUi.Layout(left, width: 105f, flexWidth: 0f);
            place = Ui.Label(left, "", TextStyle.Title);
            AddButton(Ui.Row(left), "SET", AskForPlace);

            if (!builtReport)
            {
                status = Ui.Label(row, "", TextStyle.Small);
                return;
            }

            temperature = Ui.Label(row, "", TextStyle.Value);

            var middle = Ui.Column(row, 2f, TextAnchor.MiddleLeft);
            HudUi.Layout(middle, flexWidth: 1f);
            condition = Ui.Label(middle, "", TextStyle.Body);
            range = Ui.Label(middle, "", TextStyle.Small);
            status = Ui.Label(middle, "", TextStyle.Small);

            var next = Ui.Column(row, 0f, TextAnchor.MiddleLeft);
            HudUi.Layout(next, flexWidth: 0f);
            for (int i = 0; i < HoursShown; i++) hours[i] = Ui.Label(next, "", TextStyle.Small);
        }

        void BuildPicker()
        {
            var column = Ui.Column(Root, 3f, TextAnchor.MiddleLeft);
            if (searching || pickerMessage != null)
            {
                Ui.Label(column, "Set place", TextStyle.Title);
                Ui.Label(column, searching ? "Searching..." : pickerMessage, TextStyle.Small);
                AddButton(Ui.Row(column), "CANCEL", ClosePicker);
                return;
            }

            int count = Mathf.Min(results.Count, ResultsShown);
            if (Strip)
            {
                // Two by two: the strip is too short to stack four buttons.
                RectTransform row = null;
                for (int i = 0; i <= count; i++)
                {
                    if (i % 2 == 0) row = Ui.Row(column);
                    if (i < count) AddResult(row, results[i]);
                    else AddWideButton(row, "CANCEL", ClosePicker);
                }
                return;
            }

            Ui.Label(column, "Set place", TextStyle.Title);
            for (int i = 0; i < count; i++) AddResult(column, results[i]);
            AddWideButton(column, "CANCEL", ClosePicker);
        }

        void AddResult(Transform parent, PlaceResult result)
        {
            AddWideButton(parent, result.DisplayName, () =>
            {
                mode = Mode.Normal;
                service.SetPlace(result);
                Rebuild();
            });
        }

        /// <summary>A button that shares the available width and cuts off a long label.</summary>
        void AddWideButton(Transform parent, string label, Action onClick)
        {
            var layout = AddButton(parent, label, onClick);
            layout.minWidth = 0f;
            layout.preferredWidth = 0f;
            layout.flexibleWidth = 1f;
        }

        UnityEngine.UI.LayoutElement AddButton(Transform parent, string label, Action onClick, bool emphasised = false)
        {
            var button = Ui.Button(parent, label, onClick, emphasised);
            return HudUi.Layout(button, height: ButtonHeight);
        }

        // ---- Picking a place -------------------------------------------------------------

        void AskForPlace()
        {
            Ctx.Service<TextEntryService>().Request("", Search);
        }

        void Search(string query)
        {
            // The HUD may have been rebuilt while the keyboard was open.
            if (disposed || string.IsNullOrWhiteSpace(query)) return;

            int id = ++searchId;
            mode = Mode.Picking;
            searching = true;
            pickerMessage = null;
            Rebuild();

            service.SearchPlace(query, (places, error) =>
            {
                if (disposed || id != searchId) return;
                searching = false;
                results = places;
                pickerMessage = error ?? (places.Count == 0 ? "No match" : null);
                Rebuild();
            });
        }

        void ClosePicker()
        {
            searchId++;
            mode = Mode.Normal;
            Rebuild();
        }

        // ---- Refreshing ------------------------------------------------------------------

        public override void Tick(HudTime now)
        {
            if (mode == Mode.Picking) return;

            var report = service.Report;
            if (builtLocation != State.Weather.HasLocation || builtReport != (report != null)) Rebuild();
            if (!builtLocation) return;

            long fetched = report != null ? report.FetchedUtcMs : 0L;
            long minute = now.UtcMs / 60000;    // covers the age text and hours passing
            if (minute == shownMinute && fetched == shownFetched && service.LastError == shownError
                && service.IsFetching == shownFetching && State.Use24Hour == shown24
                && State.Weather.PlaceName == shownPlace) return;
            shownMinute = minute;
            shownFetched = fetched;
            shownError = service.LastError;
            shownFetching = service.IsFetching;
            shown24 = State.Use24Hour;
            shownPlace = State.Weather.PlaceName;

            place.text = ShortName(shownPlace);
            if (report == null)
            {
                status.text = shownFetching || shownError == null ? "Loading..." : shownError;
                return;
            }

            temperature.text = WeatherApi.FormatTemperature(report.Temperature, report.Unit);
            condition.text = WeatherCodes.Describe(report.Code);
            range.text = "H " + Degrees(report.High, report.Unit) + "  L " + Degrees(report.Low, report.Unit);
            ShowStatus(report, now);
            ShowHours(report, now);
        }

        void ShowStatus(WeatherReport report, HudTime now)
        {
            bool old = shownError != null || now.UtcMs - report.FetchedUtcMs > WeatherApi.RefreshIntervalMs;
            string age = old ? WeatherApi.FormatAge(report.FetchedUtcMs, now.UtcMs) : "";
            status.text = !old ? "" : (shownError != null ? shownError + " - " + age : "Updated " + age);

            // The corner has room for both; in the strip the status takes the range's line.
            status.gameObject.SetActive(old);
            if (Strip) range.gameObject.SetActive(!old);
        }

        void ShowHours(WeatherReport report, HudTime now)
        {
            int shown = 0;
            for (int i = 0; i < report.NextHours.Count && shown < HoursShown; i++)
            {
                var hour = report.NextHours[i];
                if (hour.TimeUtcMs <= now.UtcMs) continue;    // an old cache holds past hours
                var local = DateTimeOffset.FromUnixTimeMilliseconds(hour.TimeUtcMs).LocalDateTime;
                hours[shown++].text = ClockFormat.Time(local, State.Use24Hour) + " " + Degrees(hour.Temperature, report.Unit);
            }
            while (shown < HoursShown) hours[shown++].text = "";
        }

        /// <summary>A temperature without its unit letter, for the secondary figures.</summary>
        static string Degrees(double value, TemperatureUnit unit)
        {
            return WeatherApi.FormatTemperature(value, unit).TrimEnd('C', 'F');
        }

        static string ShortName(string placeName)
        {
            if (string.IsNullOrEmpty(placeName)) return "Weather";
            int comma = placeName.IndexOf(',');
            return comma > 0 ? placeName.Substring(0, comma).Trim() : placeName;
        }
    }
}
