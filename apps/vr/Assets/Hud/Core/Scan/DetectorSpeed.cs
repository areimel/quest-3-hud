using System;
using System.Globalization;

namespace Hud.Core
{
    /// <summary>
    /// Measures how fast the object detector runs and what it costs the frame rate. Times are
    /// wall-clock milliseconds; samples go into fixed rings, so recording one allocates nothing.
    /// </summary>
    public sealed class DetectorSpeed
    {
        private const long ResultWindowMs = 5000;
        private const long FrameWindowMs = 1000;
        /// <summary>A frame longer than this many target frames counts as long.</summary>
        public const float LongFrameFactor = 1.5f;
        private const int FrameCapacity = 512;
        private const int ResultCapacity = 256;

        private readonly float longFrameMs;
        private readonly long[] frameTimes = new long[FrameCapacity];
        private readonly float[] frameLengths = new float[FrameCapacity];
        private readonly long[] resultTimes = new long[ResultCapacity];

        private int frameNext, frameCount, resultNext, resultCount;
        private long latestResultMs;

        public DetectorSpeed(float targetFrameMs)
        {
            longFrameMs = targetFrameMs * LongFrameFactor;
        }

        /// <summary>Frames longer than one and a half times the target since <see cref="Reset"/>.</summary>
        public int LongFrames { get; private set; }

        /// <summary>Called once per rendered frame.</summary>
        public void Frame(long nowMs, float frameMs)
        {
            frameTimes[frameNext] = nowMs;
            frameLengths[frameNext] = frameMs;
            frameNext = (frameNext + 1) % FrameCapacity;
            frameCount = Math.Min(frameCount + 1, FrameCapacity);
            if (frameMs > longFrameMs) LongFrames++;
        }

        /// <summary>Called once per finished detection.</summary>
        public void Result(long nowMs)
        {
            resultTimes[resultNext] = nowMs;
            resultNext = (resultNext + 1) % ResultCapacity;
            resultCount = Math.Min(resultCount + 1, ResultCapacity);
            latestResultMs = nowMs;
        }

        public void Reset()
        {
            frameNext = frameCount = resultNext = resultCount = 0;
            latestResultMs = 0;
            LongFrames = 0;
        }

        /// <summary>The results of the last five seconds, per second.</summary>
        public float ResultsPerSecond(long nowMs)
        {
            var recent = 0;
            for (var i = 0; i < resultCount; i++)
            {
                if (nowMs - resultTimes[i] <= ResultWindowMs) recent++;
            }

            return recent / (ResultWindowMs / 1000f);
        }

        /// <summary>Time since the latest result, or -1 before the first.</summary>
        public long ResultAgeMs(long nowMs)
        {
            return resultCount == 0 ? -1 : nowMs - latestResultMs;
        }

        /// <summary>Mean frame length over the last second; 0 if there was no frame.</summary>
        public float FrameMs(long nowMs)
        {
            var sum = 0.0;
            var frames = 0;
            for (var i = 0; i < frameCount; i++)
            {
                if (nowMs - frameTimes[i] > FrameWindowMs) continue;
                sum += frameLengths[i];
                frames++;
            }

            return frames == 0 ? 0f : (float)(sum / frames);
        }

        /// <summary>Longest frame of the last second; 0 if there was no frame.</summary>
        public float WorstFrameMs(long nowMs)
        {
            var worst = 0f;
            for (var i = 0; i < frameCount; i++)
            {
                if (nowMs - frameTimes[i] <= FrameWindowMs) worst = Math.Max(worst, frameLengths[i]);
            }

            return worst;
        }

        /// <summary>All the figures and the budget in force, on one line.</summary>
        public string Line(long nowMs, DetectorBudget budget)
        {
            var age = ResultAgeMs(nowMs);
            var ageText = age < 0 ? "-" : age.ToString(CultureInfo.InvariantCulture) + " ms";
            return string.Format(
                CultureInfo.InvariantCulture,
                "{0:0.0}/s  age {1}  {2:0.0} ms  worst {3:0.0}  long {4}  {5}L/{6:0.#}ms",
                ResultsPerSecond(nowMs), ageText, FrameMs(nowMs), WorstFrameMs(nowMs), LongFrames,
                budget.Layers, budget.Milliseconds);
        }
    }
}
