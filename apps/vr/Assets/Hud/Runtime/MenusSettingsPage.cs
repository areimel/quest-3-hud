using System;
using System.Collections.Generic;
using Hud.Core;

namespace Hud
{
    /// <summary>The settings panel's page for which menu each thumbstick opens.</summary>
    public sealed class MenusSettingsPage : ISettingsPage
    {
        static readonly string[] RowLabels = { "Left stick", "Right stick" };
        /// <summary>In the order of <see cref="StickMenu"/>.</summary>
        static readonly string[] Values = { "Off", "Modes", "Profiles" };

        readonly HudApp app;
        readonly Action refresh;

        public MenusSettingsPage(HudApp app, Action refresh)
        {
            this.app = app;
            this.refresh = refresh;
        }

        public string Title { get { return "Menus"; } }
        public IEnumerable<string> Labels { get { return RowLabels; } }
        public IEnumerable<string> CycleValues { get { return Values; } }
        public IEnumerable<string> SliderValues { get { return Array.Empty<string>(); } }
        public IEnumerable<string> ButtonNames { get { return Array.Empty<string>(); } }

        /// <summary>Nothing here takes two presses.</summary>
        public void Disarm() { }

        public List<Action<SettingsRows>> Rows()
        {
            var menus = app.State.Menus;
            return new List<Action<SettingsRows>>
            {
                rows => rows.Cycle(RowLabels[0], Values[(int)menus.Left], () =>
                {
                    menus.Left = Next(menus.Left);
                    Commit();
                }),
                rows => rows.Cycle(RowLabels[1], Values[(int)menus.Right], () =>
                {
                    menus.Right = Next(menus.Right);
                    Commit();
                })
            };
        }

        static StickMenu Next(StickMenu menu)
        {
            return (StickMenu)(((int)menu + 1) % Values.Length);
        }

        void Commit()
        {
            app.MarkStateDirty();
            refresh();
        }
    }
}
