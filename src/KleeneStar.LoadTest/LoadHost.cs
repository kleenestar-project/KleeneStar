using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace KleeneStar.LoadTest
{
    /// <summary>
    /// Runs the built host as a process of its own on a copy of the generated database, confined
    /// to some of the processors, and records what it consumes.
    /// </summary>
    public sealed class LoadHost : IAsyncDisposable
    {
        private static readonly TimeSpan _startTimeout = TimeSpan.FromMinutes(15);

        private readonly string _directory = Path.Combine(Path.GetTempPath(), $"kleenestar-load-{Guid.NewGuid():N}");
        private readonly ConcurrentQueue<string> _log = new();
        private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly int _cores;
        private Process _process;
        private int _busy;
        private int _duplicates;
        private int _errors;

        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        /// <param name="cores">The number of processors the host may use.</param>
        private LoadHost(int cores)
        {
            _cores = cores;
        }

        /// <summary>
        /// Gets the address of the host.
        /// </summary>
        public Uri Address { get; } = new($"http://localhost:{FreePort()}/");

        /// <summary>
        /// Gets the database file the host works on.
        /// </summary>
        public string Database => Path.Combine(_directory, "data", "db", "kleenestar.db");

        /// <summary>
        /// Gets how long the host took until it was ready.
        /// </summary>
        public TimeSpan Startup { get; private set; }

        /// <summary>
        /// Gets how often the log named a locked database so far.
        /// </summary>
        public int Busy => Volatile.Read(ref _busy);

        /// <summary>
        /// Gets how often the log named a violated unique index so far.
        /// </summary>
        public int Duplicates => Volatile.Read(ref _duplicates);

        /// <summary>
        /// Gets how many errors were logged so far.
        /// </summary>
        public int Errors => Volatile.Read(ref _errors);

        /// <summary>
        /// Starts the host and waits until it is ready.
        /// </summary>
        /// <param name="database">The generated database; the host works on a copy.</param>
        /// <param name="cores">The number of processors it may use.</param>
        /// <param name="options">The options of the run.</param>
        /// <returns>The running host.</returns>
        public static async Task<LoadHost> StartAsync(string database, int cores, LoadOptions options)
        {
            var host = new LoadHost(cores);

            try
            {
                await host.RunAsync(database, options);
            }
            catch
            {
                await host.DisposeAsync();
                throw;
            }

            return host;
        }

        /// <summary>
        /// Reads what the process consumes right now.
        /// </summary>
        /// <returns>The working set and the private memory in bytes, and the processor time so far.</returns>
        public (long WorkingSet, long Private, TimeSpan Processor) Sample()
        {
            _process.Refresh();

            return (_process.WorkingSet64, _process.PrivateMemorySize64, _process.TotalProcessorTime);
        }

        /// <summary>
        /// Returns the last errors of the log.
        /// </summary>
        /// <returns>The lines.</returns>
        public IReadOnlyList<string> LastErrors() => [.. _log];

        /// <summary>
        /// Stops the host and removes its working directory.
        /// </summary>
        /// <returns>A task that completes when nothing of the host is left.</returns>
        public async ValueTask DisposeAsync()
        {
            if (_process is not null)
            {
                if (!_process.HasExited)
                {
                    // nothing of the copied database is kept, so there is nothing to shut down in order
                    _process.Kill(entireProcessTree: true);
                    await _process.WaitForExitAsync();
                }

                _process.Dispose();
                _process = null;
            }

            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }

        /// <summary>
        /// Prepares the working directory and starts the process.
        /// </summary>
        /// <param name="database">The generated database.</param>
        /// <param name="options">The options of the run.</param>
        /// <returns>A task that completes when the host is ready.</returns>
        private async Task RunAsync(string database, LoadOptions options)
        {
            var assembly = (await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "host.path"))).Trim();

            Directory.CreateDirectory(Path.GetDirectoryName(Database));
            Directory.CreateDirectory(Path.Combine(_directory, "settings"));
            File.Copy(database, Database);

            foreach (var file in Directory.GetFiles(Path.Combine(Path.GetDirectoryName(assembly), "settings"), "*.json"))
            {
                File.Copy(file, Path.Combine(_directory, "settings", Path.GetFileName(file)));
            }

            var start = new ProcessStartInfo("dotnet", [assembly])
            {
                WorkingDirectory = _directory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            start.Environment["WEBEXPRESS_WebExpress__Endpoints__0__Uri"] = Address.ToString();
            start.Environment["WEBEXPRESS_WebExpress__ExternalUri"] = Address.ToString();
            start.Environment["WEBEXPRESS_WebExpress__Authentication__SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
            // the runtime sizes its thread pool and its heaps by the processors it is told about
            start.Environment["DOTNET_PROCESSOR_COUNT"] = _cores.ToString("X");

            if (options.Connections is { } connections)
            {
                start.Environment["WEBEXPRESS_WebExpress__Kestrel__MaxConcurrentConnections"] = connections.ToString();
            }

            if (options.Heap is { } heap)
            {
                start.Environment["DOTNET_GCHeapHardLimit"] = ((long)heap * 1024 * 1024).ToString("X");
            }

            var watch = Stopwatch.StartNew();
            _process = Process.Start(start);

            if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
            {
                _process.ProcessorAffinity = (nint)((1L << _cores) - 1);
            }

            _process.OutputDataReceived += (_, e) => Observe(e.Data);
            _process.ErrorDataReceived += (_, e) => Observe(e.Data);
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();

            var finished = await Task.WhenAny(_ready.Task, _process.WaitForExitAsync(), Task.Delay(_startTimeout));

            if (finished != _ready.Task)
            {
                throw new InvalidOperationException($"The host did not start:{Environment.NewLine}{string.Join(Environment.NewLine, _log)}");
            }

            Startup = watch.Elapsed;
        }

        /// <summary>
        /// Counts the conflicts and errors the host logs and notices when it is ready: the path
        /// index is the last thing it builds.
        /// </summary>
        /// <param name="line">The line the host wrote, or null at the end of the stream.</param>
        private void Observe(string line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                return;
            }

            if (line.Contains("Object paths:", StringComparison.Ordinal) && _ready.TrySetResult())
            {
                // from here on only errors are kept
                _log.Clear();
            }

            var busy = line.Contains("database is locked", StringComparison.OrdinalIgnoreCase);
            var duplicate = line.Contains("UNIQUE constraint failed", StringComparison.OrdinalIgnoreCase);
            var error = line.Contains(" Error ", StringComparison.Ordinal) || line.Contains(" Exception ", StringComparison.Ordinal);

            if (busy)
            {
                Interlocked.Increment(ref _busy);
            }

            if (duplicate)
            {
                Interlocked.Increment(ref _duplicates);
            }

            if (error)
            {
                Interlocked.Increment(ref _errors);
            }

            // of an exception only what happened is kept, not where
            if (!line.Contains("     at ", StringComparison.Ordinal) && (busy || duplicate || error || !_ready.Task.IsCompleted))
            {
                _log.Enqueue(line.Trim());

                while (_log.Count > 20)
                {
                    _log.TryDequeue(out _);
                }
            }
        }

        /// <summary>
        /// Asks the system for a port nobody listens on.
        /// </summary>
        /// <returns>The port.</returns>
        private static int FreePort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);

            listener.Start();

            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }
    }
}
