using System;

namespace Hud.Core
{
    /// <summary>
    /// One reading of a resource source: taken no more often than its period, failing on its own, and
    /// complaining to the log once at most.
    /// </summary>
    public sealed class ResourcePoll
    {
        /// <summary>A reading that threw is left alone this long.</summary>
        const long RetryMs = 60 * 1000;
        /// <summary>This many empty answers in a row are worth a line in the log.</summary>
        const int MissesBeforeWarning = 10;

        readonly string name;
        readonly long everyMs;
        readonly Func<bool> read;
        readonly Action clear;
        readonly Action<string> warn;
        long lastMs;
        int misses;
        bool ran, threw, warned;

        /// <param name="everyMs">0 to read every time asked.</param>
        /// <param name="read">Stores the value; false if the device did not give one.</param>
        /// <param name="clear">Forgets the value after <paramref name="read"/> threw.</param>
        /// <param name="warn">Takes a line for the log.</param>
        public ResourcePoll(string name, long everyMs, Func<bool> read, Action clear, Action<string> warn)
        {
            this.name = name;
            this.everyMs = everyMs;
            this.read = read;
            this.clear = clear;
            this.warn = warn;
        }

        public void Run(long utcMs)
        {
            if (ran)
            {
                long since = utcMs - lastMs;
                // A clock set back reads again at once rather than waiting to catch up.
                if (since >= 0 && since < (threw ? RetryMs : everyMs)) return;
            }
            ran = true;
            lastMs = utcMs;

            try
            {
                threw = false;
                if (read()) misses = 0;
                else if (++misses == MissesBeforeWarning) Warn("the device gives no value");
            }
            catch (Exception e)
            {
                threw = true;
                clear();
                Warn(e.Message);
            }
        }

        void Warn(string reason)
        {
            if (warned) return;
            warned = true;
            warn("Resource monitor cannot read " + name + ": " + reason);
        }
    }
}
