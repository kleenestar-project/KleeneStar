using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace KleeneStar.LoadTest
{
    /// <summary>
    /// Writes what was measured: as tables for the documentation and as JSON for a comparison of
    /// two runs.
    /// </summary>
    public static class LoadReport
    {
        private static readonly JsonSerializerOptions _json = new() { WriteIndented = true };

        /// <summary>
        /// Writes the report of the steps measured so far.
        /// </summary>
        /// <param name="options">The options of the run.</param>
        /// <param name="database">The generated database.</param>
        /// <param name="startups">How long the host took to start, by processors.</param>
        /// <param name="steps">The steps.</param>
        /// <param name="bursts">The writes at the same moment.</param>
        /// <returns>The tables.</returns>
        public static string Write(LoadOptions options, FileInfo database, IReadOnlyDictionary<int, TimeSpan> startups, IReadOnlyList<LoadStep> steps, IReadOnlyList<LoadBurst> bursts)
        {
            var text = new StringBuilder();

            text.AppendLine(Invariant($"{options.Objects:N0} objects, {options.Accounts:N0} accounts, database {database.Length / 1048576.0:N0} MB; {options.Seconds} s per step after {options.Warmup} s warm-up, {options.Think} s mean think time, seed {options.Seed}"));
            text.AppendLine(Invariant($"{RuntimeInformation.OSDescription}, {RuntimeInformation.FrameworkDescription}, {Environment.ProcessorCount} processors in the machine"));
            text.AppendLine(string.Join(", ", startups.Select(x => Invariant($"start with {x.Key} processors: {x.Value.TotalSeconds:0} s"))));
            text.AppendLine();
            text.AppendLine("|Processors|Users|Pages/s|Requests/s|of these live refresh|Page p50|p95|p99|Change p50|p95|CPU|Memory|Peak|Result");
            text.AppendLine("|---------:|----:|------:|---------:|-------------------:|-------:|--:|--:|---------:|--:|--:|-----:|---:|------");

            foreach (var x in steps)
            {
                text.AppendLine(Invariant($"|{x.Cores}|{x.Users}|{x.PagesPerSecond:0.0}|{x.RequestsPerSecond:0}|{x.RefreshShare:P0}|{x.Pages.P50:N0} ms|{x.Pages.P95:N0} ms|{x.Pages.P99:N0} ms|{x.Writes.P50:N0} ms|{x.Writes.P95:N0} ms|{x.Processor:P0}|{x.Memory:N0} MB|{x.MemoryPeak:N0} MB|{(x.Passed ? "ok" : "exceeded")}"));
            }

            text.AppendLine();
            text.AppendLine("|Processors|Users|Write lock taken|Longest|Locked out|Key given twice|Failed requests|Log peak|Errors in the log|CPU of the users");
            text.AppendLine("|---------:|----:|---------------:|------:|---------:|--------------:|--------------:|-------:|----------------:|---------------:");

            foreach (var x in steps)
            {
                text.AppendLine(Invariant($"|{x.Cores}|{x.Users}|{x.LockShare:P1}|{x.LockLongest:N0} ms|{x.Busy}|{x.Duplicates}|{x.Failures.Values.Sum()}|{x.LogPeak:N0} MB|{x.Errors}|{x.Generator:P0}"));
            }

            if (bursts.Count > 0)
            {
                text.AppendLine();
                text.AppendLine(Invariant($"{LoadBurst.Writers} users at the same moment, {LoadBurst.Rounds} times each:"));
                text.AppendLine();
                text.AppendLine("|Processors|Change|Writes|Refused|Locked out|Key given twice|p50|p95|Max");
                text.AppendLine("|---------:|------|-----:|------:|---------:|--------------:|--:|--:|--:");

                foreach (var x in bursts)
                {
                    text.AppendLine(Invariant($"|{x.Cores}|{x.Change}|{x.Times.Count}|{x.Failures.Values.Sum()}|{x.Busy}|{x.Duplicates}|{x.Times.P50:N0} ms|{x.Times.P95:N0} ms|{x.Times.Max:N0} ms"));
                }

                foreach (var (reason, count) in bursts.SelectMany(x => x.Failures))
                {
                    text.AppendLine();
                    text.AppendLine(Invariant($"- {count} x {reason}"));
                }
            }

            text.AppendLine();
            text.AppendLine("|Processors|Users|Action|Count|p50|p95|Max");
            text.AppendLine("|---------:|----:|------|----:|--:|--:|--:");

            foreach (var x in steps)
            {
                foreach (var (name, times) in x.Actions.OrderBy(y => y.Key, StringComparer.Ordinal))
                {
                    text.AppendLine(Invariant($"|{x.Cores}|{x.Users}|{name}|{times.Count}|{times.P50:N0} ms|{times.P95:N0} ms|{times.Max:N0} ms"));
                }
            }

            text.AppendLine();
            text.AppendLine("The slowest addresses of each step:");
            text.AppendLine();
            text.AppendLine("|Processors|Users|Address|Count|p50|p95|Share of all waiting");
            text.AppendLine("|---------:|----:|-------|----:|--:|--:|-------------------:");

            foreach (var x in steps)
            {
                var total = x.Answers.Values.Sum(y => y.Mean * y.Count);

                foreach (var (address, times) in x.Answers.OrderByDescending(y => y.Value.Mean * y.Value.Count).Take(12))
                {
                    text.AppendLine(Invariant($"|{x.Cores}|{x.Users}|`{address}`|{times.Count}|{times.P50:N0} ms|{times.P95:N0} ms|{times.Mean * times.Count / total:P0}"));
                }
            }

            foreach (var x in steps.Where(x => x.Failures.Count > 0))
            {
                text.AppendLine();
                text.AppendLine(Invariant($"Failed with {x.Users} users on {x.Cores} processors:"));
                text.AppendLine();

                foreach (var (reason, count) in x.Failures.OrderByDescending(y => y.Value))
                {
                    text.AppendLine(Invariant($"- {count} x {reason}"));
                }
            }

            Directory.CreateDirectory(options.Output);
            File.WriteAllText(Path.Combine(options.Output, "load.md"), text.ToString());
            File.WriteAllText(Path.Combine(options.Output, "load.json"), JsonSerializer.Serialize(new { options, database = database.Length, startups, steps, bursts }, _json));

            return text.ToString();
        }

        /// <summary>
        /// Formats a text the same way on every machine.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <returns>The formatted text.</returns>
        private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
    }
}
