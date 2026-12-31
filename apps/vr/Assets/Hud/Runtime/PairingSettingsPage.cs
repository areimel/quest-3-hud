using System;
using System.Collections.Generic;
using System.Globalization;
using Hud.Core;
using TMPro;

namespace Hud
{
    /// <summary>
    /// The pairing rows of the settings panel, for the PC or the phone: how the link stands, pairing by
    /// camera or by typed code, reconnecting and forgetting. By itself it is the PC's page; the phone's
    /// (<see cref="PhoneSettingsPage"/>) holds one. What is typed stays in memory, and the code is never
    /// shown back.
    /// </summary>
    public sealed class PairingSettingsPage : ISettingsPage
    {
        const int AddressLength = 40, PortLength = 5, CodeInputLength = 20;

        static readonly string[] RowLabels = { "Address", "Port", "Code" };
        static readonly string[] CycledNames = { "192.168.100.200", "Entered" };

        readonly HudApp app;
        readonly Action refresh;
        readonly LinkPeer peer;
        readonly string other;   // "PC" or "phone"
        readonly PairingForm form;
        bool typing;             // the typed-code rows are showing
        bool attempted;          // a typed attempt whose outcome is still worth telling
        bool forgetArmed;        // pairing again needs the PC, so it takes two presses
        string problem;          // what is wrong with what was typed

        /// <param name="peer">The app's PC unless another peer is passed.</param>
        /// <remarks>
        /// Never unsubscribes: the page and the peer both live as long as the app, and a redraw
        /// does nothing while the panel is hidden.
        /// </remarks>
        public PairingSettingsPage(HudApp app, Action refresh, LinkPeer peer = null)
        {
            this.app = app;
            this.refresh = refresh;
            this.peer = peer ?? app.Link.Pc;
            other = PeerKinds.NameOf(this.peer.Kind);
            form = new PairingForm(this.peer.Kind);
            this.peer.Changed += LinkChanged;
        }

        public string Title { get { return IsPhone ? "Phone" : "PC"; } }
        public IEnumerable<string> Labels { get { return RowLabels; } }
        public IEnumerable<string> CycleValues { get { return CycledNames; } }
        public IEnumerable<string> SliderValues { get { return Array.Empty<string>(); } }
        public IEnumerable<string> ButtonNames { get { return Array.Empty<string>(); } }

        /// <summary>The typed-code rows are showing.</summary>
        public bool IsTyping { get { return typing; } }

        bool IsPhone { get { return peer.Kind == PeerKind.Phone; } }

        /// <summary>Cancels a half-made "Forget". What was typed stays.</summary>
        public void Disarm() { forgetArmed = false; }

        public List<Action<SettingsRows>> Rows()
        {
            Settle();
            if (peer.Name == null) forgetArmed = false;

            var rows = new List<Action<SettingsRows>>
            {
                r => Line(r, Headline(), TextStyle.Body),
                r => Line(r, Detail(), TextStyle.Small)
            };
            if (typing)
            {
                rows.Add(r => r.Cycle("Address", form.Address.Length > 0 ? form.Address : "Not set", EditAddress));
                rows.Add(r => r.Cycle("Port", PortName(), EditPort));
                rows.Add(r => r.Cycle("Code", form.Code.Length > 0 ? "Entered" : "Not set", EditCode));
                rows.Add(r =>
                {
                    var line = r.Line();
                    r.Share(line, "Connect", Connect, true);
                    r.Share(line, "Use the camera", () => SetTyping(false));
                });
            }
            else
            {
                // The phone's page has two rows more, so its two ways in share a line.
                if (IsPhone)
                    rows.Add(r =>
                    {
                        var line = r.Line();
                        r.Share(line, "Pair with phone", PairByCamera);
                        r.Share(line, "Type a code", () => SetTyping(true));
                    });
                else
                {
                    rows.Add(r => r.Share(r.Line(), "Pair with PC", PairByCamera));
                    rows.Add(r => r.Share(r.Line(), "Type a code instead", () => SetTyping(true)));
                }
                if (peer.Name != null) rows.Add(PairedActions);
            }
            return rows;
        }

        // ---- Rows ------------------------------------------------------------------------

        void Line(SettingsRows rows, string message, TextStyle style)
        {
            var label = app.Ui.Label(rows.Line(), message, style, TextAlignmentOptions.Center);
            if (style == TextStyle.Small)
            {
                label.textWrappingMode = TextWrappingModes.Normal;
                label.overflowMode = TextOverflowModes.Overflow;
            }
            Ui.Layout(label, width: 0f, flexWidth: 1f);
        }

