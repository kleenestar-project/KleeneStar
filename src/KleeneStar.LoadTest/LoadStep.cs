namespace KleeneStar.LoadTest
{
    /// <summary>
    /// What one step of the load test measured: a number of simultaneous users against a host with
    /// a number of processors.
    /// </summary>
    public sealed record LoadStep
    {
        /// <summary>
        /// The time in milliseconds half of the waits may take at most.
        /// </summary>
        public const double MedianBudget = 1000;

        /// <summary>
        /// The time in milliseconds nineteen of twenty waits may take at most.
        /// </summary>
        public const double Budget = 3000;

        /// <summary>
        /// Gets the number of processors of the host.
        /// </summary>
        public int Cores { get; init; }

        /// <summary>
        /// Gets the number of simultaneous users.
        /// </summary>
        public int Users { get; init; }

        /// <summary>
        /// Gets how many pages were opened per second.
        /// </summary>
        public double PagesPerSecond { get; init; }

        /// <summary>
        /// Gets how many requests were answered per second.
        /// </summary>
        public double RequestsPerSecond { get; init; }

        /// <summary>
        /// Gets the share of the requests open pages sent because somebody else changed something.
        /// </summary>
        public double RefreshShare { get; init; }

        /// <summary>
        /// Gets the times until a page and its data were loaded.
        /// </summary>
        public Times Pages { get; init; }

        /// <summary>
        /// Gets the times until a change was stored and shown.
        /// </summary>
        public Times Writes { get; init; }

        /// <summary>
        /// Gets the times by what the users did.
        /// </summary>
        public IReadOnlyDictionary<string, Times> Actions { get; init; }

        /// <summary>
        /// Gets the times of the answers by the shape of their address.
        /// </summary>
        public IReadOnlyDictionary<string, Times> Answers { get; init; }

        /// <summary>
        /// Gets the used share of the host's processors.
        /// </summary>
        public double Processor { get; init; }

        /// <summary>
        /// Gets the share of the remaining processors the simulated users needed; close to one, they
        /// would measure themselves.
        /// </summary>
        public double Generator { get; init; }

        /// <summary>
        /// Gets the median of the working set in megabytes.
        /// </summary>
        public double Memory { get; init; }

        /// <summary>
        /// Gets the largest working set in megabytes.
        /// </summary>
        public double MemoryPeak { get; init; }

        /// <summary>
        /// Gets the largest private memory in megabytes.
        /// </summary>
        public double PrivatePeak { get; init; }

        /// <summary>
        /// Gets the largest size of the write-ahead log in megabytes.
        /// </summary>
        public double LogPeak { get; init; }

        /// <summary>
        /// Gets the share of the time the write lock was taken.
        /// </summary>
        public double LockShare { get; init; }

        /// <summary>
        /// Gets the longest time in milliseconds the write lock was not to be had.
        /// </summary>
        public double LockLongest { get; init; }

        /// <summary>
        /// Gets how many writes gave up on the locked database.
        /// </summary>
        public int Busy { get; init; }

        /// <summary>
        /// Gets how many writes met a value that was given out twice.
        /// </summary>
        public int Duplicates { get; init; }

        /// <summary>
        /// Gets how many errors the host logged.
        /// </summary>
        public int Errors { get; init; }

        /// <summary>
        /// Gets the failed requests, by reason.
        /// </summary>
        public IReadOnlyDictionary<string, int> Failures { get; init; }

        /// <summary>
        /// Gets whether the host coped: the waits stay within the budget and nothing failed.
        /// </summary>
        public bool Passed => Pages.P50 <= MedianBudget && Pages.P95 <= Budget && Writes.P95 <= Budget && Failures.Count == 0 && Busy == 0;

        /// <summary>
        /// Gets whether the host is at its end, so that more users would only wait longer.
        /// </summary>
        public bool Saturated => Processor > 0.9 || Pages.P50 > 2 * MedianBudget;

        /// <summary>
        /// The distribution of waiting times in milliseconds.
        /// </summary>
        /// <param name="Count">The number of waits.</param>
        /// <param name="Mean">The mean.</param>
        /// <param name="P50">The time half of them stayed below.</param>
        /// <param name="P95">The time nineteen of twenty stayed below.</param>
        /// <param name="P99">The time ninety-nine of a hundred stayed below.</param>
        /// <param name="Max">The longest.</param>
        public sealed record Times(int Count, double Mean, double P50, double P95, double P99, double Max)
        {
            /// <summary>
            /// Computes the distribution.
            /// </summary>
            /// <param name="values">The times.</param>
            /// <returns>The distribution.</returns>
            public static Times Of(IEnumerable<double> values)
            {
                var sorted = values.Order().ToArray();

                double At(double share) => sorted.Length == 0 ? 0 : sorted[Math.Max(0, (int)Math.Ceiling(share * sorted.Length) - 1)];

                return new Times(sorted.Length, sorted.DefaultIfEmpty().Average(), At(0.5), At(0.95), At(0.99), At(1));
            }
        }
    }
}
