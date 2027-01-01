using System.Collections.Concurrent;

namespace KleeneStar.LoadTest
{
    /// <summary>
    /// Collects the measurements of all simulated users during a step.
    /// </summary>
    public sealed class LoadMetrics
    {
        private readonly ConcurrentQueue<Action> _actions = new();
        private readonly ConcurrentQueue<(string Address, double Milliseconds)> _answers = new();
        private readonly ConcurrentDictionary<string, int> _failures = new();
        private long _requests;
        private long _refreshes;
        private long _bytes;
        private volatile bool _measuring;

        /// <summary>
        /// Something a user did.
        /// </summary>
        /// <param name="Name">What it was.</param>
        /// <param name="Write">Whether it changed something.</param>
        /// <param name="Milliseconds">How long the user waited until everything was there.</param>
        public readonly record struct Action(string Name, bool Write, double Milliseconds);

        /// <summary>
        /// Gets or sets whether the measurement is running; what happens outside it is dropped.
        /// </summary>
        public bool Measuring
        {
            get => _measuring;
            set => _measuring = value;
        }

        /// <summary>
        /// Gets what the users did.
        /// </summary>
        public IReadOnlyCollection<Action> Actions => _actions;

        /// <summary>
        /// Gets the time every answer took, with the shape of the address.
        /// </summary>
        public IReadOnlyCollection<(string Address, double Milliseconds)> Answers => _answers;

        /// <summary>
        /// Gets the requests that failed, by reason.
        /// </summary>
        public IReadOnlyDictionary<string, int> Failures => _failures;

        /// <summary>
        /// Gets the number of requests.
        /// </summary>
        public long Requests => Interlocked.Read(ref _requests);

        /// <summary>
        /// Gets the number of requests open pages sent because somebody else changed something.
        /// </summary>
        public long Refreshes => Interlocked.Read(ref _refreshes);

        /// <summary>
        /// Gets the number of bytes the answers held, uncompressed.
        /// </summary>
        public long Bytes => Interlocked.Read(ref _bytes);

        /// <summary>
        /// Adds something a user did.
        /// </summary>
        /// <param name="name">What it was.</param>
        /// <param name="write">Whether it changed something.</param>
        /// <param name="elapsed">How long the user waited.</param>
        public void Add(string name, bool write, TimeSpan elapsed)
        {
            if (_measuring)
            {
                _actions.Enqueue(new Action(name, write, elapsed.TotalMilliseconds));
            }
        }

        /// <summary>
        /// Counts an answered request.
        /// </summary>
        /// <param name="address">The shape of its address.</param>
        /// <param name="elapsed">How long the answer took.</param>
        /// <param name="bytes">The bytes of the answer.</param>
        /// <param name="refresh">Whether an open page refreshed itself.</param>
        public void Count(string address, TimeSpan elapsed, long bytes, bool refresh)
        {
            if (_measuring)
            {
                _answers.Enqueue((address, elapsed.TotalMilliseconds));
                Interlocked.Increment(ref _requests);
                Interlocked.Add(ref _bytes, bytes);

                if (refresh)
                {
                    Interlocked.Increment(ref _refreshes);
                }
            }
        }

        /// <summary>
        /// Counts a failed request.
        /// </summary>
        /// <param name="reason">The reason.</param>
        public void Fail(string reason)
        {
            if (_measuring)
            {
                _failures.AddOrUpdate(reason, 1, (_, count) => count + 1);
            }
        }
    }
}
