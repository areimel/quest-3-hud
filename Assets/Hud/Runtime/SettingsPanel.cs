using System;
using System.Collections.Generic;
using System.Globalization;
using Hud.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Hud
{
    /// <summary>
    /// The settings shown in the middle of the view during edit mode (PRD section 6.6): profile,
    /// theme, follow behaviour, the visor's look, the shared preferences and the scan server, on three
    /// pages. Every change applies and saves at once.
    /// </summary>
    public sealed class SettingsPanel
    {
        const float Depth = 0.92f;
        const int SortingOrder = 20;
        const float MaxWidth = 360f;
        const int PageCount = 3;

        const float DeadZoneStep = 2f, DeadZoneMin = 6f, DeadZoneMax = 40f;
        const float EaseMin = 0.1f, EaseMax = 2f;
        const float CurveStepsPerUnit = 20f;     // steps of 0.05
        const float GentleRadius = 0.9f, MediumRadius = 0.75f;
        static readonly float[] SwayStrengths = { 0f, 0.5f, 1f, FollowSettings.MaxSwayStrength };
        static readonly string[] SwayNames = { "Off", "Low", "Medium", "High" };
        static readonly string[] Labels =
        {
            "Profile", "Theme", "Follow", "Sway", "Dead zone", "Ease", "Distance", "Size",
            "Curve", "Brightness", "Bright room", "Effects", "Sound", "Clock", "Temperature",
            "Server", "Address", "Model", "API key"
        };
        static readonly string[] ActionNames = { "Duplicate", "Rename", "Reset", "Delete", "Sure?" };
        /// <summary>The widest each stepper's value can get.</summary>
        static readonly string[] SteppedNames = { "Gentle 0.00", "Medium 0.00", "Tight 0.00", "100%", "0.0 m" };

        enum Confirm { None, Reset, Delete }

        readonly HudApp app;
        readonly Action onDone;
        readonly ScanSettingsPage scan;
        RectTransform canvas;
        Confirm confirm;         // reset and delete lose work, so they take two presses
        Profile shownProfile;
        int page;                // kept across rebuilds, so the wearer does not lose their place

        public SettingsPanel(HudApp app, Action onDone)
        {
            this.app = app;
            this.onDone = onDone;
            scan = new ScanSettingsPage(app, Refresh);
        }

        public void Show()
        {
            if (canvas == null)
            {
                var centre = SectionLayout.Get(SectionId.Centre).Rect;
                canvas = app.Rig.AddCanvas("Settings", new FlatRect(centre.X, centre.Y, MaxWidth, centre.Height),
                    Depth, SortingOrder);
            }
            canvas.gameObject.SetActive(true);
            confirm = Confirm.None;
            scan.Disarm();
            Refresh();
        }

        public void Hide()
        {
            if (canvas == null) return;
            page = 0;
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
            float labelWidth, controlWidth;
            float width = SettingsRows.Measure(ui, canvas, MaxWidth, Labels, ValueNames(),
                SteppedNames, ActionNames, out labelWidth, out controlWidth);

            // Every page is as tall as the longest, so that More and Back stay under the ray. The
            // top edge stays put when the follow mode adds or removes a row.
            var pages = new[] { FirstPage(), SecondPage(), scan.Rows() };
            int rowCount = Mathf.Max(pages[0].Count, pages[1].Count, pages[2].Count) + 1;       // and the footer
            float pitch = SettingsRows.Height(ui);
            float height = rowCount * pitch + 2f * Ui.Padding;
            float top = ((pages[1].Count + 1) * pitch + 2f * Ui.Padding) / 2f;
            canvas.sizeDelta = new Vector2(width, height + pitch);

            var column = SettingsRows.Plate(ui, canvas, new Vector2(width, height), top, pitch);
            var rows = new SettingsRows(ui, column, labelWidth, controlWidth, () =>
            {
                confirm = Confirm.None;
                scan.Disarm();
            });
            foreach (var row in pages[page]) row(rows);
            Ui.Spacer(column);

            var footer = rows.Line();
            rows.Share(footer, page < PageCount - 1 ? "More" : "Back", () =>
            {
                page = (page + 1) % PageCount;
                Refresh();
            });
            rows.Share(footer, "Done", onDone, true);
        }

        /// <summary>Every value a cycle button may have to show, so that none is cut short.</summary>
        List<string> ValueNames()
        {
            var names = new List<string> { "Room-pinned", "24-hour", "Medium", "192.168.100.200:8888" };
            foreach (var id in app.Profiles.Ids) names.Add(app.Profiles.Get(id).Name);
            foreach (var id in app.Themes.Ids) names.Add(app.Themes.Get(id).Name);
            return names;
        }

        // ---- Pages -----------------------------------------------------------------------

        /// <summary>The profile and how the HUD sits and follows.</summary>
        List<Action<SettingsRows>> FirstPage()
        {
            var follow = app.Active.Follow;
            var list = new List<Action<SettingsRows>>
            {
                rows => rows.Cycle("Profile", app.Active.Name,
                    () => app.SwitchProfile(app.Profiles.Next(app.Active.Id))),
                ProfileActions,
                rows => rows.Cycle("Theme", app.Themes.Get(app.Active.ThemeId).Name,
                    () => app.SetTheme(app.Themes.Next(app.Active.ThemeId))),
                rows => rows.Cycle("Follow", FollowName(follow.Mode), NextFollowMode)
            };

            if (follow.Mode == FollowMode.Sway)
            {
                int level = SwayLevel(follow.SwayStrength);
                list.Add(rows => rows.Cycle("Sway", SwayNames[level], () =>
                {
                    follow.SwayStrength = SwayStrengths[(level + 1) % SwayStrengths.Length];
                    ApplyFollow();
                }));
            }
            else if (follow.Mode == FollowMode.Lazy)
            {
                string degrees = Mathf.RoundToInt(follow.DeadZoneDegrees).ToString(CultureInfo.InvariantCulture) + "\u00B0";
                list.Add(rows => rows.Stepper("Dead zone", degrees, step =>
                {
                    follow.DeadZoneDegrees = Mathf.Clamp(follow.DeadZoneDegrees + step * DeadZoneStep, DeadZoneMin, DeadZoneMax);
                    ApplyFollow();
                }));
                list.Add(rows => rows.Stepper("Ease", SettingsRows.Number(follow.EaseSeconds, "0.0") + " s", step =>
                {
                    follow.EaseSeconds = SettingsRows.Tenths(follow.EaseSeconds, step, EaseMin, EaseMax);
                    ApplyFollow();
                }));
            }

            list.Add(rows => rows.Stepper("Distance", SettingsRows.Number(follow.Distance, "0.0") + " m", step =>
            {
                follow.Distance = SettingsRows.Tenths(follow.Distance, step, FollowSettings.MinDistance, FollowSettings.MaxDistance);
                ApplyFollow();
            }));
            list.Add(rows =>
            {
                // A tighter curve lowers the cap, so show and step from the size actually drawn.
                float max = SectionLayout.MaxScale(app.State.Visor.CurveRadius);
                float size = Mathf.Min(follow.Scale, max);
                rows.Stepper("Size", SettingsRows.Percent(size), step =>
                {
                    follow.Scale = SettingsRows.Tenths(size, step, FollowSettings.MinScale, max);
                    ApplyFollow();
                });
            });
            return list;
        }

        /// <summary>The look and the shared preferences.</summary>
        List<Action<SettingsRows>> SecondPage()
        {
            var state = app.State;
            float radius = state.Visor.CurveRadius;
            bool celsius = state.Weather.Unit == TemperatureUnit.Celsius;
            return new List<Action<SettingsRows>>
            {
                rows => rows.Stepper("Curve", CurveName(radius) + " " + SettingsRows.Number(radius, "0.00"), StepCurve),
                rows => rows.Stepper("Brightness", SettingsRows.Percent(state.Brightness), step =>
                {
                    state.Brightness = SettingsRows.Tenths(state.Brightness, step, 0.3f, 1f);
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

        void ProfileActions(SettingsRows rows)
        {
            var row = rows.Line();
            rows.Share(row, "Duplicate", Duplicate);
            rows.Share(row, "Rename", Rename);
            if (app.Profiles.IsShipped(app.Active.Id))
                Dangerous(row, Confirm.Reset, "Reset", () => app.ResetActiveProfile());
            else
                Dangerous(row, Confirm.Delete, "Delete", Delete);
        }

        // Not a SettingsRows button: that would cancel the confirmation it is asking for.
        void Dangerous(Transform row, Confirm kind, string label, Action action)
        {
            bool armed = confirm == kind;
            var button = app.Ui.Button(row, armed ? "Sure?" : label, () =>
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
            Ui.Layout(button, width: 0f, flexWidth: 1f);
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

        /// <summary>Plus curves more, which is a smaller radius. The rig redraws without a rebuild.</summary>
        void StepCurve(int step)
        {
            var visor = app.State.Visor;
            visor.CurveRadius = Mathf.Round(visor.CurveRadius * CurveStepsPerUnit - step) / CurveStepsPerUnit;
            visor.Clamp();
            app.Rig.CurveRadius = visor.CurveRadius;
            app.MarkStateDirty();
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

        static string CurveName(float radius)
        {
            if (radius >= GentleRadius - 0.001f) return "Gentle";
            return radius >= MediumRadius - 0.001f ? "Medium" : "Tight";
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
                case FollowMode.Locked: return "Locked";
                case FollowMode.RoomPinned: return "Room-pinned";
                case FollowMode.Sway: return "Sway";
                default: return "Lazy";
            }
        }
    }
}
