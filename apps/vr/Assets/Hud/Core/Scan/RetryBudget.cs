namespace Hud.Core
{
    /// <summary>
    /// Counts failures in a row, so that one bad pass costs only itself and a run of them stops
    /// the work for good.
    /// </summary>
    public sealed class RetryBudget
    {
        private readonly int _limit;
        private string _lastReason;

        /// <param name="limit">Failures in a row that spend the budget; at least 1.</param>
        public RetryBudget(int limit)
        {
            _limit = limit < 1 ? 1 : limit;
        }

        /// <summary>Failures since the last success.</summary>
        public int Failures { get; private set; }

        /// <summary>True once the limit is reached. A later success does not undo it.</summary>
        public bool Spent { get; private set; }

        /// <summary>
        /// Records a failure. Returns true when <paramref name="reason"/> differs from the last
        /// one, which is when it is worth logging.
        /// </summary>
        public bool Fail(string reason)
        {
            Failures++;
            if (Failures >= _limit)
            {
                Spent = true;
            }

            var isNew = reason != _lastReason;
            _lastReason = reason;
            return isNew;
        }

        /// <summary>Records a success, which starts the count again unless the budget is spent.</summary>
        public void Succeed()
        {
            if (!Spent)
            {
                Failures = 0;
            }
        }
    }
}
