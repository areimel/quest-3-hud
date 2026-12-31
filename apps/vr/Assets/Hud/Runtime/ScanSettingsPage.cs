using System;
using System.Collections.Generic;
using Hud.Core;
using TMPro;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The settings panel's page for the optional description server: whether to use it, where it
    /// is, which model to ask for and the API key. The key is only ever shown masked.
    /// </summary>
    public sealed class ScanSettingsPage : ISettingsPage
    {
        const int AddressLength = 200, ModelLength = 120, KeyLength = 300;

        static readonly string[] RowLabels = { "Server", "Address", "Model", "API key" };
        static readonly string[] CycledNames = { "192.168.100.200:8888" };    // room for a local address

        readonly HudApp app;
        readonly Action refresh;
        bool forgetArmed;        // a forgotten key has to be typed again, so it takes two presses

        public ScanSettingsPage(HudApp app, Action refresh)
        {
            this.app = app;
            this.refresh = refresh;
        }

        public string Title { get { return "Scan"; } }
        public IEnumerable<string> Labels { get { return RowLabels; } }
        public IEnumerable<string> CycleValues { get { return CycledNames; } }
        public IEnumerable<string> SliderValues { get { return Array.Empty<string>(); } }
        public IEnumerable<string> ButtonNames { get { return Array.Empty<string>(); } }

        DescriberService Describer { get { return app.Services.Get<DescriberService>(); } }

        /// <summary>Cancels a half-made "Forget key".</summary>
        public void Disarm() { forgetArmed = false; }

        public List<Action<SettingsRows>> Rows()
        {
            var settings = app.State.Scan;
            var describer = Describer;
            return new List<Action<SettingsRows>>
            {
                rows => rows.Toggle("Server", settings.ServerEnabled, () =>
                {
                    settings.ServerEnabled = !settings.ServerEnabled;
                    Commit();
                }),
                rows => rows.Cycle("Address", AddressName(settings.ServerUrl), EditAddress),
                rows => rows.Cycle("Model", settings.Model, EditModel),
                rows => rows.Cycle("API key", KeyName(describer), EditKey),
                KeyActions,
                TestResult
            };
        }

        // ---- Rows ------------------------------------------------------------------------

        void KeyActions(SettingsRows rows)
        {
            var line = rows.Line();
            rows.Share(line, "Test server", () => Describer.TestConnection(refresh), Describer.IsTesting);
            if (Describer.HasStoredKey) ForgetButton(line);
        }

        // Not a SettingsRows button: that would cancel the confirmation it is asking for.
        void ForgetButton(Transform line)
        {
            bool armed = forgetArmed;
            var button = app.Ui.Button(line, armed ? "Sure?" : "Forget key", () =>
            {
                forgetArmed = !armed;
                if (armed) SaveKey("");
                else refresh();
            }, armed);
            Ui.Layout(button, width: 0f, flexWidth: 1f);
        }

        void TestResult(SettingsRows rows)
        {
            var describer = Describer;
            string message = describer.IsTesting ? "Testing..." : describer.TestMessage ?? "";
            var label = app.Ui.Label(rows.Line(), message, TextStyle.Small, TextAlignmentOptions.Center);
            label.textWrappingMode = TextWrappingModes.Normal;
            Ui.Layout(label, width: 0f, flexWidth: 1f);
        }

        // ---- Actions ---------------------------------------------------------------------

        void EditAddress()
        {
            Ask(app.State.Scan.ServerUrl, AddressLength, text =>
            {
                var address = (text ?? "").Trim();
                string problem = address.Length > 0 ? DescriberApi.AddressProblem(address) : null;
                if (problem != null)
                {
                    app.Alerts.Notify(problem);
                    return;
                }
                if (address.Length > 0 && !DescriberApi.IsEncrypted(address))
                    app.Alerts.Notify("Saved. This address is not encrypted.");
                app.State.Scan.ServerUrl = address;
                Describer.ClearTest();
                Commit();
            });
        }

        void EditModel()
        {
            Ask(app.State.Scan.Model, ModelLength, text =>
            {
                app.State.Scan.Model = text;
                app.State.Scan.Normalise();     // an empty name becomes the default
                Describer.ClearTest();
                Commit();
            });
        }

        /// <summary>The keyboard opens empty and is asked to hide what is typed.</summary>
        void EditKey()
        {
            // A key is kept for one server and sent only there, so the address comes first.
            if (DescriberApi.Origin(app.State.Scan.ServerUrl) == null)
            {
                app.Alerts.Notify("Enter the server's address first.");
                return;
            }
            Ask("", KeyLength, text =>
            {
                if (ApiKeyText.Clean(text).Length > 0) SaveKey(text);
            }, secure: true);
        }

        void SaveKey(string typed)
        {
            if (!Describer.SetApiKey(typed)) app.Alerts.Notify("Could not save the key.");
            refresh();
        }

        void Ask(string initial, int maxLength, Action<string> done, bool secure = false)
        {
            var keyboard = app.Services.Get<TextEntryService>();
            if (keyboard == null || !keyboard.Request(initial, done, maxLength, secure))
                app.Alerts.Notify("The keyboard is not available.");
        }

        /// <summary>Saves shared content and redraws the panel. The HUD itself does not change.</summary>
        void Commit()
        {
            app.MarkStateDirty();
            refresh();
        }

        // ---- Formatting ------------------------------------------------------------------

        static string KeyName(DescriberService describer)
        {
            if (describer.HasApiKey) return describer.MaskedApiKey;
            return describer.HasStoredKey ? "Set for another server" : "Not set";
        }

        static string AddressName(string url)
        {
            if (string.IsNullOrEmpty(url)) return "Not set";
            const string scheme = "http://";
            return url.StartsWith(scheme, StringComparison.OrdinalIgnoreCase) ? url.Substring(scheme.Length) : url;
        }
    }
}
