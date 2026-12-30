using System;
using Hud.Core;

namespace Hud
{
    /// <summary>Where the resource feed gets its raw readings.</summary>
    public interface IResourceSource : IDisposable
    {
        /// <summary>
        /// A new sample of what the device says now; null fields for what it does not say. A source
        /// may answer a slow reading from an earlier moment.
        /// </summary>
        ResourceSample Read(long utcMs);
    }
}