        void PairedActions(SettingsRows rows)
        {
            var line = rows.Line();
            if (peer.State == LinkStatus.Offline) rows.Share(line, "Reconnect", Reconnect);

            // Not a SettingsRows button: that would cancel the confirmation it is asking for.
            bool armed = forgetArmed;
            var button = app.Ui.Button(line, armed ? "Sure?" : "Forget " + other, () =>
            {
                forgetArmed = !armed;
                if (armed) peer.Forget();
                refresh();
            }, armed);
            Ui.Layout(button, width: 0f, flexWidth: 1f);
        }

        // ---- Words -----------------------------------------------------------------------

        string Headline()
        {
            switch (peer.State)
            {
                case LinkStatus.Pairing: return "Pairing...";
                case LinkStatus.Connecting: return "Connecting to " + peer.Name;
                case LinkStatus.Connected: return "Connected to " + peer.Name;
                case LinkStatus.Offline: return "Offline";
                default: return "Not paired";
            }
        }

        string Detail()
        {
            if (forgetArmed)
            {
                string kept = "The " + other + " keeps its copy and the headset keeps its data.";
                // Without a link the other side is not told.
                return peer.State == LinkStatus.Connected
                    ? kept : kept + " Remove this headset on the " + other + " too.";
            }
            if (problem != null) return problem;
            if (peer.State == LinkStatus.Pairing) return peer.Status().Message ?? "Looking for the " + other + "...";
            if (attempted && peer.Status().Stage == PairStage.Failed && peer.Status().Message != null)
                return peer.Status().Message;

            switch (peer.State)
            {
                case LinkStatus.Connected:
                    string synced = PairingForm.LastSync(peer.LastSyncUtcMs, HudTime.Now.UtcMs);
                    return peer.UsesFallbackSocket ? synced + " (backup connection)" : synced;
                case LinkStatus.Offline: return peer.Reason;
                case LinkStatus.Connecting: return PairingForm.LastSync(peer.LastSyncUtcMs, HudTime.Now.UtcMs);
                default:
                    if (typing) return "Type what the " + other + " shows.";
                    return IsPhone ? "Turn on sharing in the phone app first." : "Start pairing on the PC first.";
            }
        }

        string PortName()
        {
            int port = form.Port != 0 ? form.Port : LinkProtocol.DefaultPort;
            return port.ToString(CultureInfo.InvariantCulture);
        }

        // ---- Actions ---------------------------------------------------------------------

        void PairByCamera()
        {
            var previous = app.Modes.Current.Id;
            var target = peer;
            app.Edit.Exit();
            app.Modes.Set(new PairMode(previous,
                (a, idle) => PairSources.Create(idle, target.Pair, target.Status, target.Abort), target.Kind));
        }

        void SetTyping(bool on)
        {
            typing = on;
            attempted = false;
            problem = null;
            refresh();
        }

        void Reconnect()
        {
            peer.Reconnect();
            app.Alerts.Notify("Trying the " + other + " again.");
            refresh();
        }

        void EditAddress() { Ask(form.Address, AddressLength, EnterAddress); }

        void EditPort() { Ask(PortName(), PortLength, EnterPort); }

        /// <summary>The keyboard opens empty and is asked to hide what is typed.</summary>
        void EditCode() { Ask("", CodeInputLength, EnterCode, secure: true); }

        /// <summary>What the keyboard hands back; public so that tests can stand in for it.</summary>
        public void EnterAddress(string text) { Entered(form.SetAddress(text)); }

        public void EnterPort(string text) { Entered(form.SetPort(text)); }

        public void EnterCode(string text) { Entered(form.SetCode(text)); }

        void Entered(string wrong)
        {
            problem = wrong;
            attempted = false;
            refresh();
        }

        /// <summary>Asks the link to pair, if what was typed can be right.</summary>
        public void Connect()
        {
            // A refused entry is left empty, so its own words stay up rather than "enter it".
            string missing = form.Missing;
            if (missing != null) problem = problem ?? missing;
            else
            {
                problem = null;
                attempted = true;
                peer.PairWithCode(form.Address, form.Port, form.Code);
            }
            refresh();
        }

        void Ask(string initial, int maxLength, Action<string> done, bool secure = false)
        {
            var keyboard = app.Services.Get<TextEntryService>();
            if (keyboard == null || !keyboard.Request(initial, done, maxLength, secure))
                app.Alerts.Notify("The keyboard is not available.");
        }

        // ---- The link --------------------------------------------------------------------

        void LinkChanged()
        {
            Settle();
            refresh();
        }

        /// <summary>After a typed pairing succeeded, what was typed is dropped.</summary>
        void Settle()
        {
            if (!attempted || peer.Status().Stage != PairStage.Paired) return;
            attempted = false;
            typing = false;
            problem = null;
            form.Clear();
        }
    }
}
