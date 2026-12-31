namespace Hud.Core
{
    /// <summary>
    /// The frames of one reporting period: their mean and worst length, and how many ran long.
    /// Unlike <see cref="DetectorSpeed"/>, which looks back over a moving window for the readout,
    /// this covers every frame between two <see cref="Reset"/> calls.
    /// </summary>
    public sealed class FramePeriod
    {
        private readonly float _longMs;
        private double _sumMs;
        private int _count;

        /// <param name="targetFrameMs">A frame longer than 1.5 times this counts as long.</param>
        public FramePeriod(float targetFrameMs)
        {
            _longMs = targetFrameMs * DetectorSpeed.LongFrameFactor;
        }

        public float WorstMs { get; private set; }

        public int LongFrames { get; private set; }

        /// <summary>0 with no frames.</summary>
        public float MeanMs => _count == 0 ? 0f : (float)(_sumMs / _count);

        public void Add(float frameMs)
        {
            _sumMs += frameMs;
            _count++;
            if (frameMs > WorstMs) WorstMs = frameMs;
            if (frameMs > _longMs) LongFrames++;
        }

        public void Reset()
        {
            _sumMs = 0;
            _count = 0;
            WorstMs = 0f;
            LongFrames = 0;
        }
    }
}
