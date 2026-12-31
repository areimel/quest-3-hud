using System;
using System.Collections.Generic;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>What came of asking to set north from the phone's compass.</summary>
    public enum PhoneAlign { Done, Off, NoReading }

    /// <summary>
    /// Holds the paired phone's latest readings and the corrected north, tells the phone which sensors
    /// to run (none when nothing on the HUD shows them), and says when it comes and goes.
    /// </summary>
    public sealed class PhoneSensorService : IHudService, IDisposable
    {
        const long MsPerSecond = 1000;

        readonly HudApp app;
        readonly PhoneMonitor monitor = new PhoneMonitor();
        readonly List<string> widgetIds = new List<string>();
        static readonly string[] Groups = { "location", "heading", "steps", "battery", "signal" };
        readonly bool[] fresh = new bool[Groups.Length];       // as last published, in that order
        PhonePresence presence = new PhonePresence();
        NorthCorrection north;
        IPhoneSource source;
        PhoneLinkState linkState = PhoneLinkState.NotPaired;
        PhoneWants sentWants;       // null until a subscription has been sent to this source
        int sentSession;
        long checkedSecond;
        bool recheck = true, warned;

        /// <param name="source">Disposed with the service.</param>
        public PhoneSensorService(HudApp app, IPhoneSource source)
        {
            this.app = app;
            this.source = source;
            // A north set by hand wins only within the session it was set in.
            north = new NorthCorrection(false);
            app.Rebuilt += OnRebuilt;
        }

        /// <summary>The newest readings. Never null, and another object after every change.</summary>
        public PhoneSnapshot Latest { get { return monitor.Latest; } }

        /// <summary>A phone is paired, whether or not it can be reached.</summary>
        public bool IsPaired { get { return linkState != PhoneLinkState.NotPaired; } }

        /// <summary>False means widgets should say there is no phone.</summary>
        public bool IsPresent { get { return presence.IsPresent; } }

        public NorthSource NorthSource { get { return north.Source(app.State.UsePhoneNorth); } }

        /// <summary>The north to draw headings against.</summary>
        public float NorthYawDegrees
        {
            get { return north.NorthYaw(app.State.NorthYawDegrees, app.State.UsePhoneNorth); }
        }

        /// <summary>Sets north from where the head points and where the phone says that is.</summary>
        public PhoneAlign Align()
        {
            if (!app.State.UsePhoneNorth)
            {
                app.Alerts.Notify("Phone north is off");
                return PhoneAlign.Off;
            }
            var head = Camera.main;
            var heading = Latest.Heading;
            if (heading == null || head == null || !HeadPose.IsTracked()
                || !north.Align(HeadPose.Yaw(head.transform), heading))
            {
                app.Alerts.Notify("No compass reading");
                return PhoneAlign.NoReading;
            }
            app.Alerts.Notify("North set from phone");
            return PhoneAlign.Done;
        }

        /// <summary>Takes where the head points as north, until the next <see cref="Align"/>.</summary>
        public void SetNorthByHand()
        {
            var head = Camera.main;
            if (head == null) return;
            app.State.NorthYawDegrees = HeadPose.Yaw(head.transform);
            north.SetByHand();
            app.MarkStateDirty();
        }

        /// <summary>
        /// Listens to another source from the next tick on, disposing the old one; for tests. The
        /// readings and the phone's north are forgotten.
        /// </summary>
        public void UseSource(IPhoneSource replacement)
        {
            if (!ReferenceEquals(source, replacement)) source?.Dispose();
            source = replacement;
            monitor.Clear();
            presence = new PhonePresence();
            north = new NorthCorrection(false);
            linkState = PhoneLinkState.NotPaired;
            sentWants = null;
            recheck = true;
            warned = false;
        }

        public void Tick(HudTime now)
        {
            if (source == null) return;
            long nowMs = now.UtcMs;
            Receive(nowMs);
            monitor.Tick(nowMs);

            var news = presence.Update(linkState, nowMs);
            if (news == PhoneNews.Connected) app.Alerts.Notify("Phone connected");
            else if (news == PhoneNews.Disconnected) app.Alerts.Notify("Phone disconnected");
            // Does nothing, and makes nothing, when nothing is held.
            if (linkState == PhoneLinkState.NotPaired)
            {
                monitor.Clear();
                north.ForgetPhone();
            }
            ReportFeed();

            UpdateSubscription(nowMs);
        }

        /// <summary>Publishes each group that has arrived or gone stale; its name only.</summary>
        void ReportFeed()
        {
            var latest = Latest;
            Report(0, latest.Location != null);
            Report(1, latest.Heading != null);
            Report(2, latest.Steps != null);
            Report(3, latest.Battery != null);
            Report(4, latest.Signal != null);
        }

        void Report(int group, bool isFresh)
        {
            if (fresh[group] == isFresh) return;
            fresh[group] = isFresh;
            app.Events.Publish(new PhoneFeedChanged(Groups[group], isFresh));
        }

        void Receive(long nowMs)
        {
            try
            {
                linkState = source.State;
                PhoneMessage next;
                while (source.TryReceive(out next))
                {
                    // Ages from when it came in, however long it then waited for the main thread.
                    long receivedMs = next.ReceivedMs > 0 ? Math.Min(next.ReceivedMs, nowMs) : nowMs;
                    if (next.Data != null) Take(next.Data, receivedMs, nowMs);
                    else if (next.Align)
                    {
                        // A reading held too long must not set north.
                        monitor.Tick(nowMs);
                        Align();
                    }
                }
            }
            catch (Exception e) { Warn(e); }
        }

        void Take(PhoneSnapshot message, long receivedMs, long nowMs)
        {
            monitor.Add(message, receivedMs);
            if (message.Location == null || !app.State.UsePhoneNorth) return;
            var head = Camera.main;
            var fix = Latest.Location;
            if (fix != null && head != null && HeadPose.IsTracked())
                north.AddFix(HeadPose.Yaw(head.transform), fix, nowMs);
        }

        /// <summary>Once a second, or after a rebuild, asks for what the HUD now shows.</summary>
        void UpdateSubscription(long nowMs)
        {
            long second = nowMs / MsPerSecond;
            if (!recheck && second == checkedSecond) return;
            if (app.Active == null) return;
            recheck = false;
            checkedSecond = second;
            if (linkState != PhoneLinkState.Connected) return;

            widgetIds.Clear();
            app.AddShownWidgetIds(widgetIds);
            var wants = PhoneWants.For(widgetIds, app.State.UsePhoneLocation, app.State.UsePhoneNorth);

            try
            {
                int session = source.Session;
                bool newSession = sentWants == null || session != sentSession;
                // A new session has no subscription, so there is nothing to take back.
                if (newSession ? wants.Groups.Count == 0 : wants.Same(sentWants)) return;
                if (!source.Subscribe(wants)) return;
                sentSession = session;
                sentWants = wants;
            }
            catch (Exception e) { Warn(e); }
        }

        void Warn(Exception e)
        {
            if (!warned) Debug.LogWarning("[HUD] Phone readings failed: " + e.Message);
            warned = true;
        }

        void OnRebuilt() { recheck = true; }

        public void Dispose()
        {
            app.Rebuilt -= OnRebuilt;
            source?.Dispose();
            source = null;
        }
    }
}
