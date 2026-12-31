using System;
using Hud.Core;

namespace Hud
{
    /// <summary>One thing received from the phone: exactly one of the two is set.</summary>
    public struct PhoneMessage
    {
        public PhoneSnapshot Data;
        /// <summary>The wearer pressed Align on the phone.</summary>
        public bool Align;
    }

    /// <summary>Where the paired phone's readings come from. Used from the main thread only.</summary>
    public interface IPhoneSource : IDisposable
    {
        PhoneLinkState State { get; }

        /// <summary>Another number after every connect; a new session has no subscription.</summary>
        int Session { get; }

        /// <summary>Says which readings to send. False if it could not be sent; ask again later.</summary>
        bool Subscribe(PhoneWants wants);

        /// <summary>The next message received, oldest first.</summary>
        bool TryReceive(out PhoneMessage next);
    }
}
