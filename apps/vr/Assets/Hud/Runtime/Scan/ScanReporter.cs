using Hud.Core;

namespace Hud
{
    /// <summary>
    /// Tells the bus and the log what the Scan mode sees and does. It only reads the lock, the scan and
    /// the detector. Made afresh on each entry into the mode.
    /// </summary>
    public sealed class ScanReporter
    {
        static readonly string[] PhaseNames = { "searching", "locked", "scanning", "complete" };

        readonly HudApp app;
        ScanPhase phase;
        string label = "";          // of the latest held target, for when it is lost
        float confidence;
        long resultMs;
        bool cameraTold, detectorTold;

        public ScanReporter(HudApp app)
        {
            this.app = app;
        }

        /// <summary>Call once after each <see cref="TargetLock.Update"/>.</summary>
        public void Lock(TargetLock targets, IObjectDetector detector)
        {
            LockStep step = targets.Last;
            if (targets.HasTarget)
            {
                label = detector.Label(targets.Target.ClassId);
                confidence = targets.Target.Confidence;
            }
            if (step.Change == LockChange.Acquired || step.Change == LockChange.Switched
                || step.Change == LockChange.Lost)
                app.Events.Publish(new ScanLockChanged(step, targets.LockId, label, confidence));
            // Once a result while the lock holds: for the file only, and only in detail.
            else if (targets.HasTarget && HudLog.Detailed)
                HudLog.Event(new ScanLockChanged(step, targets.LockId, label, confidence), detailed: true);
        }

        /// <summary>Drops the lock, and says so when there was one to drop.</summary>
        public void Clear(TargetLock targets)
        {
            targets.Clear();
            if (targets.Last.Change == LockChange.Lost)
                app.Events.Publish(new ScanLockChanged(targets.Last, targets.LockId, label, confidence));
        }

        public void Phase(ScanPhase now, int lockId)
        {
            if (now == phase) return;
            app.Events.Publish(new ScanPhaseChanged(PhaseNames[(int)phase], PhaseNames[(int)now], lockId));
            phase = now;
        }

        public void Completed(ScanResult result)
        {
            float distance = result.DistanceMetres > 0f ? result.DistanceMetres : -1f;
            app.Events.Publish(new ScanCompleted(result.Label, result.Confidence, distance));
        }

        /// <summary>Call once for each new detector result: its two surest boxes, in detail only.</summary>
        public void Result(IObjectDetector detector, long nowMs)
        {
            float passMs = resultMs == 0 ? 0f : nowMs - resultMs;
            resultMs = nowMs;
            if (!HudLog.Detailed) return;

            var boxes = detector.Detections;
            int first = -1, second = -1;
            for (int i = 0; i < boxes.Count; i++)
            {
                if (first < 0 || boxes[i].Confidence > boxes[first].Confidence)
                {
                    second = first;
                    first = i;
                }
                else if (second < 0 || boxes[i].Confidence > boxes[second].Confidence) second = i;
            }

            Detection a = first < 0 ? default(Detection) : boxes[first];
            Detection b = second < 0 ? default(Detection) : boxes[second];
            HudLog.Event(new DetectorResult(detector.ResultId, boxes.Count, passMs,
                first < 0 ? null : detector.Label(a.ClassId), a.Confidence, a.X, a.Y,
                second < 0 ? null : detector.Label(b.ClassId), b.Confidence, b.X, b.Y), detailed: true);
        }

        /// <summary>Tells of the camera's and the detector's first problem, once each.</summary>
        public void Problems(ICameraFeed feed, IObjectDetector detector)
        {
            // The headset's feed publishes its own.
            if (!cameraTold && feed.Problem != null && !(feed is QuestCameraFeed))
            {
                cameraTold = true;
                app.Events.Publish(new CameraChanged("problem", 0, 0));
            }
            if (!detectorTold && detector.Problem != null)
            {
                detectorTold = true;
                app.Events.Publish(new DetectorProblem(detector.Problem));
            }
        }
    }
}
