using System;
using System.Collections.Generic;
using System.Globalization;
using Hud.Core;
using TMPro;

namespace Hud
{
    /// <summary>
    /// The settings panel's page for the PC: how the link stands, pairing by camera or by typed code,
    /// reconnecting and forgetting. What is typed stays in memory, and the code is never shown back.
    /// </summary>
    public sealed class PairingSettingsPage : ISettingsPage
    {
        const int AddressLength = 40, PortLength = 5, CodeInputLength = 20;

        static readonly string[] RowLabels = { "Address", "Port", "Code" };
        static readonly string[] CycledNames = { "192.168.100.200", "Entered" };

        readonly HudApp app;
        readonly Action refresh;
        readonly LinkService link;
        readonly PairingForm form = new PairingForm();
        bool typing;             // the typed-code rows are showing
        bool attempted;          // a typed attempt whose outcome is still worth telling
        bool forgetArmed;        // pairing again needs the PC, so it takes two presses
        string problem;          // what is wrong with what was typed

        /// <param name="service">The app's link unless a test passes another.</param>
        /// <remarks>
        /// Never unsubscribes: the page and the service both live as long as the app, and a redraw
        /// does nothing while the panel is hidden.
        /// </remarks>
        public PairingSettingsPage(HudApp app, Action refresh, LinkService service = null)
        {
            this.app = app;
            this.refresh = refresh;
            link = service ?? app.Link;
            link.Changed += LinkChanged;
        }

        public string Title { get { return "PC"; } }
        public IEnumerable<string> Labels { get { return RowLabels; } }
        public IEnumerable<string> CycleValues { get { return CycledNames; } }
        public IEnumerable<string> SliderValues { get { return Array.Empty<string>(); } }
        public IEnumerable<string> ButtonNames { get { return Array.Empty<string>(); } }

        /// <summary>Cancels a half-made "Forget PC". What was typed stays.</summary>
        public void Disarm() { forgetArmed = false; }

        public List<Action<SettingsRows>> Rows()
        {
            Settle();
            if (link.PcName == null) forgetArmed = false;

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
                rows.Add(r => r.Share(r.Line(), "Pair with PC", PairByCamera));
                rows.Add(r => r.Share(r.Line(), "Type a code instead", () => SetTyping(true)));
                if (link.PcName != null) rows.Add(PairedActions);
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
            if (link.State == LinkStatus.Offline) rows.Share(line, "Reconnect", Reconnect);

            // Not a SettingsRows button: that would cancel the confirmation it is asking for.
            bool armed = forgetArmed;
            var button = app.Ui.Button(line, armed ? "Sure?" : "Forget PC", () =>
            {
                forgetArmed = !armed;
                if (armed) link.Forget();
                refresh();
            }, armed);
            Ui.Layout(button, width: 0f, flexWidth: 1f);
        }

        // ---- Words -----------------------------------------------------------------------

        string Headline()
        {
            switch (link.State)
            {
                case LinkStatus.Pairing: return "Pairing...";
                case LinkStatus.Connecting: return "Connecting to " + link.PcName;
                case LinkStatus.Connected: return "Connected to " + link.PcName;
                case LinkStatus.Offline: return "Offline";
                default: return "Not paired";
            }
        }

        string Detail()
        {
            if (forgetArmed)
            {
                string kept = "The PC keeps its copy and the headset keeps its data.";
                // Without a link the PC is not told.
                return link.State == LinkStatus.Connected ? kept : kept + " Remove this headset on the PC too.";
            }
            if (problem != null) return problem;
            if (link.State == LinkStatus.Pairing) return link.Status().Message ?? "Looking for the PC...";
            if (attempted && link.Status().Stage == PairStage.Failed && link.Status().Message != null)
                return link.Status().Message;

            switch (link.State)
            {
                case LinkStatus.Connected:
                    string synced = PairingForm.LastSync(link.LastSyncUtcMs, HudTime.Now.UtcMs);
                    return link.UsesFallbackSocket ? synced + " (backup connection)" : synced;
                case LinkStatus.Offline: return link.Reason;
                case LinkStatus.Connecting: return PairingForm.LastSync(link.LastSyncUtcMs, HudTime.Now.UtcMs);
                default: return typing ? "Type what the PC shows." : "Start pairing on the PC first.";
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
            var service = link;
            app.Edit.Exit();
            app.Modes.Set(new PairMode(previous,
                (a, idle) => PairSources.Create(idle, service.Pair, service.Status, service.Abort)));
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
            link.Reconnect();
            app.Alerts.Notify("Trying the PC again.");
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

        /// <summary>Asks the service to pair, if what was typed can be right.</summary>
        public void Connect()
        {
            // A refused entry is left empty, so its own words stay up rather than "enter it".
            string missing = form.Missing;
            if (missing != null) problem = problem ?? missing;
            else
            {
                problem = null;
                attempted = true;
                link.PairWithCode(form.Address, form.Port, form.Code);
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
            if (!attempted || link.Status().Stage != PairStage.Paired) return;
            attempted = false;
            typing = false;
            problem = null;
            form.Clear();
        }
    }
}
