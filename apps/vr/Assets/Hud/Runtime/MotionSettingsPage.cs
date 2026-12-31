using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>The settings panel's page for how the HUD sits and follows, kept with the profile.</summary>
    public sealed class MotionSettingsPage : ISettingsPage
    {
        const float DeadZoneStep = 2f, DeadZoneMin = 6f, DeadZoneMax = 40f;
        const float TenthStep = 0.1f, EaseMin = 0.1f, EaseMax = 2f;
        static readonly float[] SwayStrengths = { 0f, 0.5f, 1f, FollowSettings.MaxSwayStrength };
        static readonly string[] SwayNames = { "Off", "Low", "Medium", "High" };
        static readonly string[] RowLabels = { "Follow", "Sway", "Dead zone", "Ease", "Distance", "Size" };
        static readonly string[] CycledNames = { "Room-pinned", "Medium" };
        static readonly string[] SlidNames = { "100%", "0.0 m" };

        readonly HudApp app;
        readonly Action refresh;

        public MotionSettingsPage(HudApp app, Action refresh)
        {
            this.app = app;
            this.refresh = refresh;
        }

        public string Title { get { return "Motion"; } }
        public IEnumerable<string> Labels { get { return RowLabels; } }
        public IEnumerable<string> CycleValues { get { return CycledNames; } }
        public IEnumerable<string> SliderValues { get { return SlidNames; } }
        public IEnumerable<string> ButtonNames { get { return Array.Empty<string>(); } }

        /// <summary>Nothing here takes two presses.</summary>
        public void Disarm() { }

        public List<Action<SettingsRows>> Rows()
        {
            var follow = app.Active.Follow;
            var list = new List<Action<SettingsRows>>
            {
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
                list.Add(rows => rows.Slider("Dead zone", follow.DeadZoneDegrees, DeadZoneMin, DeadZoneMax, DeadZoneStep,
                    degrees => Mathf.RoundToInt(degrees) + "\u00B0", degrees =>
                    {
                        follow.DeadZoneDegrees = degrees;
                        ApplyFollow();
                    }));
                list.Add(rows => rows.Slider("Ease", follow.EaseSeconds, EaseMin, EaseMax, TenthStep,
                    seconds => SettingsRows.Number(seconds, "0.0") + " s", seconds =>
                    {
                        follow.EaseSeconds = SettingsRows.Tenths(seconds, 0, EaseMin, EaseMax);
                        ApplyFollow();
                    }));
            }

            list.Add(rows => rows.Slider("Distance", follow.Distance, FollowSettings.MinDistance, FollowSettings.MaxDistance,
                TenthStep, metres => SettingsRows.Number(metres, "0.0") + " m", metres =>
                {
                    follow.Distance = SettingsRows.Tenths(metres, 0, FollowSettings.MinDistance, FollowSettings.MaxDistance);
                    ApplyFollow();
                }));
            list.Add(Size);
            return list;
        }

        // ---- Rows ------------------------------------------------------------------------

        void Size(SettingsRows rows)
        {
            var follow = app.Active.Follow;
            // A tighter curve lowers the cap, so show and step from the size actually drawn.
            float max = SectionLayout.MaxScale(app.State.Visor.CurveRadius);
            rows.Slider("Size", Mathf.Min(follow.Scale, max), FollowSettings.MinScale, max, TenthStep,
                SettingsRows.Percent, size =>
                {
                    // The cap is rarely a whole tenth, and rounding would fall short of it.
                    follow.Scale = size >= max ? max : SettingsRows.Tenths(size, 0, FollowSettings.MinScale, max);
                    ApplyFollow();
                });
        }

        // ---- Actions ---------------------------------------------------------------------

        void ApplyFollow()
        {
            app.ApplyFollow();
            refresh();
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

        // ---- Formatting ------------------------------------------------------------------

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
