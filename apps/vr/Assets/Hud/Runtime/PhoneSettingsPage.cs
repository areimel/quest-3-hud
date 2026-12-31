using System;
using System.Collections.Generic;
using System.Linq;

namespace Hud
{
    /// <summary>
    /// The settings panel's page for the phone: the pairing rows, and whether the phone's location and
    /// compass are used. The two switches show whether or not a phone is paired; the service and the
    /// widgets notice a flip by themselves.
    /// </summary>
    public sealed class PhoneSettingsPage : ISettingsPage
    {
        static readonly string[] ToggleLabels = { "Phone location", "Phone north" };

        readonly HudApp app;
        readonly Action refresh;

        /// <param name="peer">The app's phone unless another peer is passed.</param>
        public PhoneSettingsPage(HudApp app, Action refresh, LinkPeer peer = null)
        {
            this.app = app;
            this.refresh = refresh;
            Pairing = new PairingSettingsPage(app, refresh, peer ?? app.Link.Phone);
        }

        /// <summary>The pairing rows, with what a test types into them.</summary>
        public PairingSettingsPage Pairing { get; }

        public string Title { get { return "Phone"; } }
        public IEnumerable<string> Labels { get { return Pairing.Labels.Concat(ToggleLabels); } }
        public IEnumerable<string> CycleValues { get { return Pairing.CycleValues; } }
        public IEnumerable<string> SliderValues { get { return Pairing.SliderValues; } }
        public IEnumerable<string> ButtonNames { get { return Pairing.ButtonNames; } }

        public void Disarm() { Pairing.Disarm(); }

        public List<Action<SettingsRows>> Rows()
        {
            var rows = Pairing.Rows();
            // The typed-code rows fill the page.
            if (Pairing.IsTyping) return rows;

            var state = app.State;
            rows.Add(r => r.Toggle(ToggleLabels[0], state.UsePhoneLocation, () =>
            {
                state.UsePhoneLocation = !state.UsePhoneLocation;
                Commit();
            }));
            rows.Add(r => r.Toggle(ToggleLabels[1], state.UsePhoneNorth, () =>
            {
                state.UsePhoneNorth = !state.UsePhoneNorth;
                Commit();
            }));
            return rows;
        }

        void Commit()
        {
            app.MarkStateDirty();
            refresh();
        }
    }
}
