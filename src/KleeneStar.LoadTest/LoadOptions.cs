using System.Globalization;

namespace KleeneStar.LoadTest
{
    /// <summary>
    /// What a run of the load test measures. Every value has a default: a run without arguments
    /// measures the largest database with the settings the host ships with.
    /// </summary>
    public sealed class LoadOptions
    {
        /// <summary>
        /// Gets the number of objects the database holds.
        /// </summary>
        public int Objects { get; private set; } = 50_000;

        /// <summary>
        /// Gets the number of accounts the database holds beside those of the demo data.
        /// </summary>
        public int Accounts { get; private set; } = 500;

        /// <summary>
        /// Gets the numbers of simultaneous users, measured one after the other.
        /// </summary>
        public int[] Users { get; private set; } = [25, 50, 100, 150, 200];

        /// <summary>
        /// Gets the numbers of processors the host is confined to, measured one after the other.
        /// </summary>
        public int[] Cores { get; private set; } = [2, 4, 6];

        /// <summary>
        /// Gets how long each step is measured, in seconds.
        /// </summary>
        public int Seconds { get; private set; } = 60;

        /// <summary>
        /// Gets how long the users of a step work before the measurement begins, in seconds.
        /// </summary>
        public int Warmup { get; private set; } = 20;

        /// <summary>
        /// Gets the mean time a user looks at a page before the next step, in seconds.
        /// </summary>
        public double Think { get; private set; } = 15;

        /// <summary>
        /// Gets the seed of every random choice.
        /// </summary>
        public int Seed { get; private set; } = 4711;

        /// <summary>
        /// Gets the value of the host's <c>Kestrel:MaxConcurrentConnections</c>, or null for the
        /// one its settings ship with.
        /// </summary>
        public int? Connections { get; private set; }

        /// <summary>
        /// Gets the limit of the host's managed heap in megabytes, or null for none.
        /// </summary>
        public int? Heap { get; private set; }

        /// <summary>
        /// Gets the directory the generated database is kept in for the next run.
        /// </summary>
        public string Data { get; private set; } = Path.Combine(Path.GetTempPath(), "kleenestar-load");

        /// <summary>
        /// Gets the directory the report is written to.
        /// </summary>
        public string Output { get; private set; } = Path.Combine(Environment.CurrentDirectory, "load-report");

        /// <summary>
        /// Reads the options from the command line.
        /// </summary>
        /// <param name="args">The arguments, each a name followed by its value.</param>
        /// <returns>The options.</returns>
        /// <exception cref="ArgumentException">An argument is unknown or has no usable value.</exception>
        public static LoadOptions Parse(string[] args)
        {
            var options = new LoadOptions();

            for (var index = 0; index < args.Length; index += 2)
            {
                var name = args[index];
                var value = index + 1 < args.Length ? args[index + 1] : throw new ArgumentException($"{name} needs a value.");

                switch (name)
                {
                    case "--objects": options.Objects = Number(name, value); break;
                    case "--accounts": options.Accounts = Number(name, value); break;
                    case "--users": options.Users = Numbers(name, value); break;
                    case "--cores": options.Cores = Numbers(name, value); break;
                    case "--seconds": options.Seconds = Number(name, value); break;
                    case "--warmup": options.Warmup = Number(name, value); break;
                    case "--think": options.Think = Number(name, value); break;
                    case "--seed": options.Seed = Number(name, value); break;
                    case "--connections": options.Connections = Number(name, value); break;
                    case "--heap": options.Heap = Number(name, value); break;
                    case "--data": options.Data = Path.GetFullPath(value); break;
                    case "--out": options.Output = Path.GetFullPath(value); break;
                    default: throw new ArgumentException($"Unknown argument {name}.");
                }
            }

            if (options.Users.Max() > options.Accounts)
            {
                throw new ArgumentException("Every simultaneous user needs an account of its own: raise --accounts.");
            }

            return options;
        }

        /// <summary>
        /// Reads a positive number.
        /// </summary>
        /// <param name="name">The argument.</param>
        /// <param name="value">Its value.</param>
        /// <returns>The number.</returns>
        private static int Number(string name, string value)
        {
            return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
                ? number
                : throw new ArgumentException($"{name} needs a positive number, not '{value}'.");
        }

        /// <summary>
        /// Reads positive numbers separated by commas.
        /// </summary>
        /// <param name="name">The argument.</param>
        /// <param name="value">Its value.</param>
        /// <returns>The numbers.</returns>
        private static int[] Numbers(string name, string value)
        {
            return [.. value.Split(',').Select(x => Number(name, x.Trim()))];
        }
    }
}
