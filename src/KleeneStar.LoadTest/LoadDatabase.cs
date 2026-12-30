using KleeneStar.Model;
using KleeneStar.Model.Entities;
using KleeneStar.Model.Sqlite;
using KleeneStar.Seeder;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace KleeneStar.LoadTest
{
    /// <summary>
    /// The database of the load test: the demo data of KleeneStar, whose objects are copied with
    /// their values, history, comments, labels and relations until the wanted number is reached.
    /// </summary>
    /// <remarks>
    /// The copies are written by SQL statements derived from the schema, so a new column needs no
    /// change here, and every id, key and age is computed from the number of the copy and the row
    /// it copies: the same options always lead to the same database, dated back from the day it is
    /// generated.
    /// </remarks>
    public static class LoadDatabase
    {
        /// <summary>
        /// The password of the generated accounts.
        /// </summary>
        public const string Password = "load-test-password";

        /// <summary>
        /// The first number of the keys given to the copies, above every key of the demo data.
        /// </summary>
        private const int FirstNumber = 100_000;

        /// <summary>
        /// Returns the user name of a generated account.
        /// </summary>
        /// <param name="index">The number of the account, from zero.</param>
        /// <returns>The user name.</returns>
        public static string UserName(int index) => $"load{index:0000}";

        /// <summary>
        /// Returns the database for the options, generated when no earlier run left it behind.
        /// </summary>
        /// <param name="options">The options.</param>
        /// <returns>The path of the database file.</returns>
        public static async Task<string> PrepareAsync(LoadOptions options)
        {
            Directory.CreateDirectory(options.Data);

            string schema;

            await using (var model = SqliteDbContextFactory.Create("Data Source=:memory:"))
            {
                schema = model.Database.GetMigrations().Last();
            }

            var path = Path.Combine(options.Data, $"load-{schema}-{options.Objects}-{options.Accounts}.db");

            if (File.Exists(path))
            {
                return path;
            }

            var draft = path + ".tmp";
            File.Delete(draft);

            await using (var db = SqliteDbContextFactory.Create($"Data Source={draft};Pooling=False"))
            {
                await db.Database.MigrateAsync();
                await KleeneStarDbSeeder.SeedAsync(db);
                await DemoSeeder.SeedAsync(db);
                await AddAccountsAsync(db, options.Accounts);
            }

            using (var connection = new SqliteConnection($"Data Source={draft};Pooling=False"))
            {
                connection.Open();
                Multiply(connection, options.Objects);
            }

            File.Move(draft, path);

            return path;
        }

        /// <summary>
        /// Adds the accounts of the simulated users, members of every group but the
        /// administrators.
        /// </summary>
        /// <param name="db">The database.</param>
        /// <param name="count">The number of accounts.</param>
        /// <returns>A task that completes when the accounts are stored.</returns>
        private static async Task AddAccountsAsync(KleeneStarDbContext db, int count)
        {
            // one hash serves all of them: its salt is part of it, and computing one per account
            // would take longer than everything else
            var hash = IdentityPassword.Hash(new Identity(), Password);

            for (var index = 0; index < count; index++)
            {
                db.Identities.Add(new Identity
                {
                    Id = new Guid(index + 1, 0, 0x4000, 0x80, 0, 0, 0, 0, 0, 0x10, 0xAD),
                    Name = $"Load User {index:0000}",
                    UserName = UserName(index),
                    Email = $"{UserName(index)}@example.com",
                    PasswordHash = hash,
                    State = IdentityState.Active
                });
            }

            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync
            (
                """
                insert into "IdentityGroupMembership" ("IdentityId", "GroupId")
                select i."Id", g."Id" from "Identity" i cross join "Group" g
                where i."UserName" like 'load%' and g."Name" not in ('Admin', 'Signed-in users', 'Anonymous')
                """
            );
        }

        /// <summary>
        /// Copies the objects of the demo data until the wanted number is reached.
        /// </summary>
        /// <param name="connection">The open database.</param>
        /// <param name="objects">The wanted number of objects.</param>
        private static void Multiply(SqliteConnection connection, int objects)
        {
            Execute(connection, "pragma journal_mode=off; pragma synchronous=off; pragma cache_size=-262144; pragma temp_store=memory; pragma foreign_keys=off;");

            // what is copied: the content objects of the demo workspaces, neither home pages nor
            // the help, numbered so that keys and dates can be computed
            Execute(connection, """
                create temp table "Source" as
                select o."Id" as "Id", o."Guid" as "Guid", w."Key" as "Prefix", row_number() over (order by o."Id") as "Row"
                from "Object" o join "Workspace" w on w."Guid" = o."Workspace"
                where w."Key" <> 'HELP' and not exists (select 1 from "Workspace" h where h."HomeId" = o."Guid");
                create unique index temp."SourceGuid" on "Source" ("Guid");
                create temp table "Person" as
                select row_number() over (order by "Id") - 1 as "Row", "Guid" from "Identity" where "UserName" like 'load%';
                create unique index temp."PersonRow" on "Person" ("Row");
                """);

            var present = Scalar(connection, "select count(*) from \"Object\"");
            var templates = Scalar(connection, "select count(*) from \"Source\"");
            var persons = Scalar(connection, "select count(*) from \"Person\"");
            var missing = Math.Max(0, objects - present);
            var copies = (missing + templates - 1) / templates;

            Execute(connection, $"""
                create temp table "Copy" as
                with recursive n(n) as (select 1 union all select n + 1 from n where n < {Math.Max(1, copies)})
                select n."n" as "N", s."Id" as "Id", s."Guid" as "Guid", s."Row" as "Row",
                    s."Prefix" || '-' || ({FirstNumber} + (n."n" - 1) * {templates} + s."Row") as "Key",
                    printf('%08X-0001-4000-8000-%012X', n."n", s."Id") as "Copy",
                    ((n."n" * 7919 + s."Row" * 104729) % 525600) as "Age"
                from n cross join "Source" s
                where (n."n" - 1) * {templates} + s."Row" <= {missing};
                create index temp."CopyGuid" on "Copy" ("Guid");
                """);

            string Person(string column, int factor) =>
                $"case when t.\"{column}\" is null then null else (select p.\"Guid\" from \"Person\" p where p.\"Row\" = (c.\"N\" * {factor} + c.\"Row\") % {persons}) end";

            CopyRows(connection, "Object", 1, "t.\"Guid\"", new()
            {
                ["Key"] = "c.\"Key\"",
                ["Summary"] = "t.\"Summary\" || ' (' || c.\"N\" || ')'",
                ["Created"] = "strftime('%Y-%m-%d %H:%M:%S', 'now', '-' || (c.\"Age\" + 60) || ' minutes')",
                ["Updated"] = "strftime('%Y-%m-%d %H:%M:%S', 'now', '-' || (c.\"Age\" / 2 + 30) || ' minutes')",
                ["Parent"] = Reference("Parent", "Object", 1),
                ["Creator"] = Person("Creator", 13),
                ["Assignee"] = Person("Assignee", 29),
                ["Updater"] = Person("Updater", 31)
            });
            CopyRows(connection, "Value", 2, "t.\"Object\"", new() { ["Object"] = "c.\"Copy\"" });
            CopyRows(connection, "Commit", 3, "t.\"Object\"", new()
            {
                ["Object"] = "c.\"Copy\"",
                ["ObjectKey"] = "c.\"Key\"",
                ["Parent"] = Reference("Parent", "Commit", 3)
            });
            CopyRows(connection, "Change", 4, "(select k.\"Object\" from \"Commit\" k where k.\"Guid\" = t.\"Commit\")", new()
            {
                ["Commit"] = Reference("Commit", "Commit", 3)
            });
            CopyRows(connection, "Comment", 5, "t.\"Object\"", new()
            {
                ["Object"] = "c.\"Copy\"",
                ["Author"] = Person("Author", 37),
                ["ParentComment"] = Reference("ParentComment", "Comment", 5)
            });
            CopyRows(connection, "ObjectTag", 6, "t.\"Object\"", new() { ["Object"] = "c.\"Copy\"" });

            Execute(connection, """
                insert into "IssuedObjectKey" ("Key", "Created") select "Key", strftime('%Y-%m-%d %H:%M:%S', 'now') from "Copy";
                analyze;
                """);
        }

        /// <summary>
        /// Writes the copies of the rows of a table that belong to the copied objects.
        /// </summary>
        /// <param name="connection">The open database.</param>
        /// <param name="table">The table.</param>
        /// <param name="number">The number that keeps the ids of the table apart from the others.</param>
        /// <param name="owner">The expression naming the object a row <c>t</c> belongs to.</param>
        /// <param name="changed">The columns whose value differs from the copied row, by name.</param>
        private static void CopyRows(SqliteConnection connection, string table, int number, string owner, Dictionary<string, string> changed)
        {
            var columns = new List<string>();

            using (var command = connection.CreateCommand())
            {
                command.CommandText = $"select name from pragma_table_info('{table}') where name <> 'Id'";
                using var reader = command.ExecuteReader();

                while (reader.Read())
                {
                    columns.Add(reader.GetString(0));
                }
            }

            changed["Guid"] = $"printf('%08X-{number:X4}-4000-8000-%012X', c.\"N\", t.\"Id\")";

            if (changed.Keys.Except(columns).FirstOrDefault() is { } unknown)
            {
                throw new InvalidOperationException($"The table {table} has no column {unknown} any more.");
            }

            // the rows are read before the first one is written: the statement reads its own table
            Execute(connection, $"""
                create temp table "Template" as select t.*, {owner} as "Owner$" from main."{table}" t
                where {owner} in (select "Guid" from "Source");
                create index temp."TemplateOwner" on "Template" ("Owner$");
                insert into main."{table}" ({string.Join(", ", columns.Select(x => $"\"{x}\""))})
                select {string.Join(", ", columns.Select(x => changed.GetValueOrDefault(x) ?? $"t.\"{x}\""))}
                from "Copy" c join "Template" t on t."Owner$" = c."Guid" order by c."N", t."Id";
                drop table "Template";
                """);
        }

        /// <summary>
        /// Builds the expression that leads a copied row to the copy of the row it refers to; a
        /// reference to a row that was not copied is left out.
        /// </summary>
        /// <param name="column">The referring column.</param>
        /// <param name="table">The table referred to.</param>
        /// <param name="number">The number of that table.</param>
        /// <returns>The expression.</returns>
        private static string Reference(string column, string table, int number)
        {
            var copied = table == "Object" ? "and r.\"Guid\" in (select \"Guid\" from \"Source\")" : string.Empty;

            return $"(select printf('%08X-{number:X4}-4000-8000-%012X', c.\"N\", r.\"Id\") from main.\"{table}\" r where r.\"Guid\" = t.\"{column}\" {copied})";
        }

        /// <summary>
        /// Runs statements that answer nothing.
        /// </summary>
        /// <param name="connection">The open database.</param>
        /// <param name="sql">The statements.</param>
        private static void Execute(SqliteConnection connection, string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 1800;
            command.ExecuteNonQuery();
        }

        /// <summary>
        /// Reads a number.
        /// </summary>
        /// <param name="connection">The open database.</param>
        /// <param name="sql">The query.</param>
        /// <returns>The number.</returns>
        private static int Scalar(SqliteConnection connection, string sql)
        {
            using var command = connection.CreateCommand();
            command.CommandText = sql;

            return Convert.ToInt32(command.ExecuteScalar());
        }
    }
}
