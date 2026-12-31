using Microsoft.Data.Sqlite;

namespace KleeneStar.LoadTest
{
    /// <summary>
    /// The records the simulated users work with, read from the generated database.
    /// </summary>
    public sealed class LoadScenario
    {
        /// <summary>
        /// The terms the users search for; they occur in the demo data.
        /// </summary>
        private static readonly string[] _terms = ["VPN", "invoice", "backup", "contract", "printer", "release", "approval", "server"];

        private readonly string[] _workspaces;
        private readonly Issue[] _issues;
        private readonly string[] _documents;
        private readonly Dictionary<string, string[]> _classes;
        private readonly Dictionary<(string Workflow, string Status), (string Target, string Name)[]> _transitions;

        /// <summary>
        /// An issue a user opens, with the state it is in.
        /// </summary>
        /// <param name="id">The id.</param>
        /// <param name="key">The key.</param>
        /// <param name="fieldId">The id of its workflow field, or null.</param>
        /// <param name="workflow">The id of its workflow, or null.</param>
        /// <param name="status">The name of its state, or null.</param>
        public sealed class Issue(string id, string key, string fieldId, string workflow, string status)
        {
            /// <summary>
            /// Gets the id.
            /// </summary>
            public string Id => id;

            /// <summary>
            /// Gets the key.
            /// </summary>
            public string Key => key;

            /// <summary>
            /// Gets the id of the workflow field.
            /// </summary>
            public string Field => fieldId;

            /// <summary>
            /// Gets the id of the workflow.
            /// </summary>
            public string Workflow => workflow;

            /// <summary>
            /// Gets or sets the name of the state the issue is in.
            /// </summary>
            public string Status { get; set; } = status;
        }

        /// <summary>
        /// Reads the records.
        /// </summary>
        /// <param name="path">The database file.</param>
        public LoadScenario(string path)
        {
            using var connection = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=False");
            connection.Open();

            _workspaces = [.. Read(connection, """
                select w."Key" from "Workspace" w join "Object" o on o."Workspace" = w."Guid"
                where o."Kind" = 'issue' group by w."Key" having count(*) > 100 order by count(*) desc
                """).Select(x => x[0])];

            // every seventh issue: enough that two users rarely open the same one by chance. The
            // classified ones are left out, a user who may not see one would measure a refusal
            _issues = [.. Read(connection, """
                select o."Guid", o."Key", f."Guid", f."WorkflowId", v."Data"
                from "Object" o
                left join "Field" f on f."Class" = o."Class" and f."WorkflowId" is not null
                left join "Value" v on v."Object" = o."Guid" and v."Field" = f."Guid"
                where o."Kind" = 'issue' and o."Id" % 7 = 0
                    and (o."SecurityLevel" is null or o."SecurityLevel" in (select "Guid" from "SecurityLevel" where "Name" = 'Public'))
                group by o."Guid" order by o."Created" desc
                """).Select(x => new Issue(x[0], x[1], x[2], x[3], x[4]))];

            _documents = [.. Read(connection, """
                select "Key" from "Object" where "Kind" = 'document'
                    and ("SecurityLevel" is null or "SecurityLevel" in (select "Guid" from "SecurityLevel" where "Name" = 'Public'))
                order by "Created" desc
                """).Select(x => x[0])];

            _classes = Read(connection, """
                select w."Key", c."Guid" from "Class" c join "Workspace" w on w."Guid" = c."Workspace"
                where c."Kind" = 'issue' and c."IsAbstract" = 0 and c."State" = 0
                """).GroupBy(x => x[0]).ToDictionary(x => x.Key, x => x.Select(y => y[1]).ToArray());

            // transitions without conditions, validators and forms: the others ask for more than a click
            _transitions = Read(connection, """
                select t."Workflow", s."Name", d."Guid", d."Name"
                from "Transition" t join "Status" s on s."Guid" = t."SourceId" join "Status" d on d."Guid" = t."TargetId"
                where t."ScreenForm" is null and t."GuardExpression" is null and t."ValidatorExpression" is null
                """).GroupBy(x => (x[0], x[1])).ToDictionary(x => x.Key, x => x.Select(y => (y[2], y[3])).ToArray());
        }

        /// <summary>
        /// Picks a workspace; the larger ones are picked more often.
        /// </summary>
        /// <param name="random">The random choice of the user.</param>
        /// <returns>The key.</returns>
        public string Workspace(Random random) => Pick(_workspaces, random);

        /// <summary>
        /// Picks an issue; the recent ones are picked more often.
        /// </summary>
        /// <param name="random">The random choice of the user.</param>
        /// <returns>The issue.</returns>
        public Issue AnyIssue(Random random) => Pick(_issues, random);

        /// <summary>
        /// Picks a document; the recent ones are picked more often.
        /// </summary>
        /// <param name="random">The random choice of the user.</param>
        /// <returns>The key.</returns>
        public string Document(Random random) => Pick(_documents, random);

        /// <summary>
        /// Picks a search term.
        /// </summary>
        /// <param name="random">The random choice of the user.</param>
        /// <returns>The term.</returns>
        public static string Term(Random random) => _terms[random.Next(_terms.Length)];

        /// <summary>
        /// Picks a class new issues of a workspace are created in.
        /// </summary>
        /// <param name="workspace">The key of the workspace.</param>
        /// <param name="random">The random choice of the user.</param>
        /// <returns>The id of the class.</returns>
        public string Class(string workspace, Random random)
        {
            var classes = _classes[workspace];

            return classes[random.Next(classes.Length)];
        }

        /// <summary>
        /// Picks a state an issue can move to.
        /// </summary>
        /// <param name="issue">The issue.</param>
        /// <param name="random">The random choice of the user.</param>
        /// <returns>The id and the name of the state, or null when no plain transition leaves the present one.</returns>
        public (string Target, string Name)? Transition(Issue issue, Random random)
        {
            return issue.Field is not null && issue.Status is not null
                && _transitions.TryGetValue((issue.Workflow, issue.Status), out var targets)
                    ? targets[random.Next(targets.Length)]
                    : null;
        }

        /// <summary>
        /// Picks an entry of a list, the first ones more often.
        /// </summary>
        /// <typeparam name="T">The type of the entries.</typeparam>
        /// <param name="entries">The list.</param>
        /// <param name="random">The random choice of the user.</param>
        /// <returns>The entry.</returns>
        private static T Pick<T>(T[] entries, Random random)
        {
            var position = random.NextDouble();

            return entries[(int)(position * position * entries.Length)];
        }

        /// <summary>
        /// Reads the rows of a query as texts.
        /// </summary>
        /// <param name="connection">The open database.</param>
        /// <param name="sql">The query.</param>
        /// <returns>The rows.</returns>
        private static List<string[]> Read(SqliteConnection connection, string sql)
        {
            var rows = new List<string[]>();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            using var reader = command.ExecuteReader();

            while (reader.Read())
            {
                rows.Add([.. Enumerable.Range(0, reader.FieldCount).Select(x => reader.IsDBNull(x) ? null : reader.GetString(x))]);
            }

            return rows;
        }
    }
}
