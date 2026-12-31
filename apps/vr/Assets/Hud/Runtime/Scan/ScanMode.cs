using System;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// Aim at an object and hold the trigger to scan it. This only wires the sources, the lock, the
    /// scan timer and the two views together.
    /// </summary>
    public sealed class ScanMode : IVisorMode
    {
        const long ScanMs = 1500;

        readonly Func<HudApp, ScanSources> createSources;

        HudApp app;
        ScanSources sources;
        ScanOverlay overlay;
        ScanReadout readout;
        DetectorSpeedReadout speed;
        ScanReporter reporter;
        TargetLock targets;
        ScanSession session;
        Texture2D crop;          // picture of the scanned object, owned here
        bool suspended = true;
        bool catalogOpen;
        bool saved;
        bool triggerDown;
        bool ignorePress;        // the current press began on the HUD, so it belongs to a button
        bool boxesCurrent;       // the detector's boxes are newer than the last interruption
        int lastResultId;
        int lastLockId;

        public ScanMode() : this(ScanSources.Create) { }

        /// <param name="createSources">Called on each <see cref="Enter"/>; tests pass fakes.</param>
        public ScanMode(Func<HudApp, ScanSources> createSources)
        {
            this.createSources = createSources;
        }

        public string Id { get { return VisorModeIds.Scan; } }

        public string Name { get { return "Scan"; } }

        public ScanPhase Phase { get { return session != null ? session.Phase : ScanPhase.Searching; } }

        /// <summary>Null when no readout is up.</summary>
        public ScanResult Result { get; private set; }

        public void Enter(HudApp app)
        {
            this.app = app;
            DestroyCrop();
            Result = null;
            suspended = true;
            catalogOpen = saved = triggerDown = ignorePress = boxesCurrent = false;
            lastResultId = lastLockId = 0;
            sources = createSources(app);
            overlay = new ScanOverlay(app);
            readout = new ScanReadout(app, Save, OpenCatalog, Dismiss);
            speed = new DetectorSpeedReadout(app);
            speed.Attach(app.Input);
            reporter = new ScanReporter(app);
            targets = new TargetLock();
            session = new ScanSession(ScanMs);
        }

        public void Exit()
        {
            // Said before the parts go, so the log never shows a lock or a scan left open.
            if (reporter != null && targets != null)
            {
                reporter.Clear(targets);
                reporter.Phase(ScanPhase.Searching, targets.LockId);
            }
            if (speed != null) speed.Detach();
            HideAll();
            DestroyCrop();
            if (sources != null)
            {
                if (sources.Feed != null)
                {
                    sources.Feed.Stop();
                    sources.Feed.Dispose();
                }
                if (sources.Detector != null) sources.Detector.Dispose();
            }
            app = null;
            sources = null;
            overlay = null;
            readout = null;
            speed = null;
            reporter = null;
            targets = null;
            session = null;
            Result = null;
            suspended = true;
        }

        public void SetSuspended(bool suspended)
        {
            this.suspended = suspended;
            ICameraFeed feed = sources != null ? sources.Feed : null;
            if (!suspended)
            {
                if (speed != null) speed.Resume();
                if (feed != null) feed.Start();
                return;
            }

            if (feed != null) feed.Stop();
            boxesCurrent = false;
            HideAll();
            if (targets != null && reporter != null) reporter.Clear(targets);
            else if (targets != null) targets.Clear();
            // A finished scan is kept, so its readout comes back on resume.
            if (session != null && Result == null) session.Dismiss();
        }

        public void Redraw()
        {
            if (app == null || suspended) return;
            if (catalogOpen) sources.Catalog.Redraw();
            else if (Result != null) ShowReadout();
            else overlay.Draw();
            speed.Draw();
        }

        public void Tick(HudTime now)
        {
            if (app == null || suspended) return;
            Scan(now);
            // Afterwards, so that a detection finished this frame is counted in it.
            IObjectDetector detector = sources != null ? sources.Detector : null;
            speed.Tick(now, detector != null ? detector.ResultId : 0);
        }

        void Scan(HudTime now)
        {
            // Read every frame, so that the start of each press is seen.
            bool held = TriggerHeld();
            if (catalogOpen) return;
            if (Result != null)
            {
                readout.Tick();
                return;
            }

            ICameraFeed feed = sources != null ? sources.Feed : null;
            IObjectDetector detector = sources != null ? sources.Detector : null;
            if (feed == null || detector == null)
            {
                overlay.ShowMessage("The camera is not available.");
                return;
            }

            feed.Tick(now);
            reporter.Problems(feed, detector);
            string problem = feed.Problem ?? detector.Problem;
            if (problem == null && !feed.IsReady) problem = "Starting the camera";
            if (problem != null)
            {
                overlay.ShowMessage(problem);
                reporter.Clear(targets);
                boxesCurrent = false;
                session.Tick(false, false, now.UtcMs);
                reporter.Phase(session.Phase, targets.LockId);
                return;
            }

            detector.Tick(feed.Frame);
            if (detector.ResultId != lastResultId)
            {
                lastResultId = detector.ResultId;
                boxesCurrent = true;
                float x, y;
                ToolPlane.Aim(feed.View, out x, out y);
                targets.Update(detector.Detections, x, y, now.UtcMs);
                reporter.Result(detector, now.UtcMs);
                reporter.Lock(targets, detector);
            }

            // A lock that jumps to another object counts as lost for one tick, which resets the scan.
            bool hasTarget = targets.HasTarget && targets.LockId == lastLockId;
            lastLockId = targets.LockId;

            session.Tick(hasTarget, held, now.UtcMs);
            reporter.Phase(session.Phase, targets.LockId);
            if (session.Phase == ScanPhase.Complete)
            {
                Finish();
                return;
            }

            string label = targets.HasTarget ? detector.Label(targets.Target.ClassId) : "";
            // Until a new result, the detector still holds boxes of what was in view before.
            var detections = boxesCurrent ? detector.Detections : null;
            overlay.Show(session.Phase, session.Progress, targets, label, detections, feed.View);
        }

        /// <summary>Adds the scan on show to the catalog, once.</summary>
        public void Save()
        {
            if (Result == null || saved || sources.Save == null) return;
            bool ok = sources.Save(Result, crop);
            app.Events.Publish(new ScanSaved(ok));
            if (!ok)
            {
                app.Alerts.Notify("Could not save this scan.");
                return;
            }
            saved = true;
            if (!suspended && !catalogOpen) ShowReadout();
        }

        public void OpenCatalog()
        {
            if (app == null || suspended || catalogOpen || sources == null || sources.Catalog == null) return;
            catalogOpen = true;
            overlay.Hide();
            readout.Hide();
            sources.Catalog.Show(CloseCatalog);
        }

        /// <summary>Puts the readout away and goes back to looking for objects.</summary>
        public void Dismiss()
        {
            if (app == null) return;
            readout.Hide();
            DestroyCrop();
            Result = null;
            saved = false;
            boxesCurrent = false;
            reporter.Clear(targets);
            session.Dismiss();
            if (!suspended && !catalogOpen) overlay.Draw();
        }

        void CloseCatalog()
        {
            if (!catalogOpen) return;
            catalogOpen = false;
            Redraw();
        }

        bool TriggerHeld()
        {
            bool down = sources != null && sources.TriggerHeld != null && sources.TriggerHeld();
            if (down && !triggerDown) ignorePress = Time.frameCount - VisorRaycaster.LastHitFrame <= 1;
            triggerDown = down;
            return down && !ignorePress;
        }

        void Finish()
        {
            Detection target = targets.Target;
            var result = new ScanResult
            {
                Label = sources.Detector.Label(target.ClassId),
                Confidence = target.Confidence,
                DistanceMetres = sources.Distance != null ? sources.Distance(target) : 0f
            };
            reporter.Completed(result);
            DestroyCrop();
            crop = sources.Feed.Crop(target);
            saved = false;
            overlay.Hide();
            // Result is set afterwards, so a callback made during this call does not draw the readout twice.
            if (sources.Describe != null && crop != null) sources.Describe(result, crop, () => Refresh(result));
            Result = result;
            ShowReadout();
        }

        /// <summary>A description has arrived; it may be for a scan that has since been put away.</summary>
        void Refresh(ScanResult result)
        {
            if (result == Result && !catalogOpen && !suspended) ShowReadout();
        }

        void ShowReadout()
        {
            readout.Show(Result, saved, sources.Save != null, sources.Catalog != null);
        }

        /// <summary>Safe at any point, including after an <see cref="Enter"/> that failed part way.</summary>
        void HideAll()
        {
            catalogOpen = false;
            if (overlay != null) overlay.Hide();
            if (readout != null) readout.Hide();
            if (speed != null) speed.Hide();
            if (sources != null && sources.Catalog != null) sources.Catalog.Hide();
        }

        void DestroyCrop()
        {
            if (crop != null) UnityEngine.Object.Destroy(crop);
            crop = null;
        }
    }
}
