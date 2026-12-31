using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace Hud
{
    /// <summary>
    /// Keeps the cached forecast fresh whether or not a weather widget is showing, and runs the place
    /// search. The search session lives here, so a rebuilt widget comes back as it was. Requests finish
    /// through a completion callback rather than a coroutine on the app, because the app stops all its
    /// coroutines whenever it rebuilds the HUD. While a paired phone gives a fresh location, the forecast
    /// is for that place; it is held in memory only and never saved as the wearer's chosen place.
    /// </summary>
    public sealed class WeatherService : IHudService
    {
        const long RetryDelayMs = 60 * 1000;
        const int TimeoutSeconds = 15;
        const string OfflineError = "No connection. Retrying.";
        const string BadDataError = "Bad weather data. Retrying.";

        readonly HudApp app;
        long lastAttemptMs;
        int requestId;      // only the newest forecast request may write its result
        int searchId;       // likewise for the place search
        static readonly List<PlaceResult> NoResults = new List<PlaceResult>();
        readonly PhonePlace phonePlace = new PhonePlace();
        WeatherSettings phoneSettings;    // the chosen settings at the phone's location; null = make again
        bool moved;         // the phone has moved on since the forecast was fetched
        Action<string, Action<string>> send;    // the web request, or a test's stand-in

        public WeatherService(HudApp app)
        {
            this.app = app;
            send = Get;
        }

        /// <summary>The place and unit forecasts are fetched for: the chosen ones, or the phone's location.</summary>
        public WeatherSettings Settings
        {
            get
            {
                var own = app.State.Weather;
                if (!phonePlace.InUse) return own;
                if (phoneSettings == null || phoneSettings.Unit != own.Unit) phoneSettings = phonePlace.Effective(own);
                return phoneSettings;
            }
        }

        public bool UsesPhone { get { return phonePlace.InUse; } }

        /// <summary>Replaces the web request, for tests; null restores the real one.</summary>
        public void UseRequests(Action<string, Action<string>> replacement) { send = replacement ?? Get; }

        /// <summary>The cached forecast, or null if none has been fetched for this place and unit.</summary>
        public WeatherReport Report { get { return app.State.WeatherCache; } }
        public bool IsFetching { get; private set; }
        /// <summary>Why the last fetch failed, as a sentence for the wearer, or null.</summary>
        public string LastError { get; private set; }

        /// <summary>True from a search being made until a place is chosen or it is cancelled.</summary>
        public bool PickerOpen { get; private set; }
        public bool IsSearching { get; private set; }
        /// <summary>The places found. Never null.</summary>
        public IReadOnlyList<PlaceResult> Results { get; private set; } = NoResults;
        /// <summary>Why there are no places to choose from, or null.</summary>
        public string SearchMessage { get; private set; }
        /// <summary>Changes whenever any of the search session does.</summary>
        public int SearchVersion { get; private set; }

        public void Tick(HudTime now)
        {
            FollowPhone(now.UtcMs);
            if (IsFetching || !Settings.HasLocation) return;
            if (LastError != null && Math.Abs(now.UtcMs - lastAttemptMs) < RetryDelayMs) return;
            if (!moved && !WeatherApi.IsStale(app.State.WeatherCache, now.UtcMs)) return;
            Fetch(now.UtcMs);
        }

        /// <summary>
        /// Takes up or drops the phone's location. Changing between it and the chosen place drops the
        /// forecast; a phone that has only moved keeps the old one on screen until the new one arrives.
        /// </summary>
        void FollowPhone(long nowMs)
        {
            bool before = phonePlace.InUse;
            bool changed;
            if (app.State.UsePhoneLocation)
            {
                var phone = app.Services.Get<PhoneSensorService>();    // registered after this service
                changed = phone != null
                    ? phonePlace.Update(phone.Latest.Location, nowMs, phone.IsPaired)
                    : phonePlace.Clear();
            }
            else changed = phonePlace.Clear();
            if (changed) phoneSettings = null;

            // The second test also catches a cache left from before a restart.
            var report = app.State.WeatherCache;
            if (phonePlace.InUse != before || (report != null && report.FromPhone != phonePlace.InUse)) Invalidate();
            else if (changed)
            {
                moved = true;
                if (IsFetching) Fetch(nowMs);    // the request in flight is for the old place
            }
        }

        /// <summary>Fetches now, replacing any request already in flight.</summary>
        public void Refresh()
        {
            if (Settings.HasLocation) Fetch(HudTime.Now.UtcMs);
        }

        public void ToggleUnit()
        {
            var settings = app.State.Weather;
            settings.Unit = settings.Unit == TemperatureUnit.Celsius ? TemperatureUnit.Fahrenheit : TemperatureUnit.Celsius;
            Invalidate();
        }

        public void SetPlace(PlaceResult place)
        {
            if (place == null) return;
            var settings = app.State.Weather;
            settings.PlaceName = string.IsNullOrEmpty(place.DisplayName) ? place.Name : place.DisplayName;
            settings.Latitude = place.Latitude;
            settings.Longitude = place.Longitude;
            settings.HasLocation = true;
            phoneSettings = null;
            if (!phonePlace.InUse)
            {
                Invalidate();
                return;
            }
            // Saved for later: the forecast on screen is the phone's and stays.
            app.MarkStateDirty();
            app.Alerts.Notify("Saved. Using phone location now.");
        }

        /// <summary>Takes the place and unit from the paired PC. The forecast is kept if neither changed.</summary>
        public void Apply(WeatherSettings incoming)
        {
            if (incoming == null) return;
            var settings = app.State.Weather;
            bool same = settings.Unit == incoming.Unit && settings.HasLocation == incoming.HasLocation
                && settings.Latitude == incoming.Latitude && settings.Longitude == incoming.Longitude;
            // With the phone's location in use, only the unit bears on the forecast.
            if (phonePlace.InUse) same = settings.Unit == incoming.Unit;
            settings.PlaceName = incoming.PlaceName;
            settings.Latitude = incoming.Latitude;
            settings.Longitude = incoming.Longitude;
            settings.HasLocation = incoming.HasLocation;
            settings.Unit = incoming.Unit;
            phoneSettings = null;
            if (same) app.MarkStateDirty();
            else Invalidate();
        }

        /// <summary>Opens the keyboard; what is typed starts a search.</summary>
        public void AskForPlace()
        {
            app.Services.Get<TextEntryService>().Request("", Search);
        }

        /// <summary>Looks up places by name, replacing any search already in flight.</summary>
        public void Search(string query)
        {
            if (string.IsNullOrWhiteSpace(query)) return;
            int id = ++searchId;
            SetSession(true, true, NoResults, null);

            send(WeatherApi.GeocodingUrl(query), body =>
            {
                if (id != searchId) return;
                if (body == null)
                {
                    SetSession(true, false, NoResults, "No connection.");
                    return;
                }
                List<PlaceResult> places;
                string error;
                if (!WeatherApi.TryParseGeocoding(body, out places, out error))
                {
                    Debug.LogWarning("[HUD] Place search failed: " + error);
                    SetSession(true, false, NoResults, "Search failed.");
                    return;
                }
                SetSession(true, false, places, places.Count == 0 ? "No places found." : null);
            });
        }

        public void ChoosePlace(PlaceResult place)
        {
            ClosePicker();
            SetPlace(place);
        }

        public void ClosePicker()
        {
            searchId++;
            SetSession(false, false, NoResults, null);
        }

        void SetSession(bool open, bool searching, IReadOnlyList<PlaceResult> results, string message)
        {
            PickerOpen = open;
            IsSearching = searching;
            Results = results;
            SearchMessage = message;
            SearchVersion++;
        }

        /// <summary>The place or unit changed, so the cache and any request in flight are obsolete.</summary>
        void Invalidate()
        {
            requestId++;
            IsFetching = false;
            LastError = null;
            moved = false;
            app.State.WeatherCache = null;
            app.MarkStateDirty();
            Refresh();
        }

        void Fetch(long nowUtcMs)
        {
            int id = ++requestId;
            var settings = Settings;
            var unit = settings.Unit;
            bool fromPhone = UsesPhone;
            IsFetching = true;
            lastAttemptMs = nowUtcMs;

            send(WeatherApi.ForecastUrl(settings), body =>
            {
                if (id != requestId) return;
                IsFetching = false;
                if (body == null)
                {
                    LastError = OfflineError;
                    return;
                }

                WeatherReport report;
                string error;
                if (!WeatherApi.TryParseForecast(body, unit, HudTime.Now.UtcMs, out report, out error))
                {
                    // The server's text can quote the coordinates back, so it stays out for the phone's.
                    Debug.LogWarning(fromPhone ? "[HUD] Weather fetch failed." : "[HUD] Weather fetch failed: " + error);
                    LastError = BadDataError;
                    return;
                }
                LastError = null;
                moved = false;
                report.FromPhone = fromPhone;
                app.State.WeatherCache = report;
                app.MarkStateDirty();
            });
        }

        /// <summary>
        /// GET with a timeout. <paramref name="done"/> receives the response body, including that of an
        /// HTTP error (it carries the reason), or null if the network failed.
        /// </summary>
        void Get(string url, Action<string> done)
        {
            var request = UnityWebRequest.Get(url);
            request.timeout = TimeoutSeconds;
            request.SendWebRequest().completed += _ =>
            {
                string body = null;
                using (request)
                {
                    bool answered = request.result == UnityWebRequest.Result.Success
                        || request.result == UnityWebRequest.Result.ProtocolError;
                    if (answered && request.downloadHandler != null) body = request.downloadHandler.text;
                }
                if (app == null) return;    // destroyed while the request was in flight
                done(body);
            };
        }
    }
}
