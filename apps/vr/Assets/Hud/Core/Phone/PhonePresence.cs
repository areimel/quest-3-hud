namespace Hud.Core
{
    public enum PhoneLinkState { NotPaired, Offline, Connected }

    public enum PhoneNews { None, Connected, Disconnected }

    /// <summary>Whether to treat the phone as there, so that a short dropout goes unnoticed.</summary>
    public sealed class PhonePresence
    {
        public const long GraceMs = 5000;

        private long? _lostMs;

        /// <summary>Connected, or dropped less than <see cref="GraceMs"/> ago.</summary>
        public bool IsPresent { get; private set; }

        public PhoneNews Update(PhoneLinkState state, long nowMs)
        {
            if (state == PhoneLinkState.Connected)
            {
                _lostMs = null;
                if (IsPresent) return PhoneNews.None;
                IsPresent = true;
                return PhoneNews.Connected;
            }

            if (state == PhoneLinkState.NotPaired)
            {
                _lostMs = null;
                IsPresent = false;
                return PhoneNews.None;
            }

            if (!IsPresent) return PhoneNews.None;

            // Also restarts the grace time when the clock was set back.
            if (!_lostMs.HasValue || nowMs < _lostMs.Value) _lostMs = nowMs;
            if (nowMs - _lostMs.Value < GraceMs) return PhoneNews.None;

            _lostMs = null;
            IsPresent = false;
            return PhoneNews.Disconnected;
        }
    }
}
