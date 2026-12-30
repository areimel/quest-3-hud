using System;
using Hud.Core;

namespace Hud
{
    /// <summary>
    /// Points the Scan describer at the paired PC and away again (protocol 3.4 and 3.5). The describer's
    /// key is bound to the address set when it is stored, so the order of steps matters.
    /// </summary>
    public sealed class LinkScanServer
    {
        readonly HudApp app;
        readonly DescriberService describer;

        public LinkScanServer(HudApp app, DescriberService describer)
        {
            this.app = app;
            this.describer = describer;
        }

        static string UrlOf(string address, int port) { return "http://" + address + ":" + port; }

        /// <summary>True while the describer still goes to one of this PC's addresses.</summary>
        public bool IsAt(PairingRecord pc)
        {
            string origin = DescriberApi.Origin(app.State.Scan.ServerUrl);
            if (origin == null) return false;
            foreach (string address in pc.Addresses)
                if (string.Equals(origin, DescriberApi.Origin(UrlOf(address, pc.Port)), StringComparison.Ordinal)) return true;
            return false;
        }

        /// <param name="switchOn">
        /// On pairing. Afterwards the wearer may have switched the describer off, which following the PC to
        /// another address must not undo.
        /// </param>
        public void Point(string address, int port, byte[] deviceSecret, bool switchOn)
        {
            ScanSettings settings = app.State.Scan;
            settings.ServerUrl = UrlOf(address, port);
            settings.Model = ScanSettings.DefaultModel;
            if (!describer.SetApiKey(LinkProof.DescriberKey(deviceSecret)))
                UnityEngine.Debug.LogWarning("[HUD] The PC's scan server key could not be saved.");
            else if (switchOn) settings.ServerEnabled = true;
            app.MarkStateDirty();
        }

        /// <summary>After a reconnect: the link may be using another of the PC's addresses now.</summary>
        public void Follow(string address, int port, byte[] deviceSecret)
        {
            if (string.Equals(DescriberApi.Origin(app.State.Scan.ServerUrl), DescriberApi.Origin(UrlOf(address, port)),
                StringComparison.Ordinal) && describer.HasApiKey) return;
            Point(address, port, deviceSecret, false);
        }

        /// <summary>Does nothing if the wearer has set another server since.</summary>
        public void Clear(PairingRecord pc)
        {
            if (!IsAt(pc)) return;
            describer.SetApiKey("");
            app.State.Scan.ServerEnabled = false;
            app.MarkStateDirty();
        }
    }
}
