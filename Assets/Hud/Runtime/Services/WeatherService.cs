using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine.Networking;

namespace Hud
{
    /// <summary>
    /// Keeps the cached forecast fresh whether or not a weather widget is showing, and runs the place
    /// search. Requests finish through a completion callback rather than a coroutine on the app,
    /// because the app stops all its coroutines whenever it rebuilds the HUD.
    /// </summary>
    public sealed class WeatherService : IHudService
    {
        const long RetryDelayMs = 60 * 1000;
        const int TimeoutSeconds = 15;
        const int MaxErrorLength = 32;
        const string OfflineError = "Offline";

        readonly HudApp app;
        long lastAttemptMs;
        int requestId;      // only the newest forecast request may write its result

        public WeatherService(HudApp app)
        {
            this.app = app;
        }

        /// <summary>The cached forecast, or null if none has been fetched for this place and unit.</summary>
        public WeatherReport Report { get { return app.State.WeatherCache; } }
        public bool IsFetching { get; private set; }
        /// <summary>Why the last fetch failed, or null.</summary>
        public string LastError { get; private set; }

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

        /// <summary>Looks up places by name. The error is null on success, even with no matches.</summary>
        public void SearchPlace(string query, Action<List<PlaceResult>, string> done)
        {
            if (done == null) return;
            Get(WeatherApi.GeocodingUrl(query), body =>
            {
                if (body == null)
                {
                    done(new List<PlaceResult>(), OfflineError);
                    return;
                }
                List<PlaceResult> places;
                string error;
                bool parsed = WeatherApi.TryParseGeocoding(body, out places, out error);
                done(places, parsed ? null : Shorten(error));
            });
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
                    LastError = Shorten(error);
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

        static string Shorten(string error)
        {
            if (string.IsNullOrEmpty(error)) return "Weather error";
            return error.Length <= MaxErrorLength ? error : error.Substring(0, MaxErrorLength - 3) + "...";
        }
    }
}
