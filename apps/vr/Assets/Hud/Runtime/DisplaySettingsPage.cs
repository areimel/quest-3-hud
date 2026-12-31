using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>The settings panel's page for the visor's curve and how bright it draws.</summary>
    public sealed class DisplaySettingsPage : ISettingsPage
    {
        const float CurveStepsPerUnit = 20f;     // steps of 0.05
        const float BrightnessStep = 0.1f;
        const float GentleRadius = 0.9f, MediumRadius = 0.75f;
        static readonly string[] RowLabels = { "Curve", "Brightness", "Bright room" };
        static readonly string[] SlidNames = { "Gentle 0.00", "Medium 0.00", "Tight 0.00", "100%" };

        readonly HudApp app;
        readonly Action refresh;

        public DisplaySettingsPage(HudApp app, Action refresh)
        {
            this.app = app;
            this.refresh = refresh;
        }

        public string Title { get { return "Display"; } }
        public IEnumerable<string> Labels { get { return RowLabels; } }
        public IEnumerable<string> CycleValues { get { return Array.Empty<string>(); } }
        public IEnumerable<string> SliderValues { get { return SlidNames; } }
        public IEnumerable<string> ButtonNames { get { return Array.Empty<string>(); } }

        /// <summary>Nothing here takes two presses.</summary>
        public void Disarm() { }

        public List<Action<SettingsRows>> Rows()
        {
            var state = app.State;
            return new List<Action<SettingsRows>>
            {
                // The slider runs on the negated radius, so that right and plus curve more.
                rows => rows.Slider("Curve", -state.Visor.CurveRadius, -VisorSettings.MaxCurveRadius,
                    -VisorSettings.MinCurveRadius, 1f / CurveStepsPerUnit, CurveValue, SetCurve),
                rows => rows.Slider("Brightness", state.Brightness, AppState.MinBrightness, AppState.MaxBrightness,
                    BrightnessStep, SettingsRows.Percent, value =>
                    {
                        state.Brightness = SettingsRows.Tenths(value, 0, AppState.MinBrightness, AppState.MaxBrightness);
                        CommitState();
                    }),
                rows => rows.Toggle("Bright room", state.BrightRoom, () =>
                {
                    state.BrightRoom = !state.BrightRoom;
                    CommitState();
                })
            };
        }

        // ---- Actions ---------------------------------------------------------------------

        /// <summary>Saves shared content and rebuilds, which also refreshes the panel.</summary>
        void CommitState()
        {
            app.MarkStateDirty();
            app.Rebuild();
        }

        /// <summary>A smaller radius curves more. The rig redraws without a rebuild.</summary>
        void SetCurve(float negated)
        {
            var visor = app.State.Visor;
            visor.CurveRadius = Mathf.Round(-negated * CurveStepsPerUnit) / CurveStepsPerUnit;
            visor.Clamp();
            app.Rig.CurveRadius = visor.CurveRadius;
            app.MarkStateDirty();
            refresh();
        }

        // ---- Formatting ------------------------------------------------------------------

        static string CurveValue(float negated)
        {
            float radius = -negated;
            string name = radius >= GentleRadius - 0.001f ? "Gentle"
                : radius >= MediumRadius - 0.001f ? "Medium" : "Tight";
            return name + " " + SettingsRows.Number(radius, "0.00");
        }
    }
}
