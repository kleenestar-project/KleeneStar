using System.Diagnostics;

namespace KleeneStar.LoadTest
{
    /// <summary>
    /// Measures how many simultaneous users the built host carries on SQLite, with how many
    /// processors and how much memory. See <c>docs/kleenestar.capacity.md</c>.
    /// </summary>
    internal static class Program
    {
        /// <summary>
        /// Generates the database, starts the host once per number of processors and lets a growing
        /// number of users work on it.
        /// </summary>
        /// <param name="args">The options (<see cref="LoadOptions"/>).</param>
        /// <returns>Zero when everything was measured.</returns>
        private static async Task<int> Main(string[] args)
        {
            LoadOptions options;

            try
            {
                options = LoadOptions.Parse(args);
            }
            catch (ArgumentException exception)
            {
                Console.Error.WriteLine(exception.Message);
                return 2;
            }

            var watch = Stopwatch.StartNew();
            var database = new FileInfo(await LoadDatabase.PrepareAsync(options));
            Console.WriteLine($"{watch.Elapsed.TotalSeconds:0} s  {database.FullName} ({database.Length / 1048576.0:N0} MB)");

            var startups = new Dictionary<int, TimeSpan>();
            var steps = new List<LoadStep>();
            var bursts = new List<LoadBurst>();
            var report = string.Empty;

            foreach (var cores in options.Cores)
            {
                // read anew for every host: the users move the issues on
                var scenario = new LoadScenario(database.FullName);

                await using var host = await LoadHost.StartAsync(database.FullName, cores, options);
                startups[cores] = host.Startup;
                Console.WriteLine($"{watch.Elapsed.TotalSeconds:0} s  host with {cores} processors ready after {host.Startup.TotalSeconds:0} s");
                Confine(cores);

                // the first requests compile the code they run; nobody waits for that twice
                await MeasureAsync(host, scenario, cores, options.Users.Min(), options.Warmup, options);

                foreach (var users in options.Users)
                {
                    var step = await MeasureAsync(host, scenario, cores, users, options.Seconds, options);

                    steps.Add(step);
                    report = LoadReport.Write(options, database, startups, steps, bursts);
                    Console.WriteLine($"{watch.Elapsed.TotalSeconds:0} s  {cores} processors, {users} users: page p95 {step.Pages.P95:N0} ms, change p95 {step.Writes.P95:N0} ms, CPU {step.Processor:P0}, {step.MemoryPeak:N0} MB, {step.Failures.Values.Sum()} failed");

                    if (step.Saturated)
                    {
                        break;
                    }
                }

                bursts.AddRange(await BurstAsync(host, scenario, cores, options));
                report = LoadReport.Write(options, database, startups, steps, bursts);

                foreach (var line in host.LastErrors())
                {
                    Console.WriteLine("    " + line);
                }
            }

            Console.WriteLine();
            Console.WriteLine(report);

            return 0;
        }

        /// <summary>
        /// Lets many users change something at the same moment.
        /// </summary>
        /// <param name="host">The running host.</param>
        /// <param name="scenario">The records to work with.</param>
        /// <param name="cores">The number of processors of the host.</param>
        /// <param name="options">The options of the run.</param>
        /// <returns>What happened, by change.</returns>
        private static async Task<List<LoadBurst>> BurstAsync(LoadHost host, LoadScenario scenario, int cores, LoadOptions options)
        {
            var results = new List<LoadBurst>();
            var random = new Random(options.Seed);

            foreach (var change in LoadBurst.Changes)
            {
                var metrics = new LoadMetrics();
                var writers = Enumerable.Range(0, LoadBurst.Writers).Select(x => new VirtualUser(host.Address, x, scenario, metrics, options)).ToList();

                try
                {
                    await Parallel.ForEachAsync(writers, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (user, token) => await user.SignInAsync(token));

                    var (busy, duplicates) = (host.Busy, host.Duplicates);
                    metrics.Measuring = true;

                    for (var round = 0; round < LoadBurst.Rounds; round++)
                    {
                        var workspace = scenario.Workspace(random);
                        var issue = scenario.AnyIssue(random);

                        await Task.WhenAll(writers.Select(x => x.WriteAsync(change, workspace, issue, CancellationToken.None)));
                    }

                    // the log of the host arrives a little later than its answers
                    await Task.Delay(500);

                    results.Add(new LoadBurst
                    {
                        Cores = cores,
                        Change = change,
                        Times = LoadStep.Times.Of(metrics.Actions.Select(x => x.Milliseconds)),
                        Busy = host.Busy - busy,
                        Duplicates = host.Duplicates - duplicates,
                        Failures = metrics.Failures
                    });
                }
                finally
                {
                    writers.ForEach(x => x.Dispose());
                }
            }

            return results;
        }

