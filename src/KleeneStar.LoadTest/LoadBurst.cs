namespace KleeneStar.LoadTest
{
    /// <summary>
    /// What happened when many users changed something at the same moment: the same change, on the
    /// same workspace or the same issue, asked for by all of them at once and repeated in rounds.
    /// It is the worst case for SQLite, which admits one writer at a time.
    /// </summary>
    public sealed record LoadBurst
    {
        /// <summary>
        /// The changes, one after the other.
        /// </summary>
        public static readonly string[] Changes = ["create", "comment", "edit"];

        /// <summary>
        /// The number of users who write at the same moment.
        /// </summary>
        public const int Writers = 25;

        /// <summary>
        /// The number of times they do.
        /// </summary>
        public const int Rounds = 4;

        /// <summary>
        /// Gets the number of processors of the host.
        /// </summary>
        public int Cores { get; init; }

        /// <summary>
        /// Gets what all of them did.
        /// </summary>
        public string Change { get; init; }

        /// <summary>
        /// Gets how long the writers waited.
        /// </summary>
        public LoadStep.Times Times { get; init; }

        /// <summary>
        /// Gets how many writes gave up on the locked database.
        /// </summary>
        public int Busy { get; init; }

        /// <summary>
        /// Gets how many writes met a value that was given out twice.
        /// </summary>
        public int Duplicates { get; init; }

        /// <summary>
        /// Gets the refused writes, by reason.
        /// </summary>
        public IReadOnlyDictionary<string, int> Failures { get; init; }
    }
}
