using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;
using UnityEngine.Networking;

namespace Hud
{
    /// <summary>
    /// Keeps the cached forecast fresh whether or not a weather widget is showing, and runs the place
    /// search. The search session lives here, so a rebuilt widget comes back as it was. Requests finish through a completion callback rather than a coroutine on the app,
    /// because the app stops all its coroutines whenever it rebuilds the HUD.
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

        public WeatherService(HudApp app)
        {
            this.app = app;
        }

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
            if (IsFetching || !app.State.Weather.HasLocation) return;
            if (LastError != null && Math.Abs(now.UtcMs - lastAttemptMs) < RetryDelayMs) return;
            if (!WeatherApi.IsStale(app.State.WeatherCache, now.UtcMs)) return;
            Fetch(now.UtcMs);
        }

        /// <summary>Fetches now, replacing any request already in flight.</summary>
        public void Refresh()
        {
            if (app.State.Weather.HasLocation) Fetch(HudTime.Now.UtcMs);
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
            Invalidate();
        }

        /// <summary>Takes the place and unit from the paired PC. The forecast is kept if neither changed.</summary>
        public void Apply(WeatherSettings incoming)
        {
            if (incoming == null) return;
            var settings = app.State.Weather;
            bool same = settings.Unit == incoming.Unit && settings.HasLocation == incoming.HasLocation
                && settings.Latitude == incoming.Latitude && settings.Longitude == incoming.Longitude;
            settings.PlaceName = incoming.PlaceName;
            settings.Latitude = incoming.Latitude;
            settings.Longitude = incoming.Longitude;
            settings.HasLocation = incoming.HasLocation;
            settings.Unit = incoming.Unit;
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

            Get(WeatherApi.GeocodingUrl(query), body =>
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
            app.State.WeatherCache = null;
            app.MarkStateDirty();
            Refresh();
        }

        void Fetch(long nowUtcMs)
        {
            int id = ++requestId;
            var unit = app.State.Weather.Unit;
            IsFetching = true;
            lastAttemptMs = nowUtcMs;

            Get(WeatherApi.ForecastUrl(app.State.Weather), body =>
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
                    Debug.LogWarning("[HUD] Weather fetch failed: " + error);
                    LastError = BadDataError;
                    return;
                }
                LastError = null;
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
