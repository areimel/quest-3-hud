using System;
using Hud.Core;
using UnityEngine;

namespace Hud
{
    /// <summary>
    /// Reads the headset's state once a second, whether or not a widget is showing it, and holds the
    /// resource feed that every skin draws.
    /// </summary>
    public sealed class ResourceService : IHudService, IDisposable
    {
        const long MsPerSecond = 1000;

        readonly ResourceMonitor monitor = new ResourceMonitor();
        IResourceSource source;
        long lastSampleSecond;
        bool sampled, warned;
        ResourceSnapshot written;
        string json;

        public ResourceService() : this(ResourceSources.Create()) { }

        /// <param name="source">Disposed with the service.</param>
        public ResourceService(IResourceSource source)
        {
            this.source = source;
        }

        /// <summary>The newest snapshot. Never null, and another object after every sample.</summary>
        public ResourceSnapshot Latest { get { return monitor.Latest; } }

        /// <summary>The resource feed, see docs/resource-feed.md: <see cref="Latest"/> as JSON.</summary>
        public string Json
        {
            get
            {
                var latest = Latest;
                if (!ReferenceEquals(written, latest))
                {
                    json = HudJson.Write(latest);
                    written = latest;
                }
                return json;
            }
        }

        /// <summary>
        /// Takes readings from another source from the next tick on, disposing the old one; for tests.
        /// The history so far is kept.
        /// </summary>
        public void UseSource(IResourceSource replacement)
        {
            if (!ReferenceEquals(source, replacement)) source?.Dispose();
            source = replacement;
            sampled = false;
            warned = false;
        }

        public void Tick(HudTime now)
        {
            if (source == null) return;
            // By clock second, as the history has one point for each: a plain one-second wait drifts by a
            // frame every time and would now and then skip one. A clock set back samples at once.
            long second = now.UtcMs / MsPerSecond;
            if (sampled && second == lastSampleSecond) return;
            sampled = true;
            lastSampleSecond = second;

            ResourceSample sample = null;
            try { sample = source.Read(now.UtcMs); }
            catch (Exception e)
            {
                if (!warned) Debug.LogWarning("[HUD] Resource readings failed: " + e.Message);
                warned = true;
            }
            // Nothing read shows as unknown: numbers left standing would be believed.
            monitor.Add(sample, now.UtcMs);
        }

        public void Dispose()
        {
            source?.Dispose();
            source = null;
        }
    }
}
