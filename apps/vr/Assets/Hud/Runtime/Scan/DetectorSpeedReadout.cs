using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// The speed of a visor mode that runs the object detector: the measurements, published as a
    /// summary in every build, and in development builds the line they are drawn on and the button that
    /// steps through <see cref="DetectorBudget.Presets"/>.
    /// </summary>
    public sealed class DetectorSpeedReadout
    {
        /// <summary>A frame at the headset's 72 Hz.</summary>
        const float TargetFrameMs = 1000f / 72f;

        /// <summary>The text is rebuilt this often, not every frame, so the readout costs little of what it measures.</summary>
        const long TextMs = 250;

        const long SummaryMs = 5000;

        readonly DetectorSpeed speed = new DetectorSpeed(TargetFrameMs);
        /// <summary>Every frame since the last summary; the readout's own figures look back one second.</summary>
        readonly FramePeriod period = new FramePeriod(TargetFrameMs);
        readonly DetectorSpeedLine line;
        readonly HudEvents events;
        HudInput input;
        int lastResultId;
        long lastTextMs, summaryMs;     // summaryMs: when the current summary period began

        public DetectorSpeedReadout(HudApp app)
        {
            line = new DetectorSpeedLine(app);
            events = app.Events;
        }

        public void Attach(HudInput source)
        {
            Detach();
            input = source;
            if (input != null) input.DevBudgetPressed += StepBudget;
        }

        /// <summary>Safe to repeat.</summary>
        public void Detach()
        {
            if (input != null) input.DevBudgetPressed -= StepBudget;
            input = null;
        }

        /// <summary>Called every frame the mode is on show, with the detector's latest result id.</summary>
        public void Tick(HudTime now, int resultId)
        {
            float frameMs = Time.unscaledDeltaTime * 1000f;
            speed.Frame(now.UtcMs, frameMs);
            period.Add(frameMs);
            if (resultId != lastResultId)
            {
                lastResultId = resultId;
                speed.Result(now.UtcMs);
            }
            Summarise(now.UtcMs);
            if (!Debug.isDebugBuild) return;
            if (now.UtcMs - lastTextMs < TextMs && now.UtcMs >= lastTextMs) return;
            lastTextMs = now.UtcMs;
            line.Set(speed.Line(now.UtcMs, DetectorBudget.Shared));
        }

        public void Draw() { line.Draw(); }

        public void Hide() { line.Hide(); }

        /// <summary>Starts measuring afresh, so that a pause is not counted as long frames.</summary>
        public void Resume() { Restart(); }

        void Restart()
        {
            speed.Reset();
            period.Reset();
            lastTextMs = summaryMs = 0;
        }

        void Summarise(long nowMs)
        {
            if (summaryMs == 0 || nowMs < summaryMs) summaryMs = nowMs;
            if (nowMs - summaryMs < SummaryMs) return;
            summaryMs = nowMs;
            var budget = DetectorBudget.Shared;
            events.Publish(new DetectorSpeedSummary(speed.ResultsPerSecond(nowMs), period.MeanMs,
                period.WorstMs, period.LongFrames, budget.Layers, budget.Milliseconds));
            period.Reset();
        }

        void StepBudget()
        {
            var presets = DetectorBudget.Presets;
            int current = -1;
            for (int i = 0; i < presets.Length; i++)
                if (presets[i].Layers == DetectorBudget.Shared.Layers) current = i;
            DetectorBudget.Shared = presets[(current + 1) % presets.Length];
            events.Publish(new DetectorBudgetChanged(DetectorBudget.Shared.Layers, DetectorBudget.Shared.Milliseconds));
            Restart();
        }
    }
}
