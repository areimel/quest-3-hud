using System;
using System.Globalization;
using Hud.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// The settings shown in the middle of the view during edit mode (PRD section 6.6): profile,
    /// theme, follow behaviour, brightness and the shared preferences. Every change applies and
    /// saves at once.
    /// </summary>
    public sealed class SettingsPanel
    {
        const float Depth = 0.92f;
        const int SortingOrder = 20;
        const float RowHeight = 23f;
        const float RowSpacing = 3f;
        const float LabelWidth = 100f;
        const float ValueWidth = 60f;
        const float StepWidth = 34f;
        const float CycleWidth = 154f;
        static readonly Vector2 Size = new Vector2(340f, 280f);

        const float DeadZoneStep = 2f, DeadZoneMin = 6f, DeadZoneMax = 40f;
        static readonly float[] SwayStrengths = { 0f, 0.5f, 1f, FollowSettings.MaxSwayStrength };
        static readonly string[] SwayNames = { "OFF", "LOW", "MEDIUM", "HIGH" };

        enum Confirm { None, Reset, Delete }

        readonly HudApp app;
        readonly Action onDone;
        RectTransform canvas;
        Confirm confirm;         // reset and delete lose work, so they take two presses
        Profile shownProfile;

        public SettingsPanel(HudApp app, Action onDone)
        {
            this.app = app;
            this.onDone = onDone;
        }

        public void Show()
        {
            if (canvas == null)
            {
                var centre = SectionLayout.Get(SectionId.Centre).Rect;
                canvas = app.Rig.AddCanvas("Settings", new FlatRect(centre.X, centre.Y, Size.x, Size.y), Depth, SortingOrder);
            }
            canvas.gameObject.SetActive(true);
            confirm = Confirm.None;
            Refresh();
        }

        public void Hide()
        {
            if (canvas == null) return;
            Ui.Clear(canvas);
            canvas.gameObject.SetActive(false);
        }

        /// <summary>Rebuilds the panel from current values. Does nothing while hidden.</summary>
        public void Refresh()
        {
            if (canvas == null || !canvas.gameObject.activeSelf) return;
            if (!ReferenceEquals(shownProfile, app.Active))
            {
                shownProfile = app.Active;
                confirm = Confirm.None;
            }

            Ui.Clear(canvas);
            var ui = app.Ui;
            var column = ui.Column(ui.Dialog(canvas), RowSpacing);
            var follow = app.Active.Follow;

            Cycle(ui, column, "PROFILE", app.Active.Name, () => app.SwitchProfile(app.Profiles.Next(app.Active.Id)));
            BuildProfileActions(ui, column);
            Cycle(ui, column, "THEME", app.Themes.Get(app.Active.ThemeId).Name,
                () => app.SetTheme(app.Themes.Next(app.Active.ThemeId)));
            Cycle(ui, column, "FOLLOW", FollowName(follow.Mode), NextFollowMode);

            Stepper(ui, column, "DISTANCE", follow.Distance.ToString("0.0", CultureInfo.InvariantCulture) + " m", step =>
            {
                follow.Distance = Tenths(follow.Distance, step, FollowSettings.MinDistance, FollowSettings.MaxDistance);
                ApplyFollow();
            });
            Stepper(ui, column, "SIZE", Percent(follow.Scale), step =>
            {
                follow.Scale = Tenths(follow.Scale, step, FollowSettings.MinScale,
                    SectionLayout.MaxScale(app.State.Visor.CurveRadius));
                ApplyFollow();
            });
            if (follow.Mode == FollowMode.Lazy)
            {
                string degrees = Mathf.RoundToInt(follow.DeadZoneDegrees).ToString(CultureInfo.InvariantCulture) + "\u00B0";
                Stepper(ui, column, "DEAD ZONE", degrees, step =>
                {
                    follow.DeadZoneDegrees = Mathf.Clamp(follow.DeadZoneDegrees + step * DeadZoneStep, DeadZoneMin, DeadZoneMax);
                    ApplyFollow();
                });
            }
            else if (follow.Mode == FollowMode.Sway)
            {
                int level = SwayLevel(follow.SwayStrength);
                Stepper(ui, column, "SWAY", SwayNames[level], step =>
                {
                    follow.SwayStrength = SwayStrengths[Mathf.Clamp(level + step, 0, SwayStrengths.Length - 1)];
                    ApplyFollow();
                });
            }
            Stepper(ui, column, "BRIGHTNESS", Percent(app.State.Brightness), step =>
            {
                app.State.Brightness = Tenths(app.State.Brightness, step, 0.3f, 1f);
                CommitState();
            });

            BuildToggles(ui, column);

            var doneRow = NewRow(ui, column, TextAnchor.MiddleCenter);
            var done = ui.Button(doneRow, "DONE", onDone, true);
            global::Hud.Ui.Layout(done, width: CycleWidth);
        }

        // ---- Rows ------------------------------------------------------------------------

        RectTransform NewRow(Ui ui, Transform column, TextAnchor align = TextAnchor.MiddleLeft)
        {
            var row = ui.Row(column, 4f, align);
            global::Hud.Ui.Layout(row, height: RowHeight, flexHeight: 0f);
            return row;
        }

        RectTransform LabelledRow(Ui ui, Transform column, string label)
        {
            var row = NewRow(ui, column);
            var text = ui.Label(row, label, TextStyle.Title);
            global::Hud.Ui.Layout(text, width: LabelWidth);
            global::Hud.Ui.Spacer(row);
            return row;
        }

        /// <summary>A button showing the current value; pressing it moves to the next one.</summary>
        void Cycle(Ui ui, Transform column, string label, string value, Action next)
        {
            var button = Press(ui, LabelledRow(ui, column, label), value, next);
            global::Hud.Ui.Layout(button, width: CycleWidth);
        }

        /// <summary>A value with - and + buttons. <paramref name="step"/> receives -1 or 1.</summary>
        void Stepper(Ui ui, Transform column, string label, string value, Action<int> step)
        {
            var row = LabelledRow(ui, column, label);
            global::Hud.Ui.Layout(Press(ui, row, "-", () => step(-1)), width: StepWidth);
            var text = ui.Label(row, value, TextStyle.Body, TextAlignmentOptions.Center);
            global::Hud.Ui.Layout(text, width: ValueWidth);
            global::Hud.Ui.Layout(Press(ui, row, "+", () => step(1)), width: StepWidth);
        }

        /// <summary>A button that cancels any pending confirmation before doing its job.</summary>
        Button Press(Ui ui, Transform row, string label, Action action)
        {
            return ui.Button(row, label, () => { confirm = Confirm.None; action(); });
        }

        void BuildProfileActions(Ui ui, Transform column)
        {
            var row = NewRow(ui, column, TextAnchor.MiddleRight);
            Press(ui, row, "DUPLICATE", Duplicate);
            Press(ui, row, "RENAME", Rename);
            if (app.Profiles.IsShipped(app.Active.Id))
                Dangerous(ui, row, Confirm.Reset, "RESET", () => app.ResetActiveProfile());
            else
                Dangerous(ui, row, Confirm.Delete, "DELETE", Delete);
        }

        void Dangerous(Ui ui, Transform row, Confirm kind, string label, Action action)
        {
            bool armed = confirm == kind;
            ui.Button(row, armed ? "SURE?" : label, () =>
            {
                if (armed)
                {
                    confirm = Confirm.None;
                    action();
                }
                else
                {
                    confirm = kind;
                    Refresh();
                }
            }, armed);
        }

        void BuildToggles(Ui ui, Transform column)
        {
            var row = NewRow(ui, column);
            var state = app.State;
            Toggle(ui, row, state.Use24Hour ? "24H" : "12H", () =>
            {
                state.Use24Hour = !state.Use24Hour;
                CommitState();
            });
            Toggle(ui, row, state.Weather.Unit == TemperatureUnit.Celsius ? "\u00B0C" : "\u00B0F", ToggleUnit);
            Toggle(ui, row, state.SoundEnabled ? "SOUND ON" : "SOUND OFF", () =>
            {
                state.SoundEnabled = !state.SoundEnabled;
                CommitState();
            });
            Toggle(ui, row, state.EffectsEnabled ? "FX ON" : "FX OFF", () =>
            {
                state.EffectsEnabled = !state.EffectsEnabled;
                CommitState();
            });
        }

        void Toggle(Ui ui, Transform row, string value, Action flip)
        {
            global::Hud.Ui.Layout(Press(ui, row, value, flip), width: 0f, flexWidth: 1f);
        }

        // ---- Actions ---------------------------------------------------------------------

        /// <summary>Saves shared content and rebuilds, which also refreshes this panel.</summary>
        void CommitState()
        {
            app.MarkStateDirty();
            app.Rebuild();
        }

        void ApplyFollow()
        {
            app.ApplyFollow();
            Refresh();
        }

        void NextFollowMode()
        {
            var follow = app.Active.Follow;
            switch (follow.Mode)
            {
                case FollowMode.Lazy: follow.Mode = FollowMode.Locked; break;
                case FollowMode.Locked: follow.Mode = FollowMode.RoomPinned; break;
                case FollowMode.RoomPinned: follow.Mode = FollowMode.Sway; break;
                default: follow.Mode = FollowMode.Lazy; break;
            }
            ApplyFollow();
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

        void Duplicate()
        {
            var copy = app.Profiles.Duplicate(app.Active.Id, null);
            if (copy != null) app.SwitchProfile(copy.Id);
        }

        void Rename()
        {
            var keyboard = app.Services.Get<TextEntryService>();
            if (keyboard == null) return;
            // Held now: the wearer can switch profile while the keyboard is open.
            string id = app.Active.Id;
            keyboard.Request(app.Active.Name, text =>
            {
                app.Profiles.Rename(id, text);
                Refresh();
            }, 24);
        }

        void Delete()
        {
            if (app.Profiles.Delete(app.Active.Id)) app.SwitchProfile(app.Profiles.Ids[0]);
        }

        // ---- Formatting ------------------------------------------------------------------

        static float Tenths(float value, int step, float min, float max)
        {
            return Mathf.Clamp(Mathf.Round(value * 10f + step) / 10f, min, max);
        }

        static string Percent(float value)
        {
            return Mathf.RoundToInt(value * 100f).ToString(CultureInfo.InvariantCulture) + "%";
        }

        /// <summary>The named level nearest to a strength, which a profile file can set freely.</summary>
        static int SwayLevel(float strength)
        {
            int nearest = 0;
            for (int i = 1; i < SwayStrengths.Length; i++)
                if (Mathf.Abs(SwayStrengths[i] - strength) < Mathf.Abs(SwayStrengths[nearest] - strength)) nearest = i;
            return nearest;
        }

        static string FollowName(FollowMode mode)
        {
            switch (mode)
            {
                case FollowMode.Locked: return "LOCKED";
                case FollowMode.RoomPinned: return "PINNED";
                case FollowMode.Sway: return "SWAY";
                default: return "LAZY";
            }
        }
    }
}