        /// <summary>
        /// Leaves the processors of the host to it alone, as far as the machine has others.
        /// </summary>
        /// <param name="cores">The number of processors of the host.</param>
        private static void Confine(int cores)
        {
            if (cores < Environment.ProcessorCount && (OperatingSystem.IsWindows() || OperatingSystem.IsLinux()))
            {
                using var process = Process.GetCurrentProcess();
                process.ProcessorAffinity = (nint)(((1L << Environment.ProcessorCount) - 1) & ~((1L << cores) - 1));
            }
        }

        /// <summary>
        /// Lets a number of users work and measures what they and the host experience.
        /// </summary>
        /// <param name="host">The running host.</param>
        /// <param name="scenario">The records to work with.</param>
        /// <param name="cores">The number of processors of the host.</param>
        /// <param name="users">The number of users.</param>
        /// <param name="duration">How long is measured, in seconds.</param>
        /// <param name="options">The options of the run.</param>
        /// <returns>The measurements.</returns>
        private static async Task<LoadStep> MeasureAsync(LoadHost host, LoadScenario scenario, int cores, int users, int duration, LoadOptions options)
        {
            var metrics = new LoadMetrics();
            using var stop = new CancellationTokenSource();
            using var self = Process.GetCurrentProcess();
            var crowd = Enumerable.Range(0, users).Select(x => new VirtualUser(host.Address, x, scenario, metrics, options)).ToList();

            try
            {
                // checking a password is expensive on purpose; a few at a time, as people arrive
                await Parallel.ForEachAsync(crowd, new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (user, token) => await user.SignInAsync(token));

                var work = crowd.Select(x => x.WorkAsync(stop.Token)).ToList();
                await Task.Delay(TimeSpan.FromSeconds(options.Warmup));

                var memory = new List<long>();
                var privatePeak = 0L;
                var logPeak = 0L;
                var (busy, duplicates, errors) = (host.Busy, host.Duplicates, host.Errors);
                var before = host.Sample().Processor;
                var selfBefore = self.TotalProcessorTime;
                var log = new FileInfo(host.Database + "-wal");
                using var probe = new LockProbe(host.Database);
                var watch = Stopwatch.StartNew();

                metrics.Measuring = true;

                while (watch.Elapsed.TotalSeconds < duration)
                {
                    await Task.Delay(500);
                    var (workingSet, privateBytes, _) = host.Sample();
                    memory.Add(workingSet);
                    privatePeak = Math.Max(privatePeak, privateBytes);
                    log.Refresh();
                    logPeak = Math.Max(logPeak, log.Exists ? log.Length : 0);
                }

                metrics.Measuring = false;

                var seconds = watch.Elapsed.TotalSeconds;
                var processor = (host.Sample().Processor - before).TotalSeconds / seconds / cores;
                self.Refresh();
                var generator = (self.TotalProcessorTime - selfBefore).TotalSeconds / seconds / Math.Max(1, Environment.ProcessorCount - cores);

                stop.Cancel();
                await Task.WhenAll(work);
                memory.Sort();

                return new LoadStep
                {
                    Cores = cores,
                    Users = users,
                    PagesPerSecond = metrics.Actions.Count(x => !x.Write) / seconds,
                    RequestsPerSecond = metrics.Requests / seconds,
                    RefreshShare = metrics.Requests == 0 ? 0 : (double)metrics.Refreshes / metrics.Requests,
                    Pages = LoadStep.Times.Of(metrics.Actions.Where(x => !x.Write).Select(x => x.Milliseconds)),
                    Writes = LoadStep.Times.Of(metrics.Actions.Where(x => x.Write).Select(x => x.Milliseconds)),
                    Actions = metrics.Actions.GroupBy(x => x.Name).ToDictionary(x => x.Key, x => LoadStep.Times.Of(x.Select(y => y.Milliseconds))),
                    Answers = metrics.Answers.GroupBy(x => x.Address).ToDictionary(x => x.Key, x => LoadStep.Times.Of(x.Select(y => y.Milliseconds))),
                    Processor = processor,
                    Generator = generator,
                    Memory = memory[memory.Count / 2] / 1048576.0,
                    MemoryPeak = memory[^1] / 1048576.0,
                    PrivatePeak = privatePeak / 1048576.0,
                    LogPeak = logPeak / 1048576.0,
                    LockShare = probe.Share,
                    LockLongest = probe.Longest,
                    Busy = host.Busy - busy,
                    Duplicates = host.Duplicates - duplicates,
                    Errors = host.Errors - errors,
                    Failures = metrics.Failures
                };
            }
            finally
            {
                crowd.ForEach(x => x.Dispose());
            }
        }
    }
}
