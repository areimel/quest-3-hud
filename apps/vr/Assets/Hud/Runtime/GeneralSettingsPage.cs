using System;
using System.Collections.Generic;
using Hud.Core;

namespace Hud
{
    /// <summary>The settings panel's page for sound, the clock and the temperature unit.</summary>
    public sealed class GeneralSettingsPage : ISettingsPage
    {
        static readonly string[] RowLabels = { "Sound", "Clock", "Temperature" };
        static readonly string[] CycledNames = { "24-hour" };

        readonly HudApp app;

        public GeneralSettingsPage(HudApp app)
        {
            this.app = app;
        }

        public string Title { get { return "General"; } }
        public IEnumerable<string> Labels { get { return RowLabels; } }
        public IEnumerable<string> CycleValues { get { return CycledNames; } }
        public IEnumerable<string> SliderValues { get { return Array.Empty<string>(); } }
        public IEnumerable<string> ButtonNames { get { return Array.Empty<string>(); } }

        /// <summary>Nothing here takes two presses.</summary>
        public void Disarm() { }

        public List<Action<SettingsRows>> Rows()
        {
            var state = app.State;
            bool celsius = state.Weather.Unit == TemperatureUnit.Celsius;
            return new List<Action<SettingsRows>>
            {
                rows => rows.Toggle("Sound", state.SoundEnabled, () =>
                {
                    state.SoundEnabled = !state.SoundEnabled;
                    CommitState();
                }),
                rows => rows.Cycle("Clock", state.Use24Hour ? "24-hour" : "12-hour", () =>
                {
                    state.Use24Hour = !state.Use24Hour;
                    CommitState();
                }),
                rows => rows.Cycle("Temperature", celsius ? "\u00B0C" : "\u00B0F", ToggleUnit)
            };
        }

        // ---- Actions ---------------------------------------------------------------------

        /// <summary>Saves shared content and rebuilds, which also refreshes the panel.</summary>
        void CommitState()
        {
            app.MarkStateDirty();
            app.Rebuild();
        }

        void ToggleUnit()
        {
            var weather = app.Services.Get<WeatherService>();
            if (weather != null)
            {
                weather.ToggleUnit();       // also drops the cache and refetches
            }
            else
            {
                var settings = app.State.Weather;
                settings.Unit = settings.Unit == TemperatureUnit.Celsius ? TemperatureUnit.Fahrenheit : TemperatureUnit.Celsius;
                app.State.WeatherCache = null;
            }
            CommitState();
        }
    }
}
