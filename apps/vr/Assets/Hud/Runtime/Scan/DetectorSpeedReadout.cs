using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// What a visor mode that runs the object detector needs to show its speed in development
    /// builds: the measurements, the line they are drawn on, and the button that steps through
    /// <see cref="DetectorBudget.Presets"/>.
    /// </summary>
    public sealed class DetectorSpeedReadout
    {
        /// <summary>A frame at the headset's 72 Hz.</summary>
        const float TargetFrameMs = 1000f / 72f;

        /// <summary>The text is rebuilt this often, not every frame, so the readout costs little of what it measures.</summary>
        const long TextMs = 250;

        readonly DetectorSpeed speed = new DetectorSpeed(TargetFrameMs);
        readonly DetectorSpeedLine line;
        HudInput input;
        int lastResultId;
        long lastTextMs;

        public DetectorSpeedReadout(HudApp app)
        {
            line = new DetectorSpeedLine(app);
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
            if (!Debug.isDebugBuild) return;
            speed.Frame(now.UtcMs, Time.unscaledDeltaTime * 1000f);
            if (resultId != lastResultId)
            {
                lastResultId = resultId;
                speed.Result(now.UtcMs);
            }
            if (now.UtcMs - lastTextMs < TextMs && now.UtcMs >= lastTextMs) return;
            lastTextMs = now.UtcMs;
            line.Set(speed.Line(now.UtcMs, DetectorBudget.Shared));
        }

        public void Draw() { line.Draw(); }

        public void Hide() { line.Hide(); }

        /// <summary>Starts measuring afresh, so that a pause is not counted as long frames.</summary>
        public void Resume() { speed.Reset(); lastTextMs = 0; }

        void StepBudget()
        {
            var presets = DetectorBudget.Presets;
            int current = -1;
            for (int i = 0; i < presets.Length; i++)
                if (presets[i].Layers == DetectorBudget.Shared.Layers) current = i;
            DetectorBudget.Shared = presets[(current + 1) % presets.Length];
            speed.Reset();
            lastTextMs = 0;
        }
    }
}
