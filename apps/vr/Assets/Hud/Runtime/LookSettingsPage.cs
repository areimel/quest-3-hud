using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>The settings panel's page for the visor's look and the shared preferences.</summary>
    public sealed class LookSettingsPage : ISettingsPage
    {
        const float CurveStepsPerUnit = 20f;     // steps of 0.05
        const float GentleRadius = 0.9f, MediumRadius = 0.75f;
        static readonly string[] RowLabels =
        {
            "Curve", "Brightness", "Bright room", "Effects", "Sound", "Clock", "Temperature"
        };
        static readonly string[] CycledNames = { "24-hour" };
        static readonly string[] SteppedNames = { "Gentle 0.00", "Medium 0.00", "Tight 0.00", "100%" };

        readonly HudApp app;
        readonly Action refresh;

        public LookSettingsPage(HudApp app, Action refresh)
        {
            this.app = app;
            this.refresh = refresh;
        }

        public IEnumerable<string> Labels { get { return RowLabels; } }
        public IEnumerable<string> CycleValues { get { return CycledNames; } }
        public IEnumerable<string> StepperValues { get { return SteppedNames; } }
        public IEnumerable<string> ButtonNames { get { return Array.Empty<string>(); } }

        /// <summary>Nothing here takes two presses.</summary>
        public void Disarm() { }

        public List<Action<SettingsRows>> Rows()
        {
            var state = app.State;
            float radius = state.Visor.CurveRadius;
            bool celsius = state.Weather.Unit == TemperatureUnit.Celsius;
            return new List<Action<SettingsRows>>
            {
                rows => rows.Stepper("Curve", CurveName(radius) + " " + SettingsRows.Number(radius, "0.00"), StepCurve),
                rows => rows.Stepper("Brightness", SettingsRows.Percent(state.Brightness), step =>
                {
                    state.Brightness = SettingsRows.Tenths(state.Brightness, step, AppState.MinBrightness,
                        AppState.MaxBrightness);
                    CommitState();
                }),
                rows => rows.Toggle("Bright room", state.BrightRoom, () =>
                {
                    state.BrightRoom = !state.BrightRoom;
                    CommitState();
                }),
                rows => rows.Toggle("Effects", state.EffectsEnabled, () =>
                {
                    state.EffectsEnabled = !state.EffectsEnabled;
                    CommitState();
                }),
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

        /// <summary>Plus curves more, which is a smaller radius. The rig redraws without a rebuild.</summary>
        void StepCurve(int step)
        {
            var visor = app.State.Visor;
            visor.CurveRadius = Mathf.Round(visor.CurveRadius * CurveStepsPerUnit - step) / CurveStepsPerUnit;
            visor.Clamp();
            app.Rig.CurveRadius = visor.CurveRadius;
            app.MarkStateDirty();
            refresh();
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

        // ---- Formatting ------------------------------------------------------------------

        static string CurveName(float radius)
        {
            if (radius >= GentleRadius - 0.001f) return "Gentle";
            return radius >= MediumRadius - 0.001f ? "Medium" : "Tight";
        }
    }
}
