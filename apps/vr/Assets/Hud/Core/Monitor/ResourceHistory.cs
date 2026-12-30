using System;
using System.Collections.Generic;

namespace Hud.Core
{
    /// <summary>The last minute of one reading, one point a second, oldest first.</summary>
    internal sealed class ResourceHistory
    {
        public const int Length = ResourceSnapshot.HistorySeconds;

        private readonly List<float?> _points = new List<float?>(Length + 1);
        private long _lastSecond;

        public void Clear()
        {
            _points.Clear();
        }

        /// <summary>A second point in the same second replaces the first; missed seconds are gaps.</summary>
        public void Add(long second, float? point)
        {
            if (_points.Count > 0 && second == _lastSecond)
            {
                _points[_points.Count - 1] = point;
                return;
            }

            if (_points.Count > 0)
            {
                long missed = Math.Min(second - _lastSecond - 1, Length);
                for (long i = 0; i < missed; i++)
                {
                    _points.Add(null);
                }
            }

            _points.Add(point);
            _lastSecond = second;
            if (_points.Count > Length)
            {
                _points.RemoveRange(0, _points.Count - Length);
            }
        }

        /// <summary>A copy of the points as they are.</summary>
        public List<float?> Points()
        {
            return new List<float?>(_points);
        }

        /// <summary>A copy of the points as shares of the highest one, or of the floor if that is higher.</summary>
        public List<float?> SharesOfPeak(float floor)
        {
            float peak = floor;
            foreach (var point in _points)
            {
                if (point.HasValue && point.Value > peak)
                {
                    peak = point.Value;
                }
            }

            return _points.ConvertAll(point => point / peak);
        }
    }
}
