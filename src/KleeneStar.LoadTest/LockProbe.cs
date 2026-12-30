using Microsoft.Data.Sqlite;
using System.Diagnostics;

namespace KleeneStar.LoadTest
{
    /// <summary>
    /// Watches from outside how long the host holds the write lock of the database. SQLite admits
    /// one writer at a time: while the lock is taken, every other write waits.
    /// </summary>
    /// <remarks>
    /// The probe asks for the lock without waiting for it and gives it back at once, so it takes
    /// part in the competition for some microseconds only. The calls go to SQLite directly:
    /// Microsoft.Data.Sqlite would repeat a refused one by itself.
    /// </remarks>
    public sealed class LockProbe : IDisposable
    {
        private const int Busy = 5;
        private static readonly TimeSpan _interval = TimeSpan.FromMilliseconds(10);

        private readonly CancellationTokenSource _stop = new();
        private readonly Thread _thread;
        private readonly string _path;
        private long _attempts;
        private long _refused;
        private double _longest;

        /// <summary>
        /// Starts watching.
        /// </summary>
        /// <param name="path">The database file.</param>
        public LockProbe(string path)
        {
            _path = path;
            _thread = new Thread(Watch) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }

        /// <summary>
        /// Gets the share of the attempts that met a taken lock.
        /// </summary>
        public double Share => _attempts == 0 ? 0 : (double)_refused / _attempts;

        /// <summary>
        /// Gets the longest time in milliseconds the lock was not to be had.
        /// </summary>
        public double Longest => _longest;

        /// <summary>
        /// Stops watching.
        /// </summary>
        public void Dispose()
        {
            _stop.Cancel();
            _thread.Join();
            _stop.Dispose();
        }

        /// <summary>
        /// Asks for the write lock again and again.
        /// </summary>
        private void Watch()
        {
            using var connection = new SqliteConnection($"Data Source={_path};Pooling=False");
            connection.Open();

            long since = 0;

            while (!_stop.IsCancellationRequested)
            {
                var asked = Stopwatch.GetTimestamp();
                var answer = SQLitePCL.raw.sqlite3_exec(connection.Handle, "begin immediate");

                _attempts++;

                if ((answer & 0xFF) == Busy)
                {
                    _refused++;
                    since = since == 0 ? asked : since;
                    _longest = Math.Max(_longest, Stopwatch.GetElapsedTime(since).TotalMilliseconds);
                }
                else
                {
                    SQLitePCL.raw.sqlite3_exec(connection.Handle, "rollback");
                    since = 0;
                }

                Thread.Sleep(_interval);
            }
        }
    }
}
