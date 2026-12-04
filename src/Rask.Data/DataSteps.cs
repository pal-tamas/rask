using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     Runs the data steps (<see cref="DataMigrationExtensions.Data" />) of every applied migration whose steps have not
///     run yet, in migration order, once the schema is up to date — and records each, so it runs once.
/// </summary>
/// <remarks>
///     <para>
///         After the schema rather than between its migrations: a step is C# over the model the app has now, which only
///         the fully migrated schema matches. A migration's steps are found by building its <c>Up</c>, as EF Core does to
///         apply it; a database whose migrations declare none is never touched by this — not even the record's table is made.
///     </para>
///     <para>
///         The record is a table of Rask's beside EF Core's history, <c>__RaskDataSteps</c>, made by the first migration
///         run that has a step to record, and read by every later one: a migration applied by <c>dotnet ef</c>, which runs
///         no C#, has its steps run the next time the app migrates.
///     </para>
/// </remarks>
internal static class DataSteps
{
    /// <summary>The table each migration whose steps have run is recorded in.</summary>
    internal const string Table = "__RaskDataSteps";

    private const string Column = "MigrationId";

    private const string SqliteTableCount = $"SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '{Table}'";

    private const string CatalogTableCount = $"SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_NAME = '{Table}'";

    /// <summary>Runs the steps not yet run of the migrations applied to <paramref name="db" />'s database.</summary>
    /// <param name="db">The migrated context; its connection records each migration whose steps ran.</param>
    /// <param name="cancellationToken">Cancels between steps.</param>
    /// <returns>The ids of the migrations whose steps ran, in order.</returns>
    internal static async Task<IReadOnlyList<string>> RunPendingAsync(DbContext db, CancellationToken cancellationToken)
    {
        var declared = Declared(db);
        if (declared.Count == 0)
        {
            return [];
        }

        var applied = (await db.Database.GetAppliedMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        var due = declared.Where(m => applied.Contains(m.Id)).ToList();
        if (due.Count == 0)
        {
            return [];
        }

        var sql = db.GetService<ISqlGenerationHelper>();
        await db.Database.ExecuteSqlRawAsync(CreateTable(db.Database.ProviderName, sql), cancellationToken).ConfigureAwait(false);
        // One instance at a time, under the lock EF Core migrates under: a second instance starting beside this one waits,
        // then reads every step this one finished as done.
        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var turn = await db.GetService<IHistoryRepository>().AcquireDatabaseLockAsync(cancellationToken).ConfigureAwait(false);
            await using (turn.ConfigureAwait(false))
            {
                var done = await DoneAsync(db, sql, cancellationToken).ConfigureAwait(false);
                var ran = new List<string>();
                foreach (var (id, steps) in due.Where(m => !done.Contains(m.Id)))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    await RunAndRecordAsync(db, sql, id, steps, cancellationToken).ConfigureAwait(false);
                    ran.Add(id);
                }

                return ran;
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     The applied migrations whose steps have not run yet, in migration order — what an app that only checks its
    ///     database at start refuses over, and <c>rask db pending</c> lists so a deploy runs them. Reads; never writes.
    /// </summary>
    /// <param name="db">The context whose database is read.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The ids of the migrations whose steps are due.</returns>
    internal static async Task<IReadOnlyList<string>> PendingAsync(DbContext db, CancellationToken cancellationToken)
    {
        var declared = Declared(db);
        if (declared.Count == 0)
        {
            return [];
        }

        var applied = (await db.Database.GetAppliedMigrationsAsync(cancellationToken).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        var due = declared.Where(m => applied.Contains(m.Id)).Select(m => m.Id).ToList();
        if (due.Count == 0)
        {
            return [];
        }

        var done = await TableExistsAsync(db, cancellationToken).ConfigureAwait(false)
            ? await DoneAsync(db, db.GetService<ISqlGenerationHelper>(), cancellationToken).ConfigureAwait(false)
            : [];
        return [.. due.Where(id => !done.Contains(id))];
    }

    // Whether the record's table is there yet: the first migration run with a step makes it.
    private static async Task<bool> TableExistsAsync(DbContext db, CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var command = db.Database.GetDbConnection().CreateCommand();
            await using (command.ConfigureAwait(false))
            {
                // SQLite keeps its own catalog; SQL Server, PostgreSQL and every other provider have the standard one,
                // where PostgreSQL keeps the quoted name's case as it was made. The name is Rask's own constant.
                command.CommandText = string.Equals(db.Database.ProviderName, ProviderNames.Sqlite, StringComparison.Ordinal)
                    ? SqliteTableCount
                    : CatalogTableCount;
                var count = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
                return Convert.ToInt64(count, CultureInfo.InvariantCulture) > 0;
            }
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    private static async Task<HashSet<string>> DoneAsync(DbContext db, ISqlGenerationHelper sql, CancellationToken cancellationToken)
    {
        var done = new HashSet<string>(StringComparer.Ordinal);
        await foreach (var id in StoredText.Read(db, $"SELECT {sql.DelimitIdentifier(Column)} FROM {sql.DelimitIdentifier(Table)}", cancellationToken)
                           .ConfigureAwait(false))
        {
            done.Add(id);
        }

        return done;
    }

    // A migration's steps and the row that records them commit together, in one Db.Transaction the steps' own writes join:
    // a step that fails rolls back what it wrote and leaves the migration unrecorded, and a crash can never leave a finished
    // step unrecorded to run again. Without the model surface on this database the steps' writes cannot join one
    // transaction, so the row is written after them, as before.
    private static async Task RunAndRecordAsync(
        DbContext db, ISqlGenerationHelper sql, string id, List<Func<Task>> steps, CancellationToken cancellationToken)
    {
#pragma warning disable EF1002, S2077 // the names are Rask's own constants, quoted by the provider; the id goes as a parameter
        var insert = $"INSERT INTO {sql.DelimitIdentifier(Table)} ({sql.DelimitIdentifier(Column)}) VALUES ({{0}})";
        if (!OnTheModelSurface(db))
        {
            await RunStepsAsync(steps).ConfigureAwait(false);
            await db.Database.ExecuteSqlRawAsync(insert, [id], cancellationToken).ConfigureAwait(false);
            return;
        }

        await Db.Transaction(
            async () =>
            {
                await RunStepsAsync(steps).ConfigureAwait(false);
                var record = Db.CreateContext();
                await using (record.ConfigureAwait(false))
                {
                    await record.Database.ExecuteSqlRawAsync(insert, [id], cancellationToken).ConfigureAwait(false);
                }
            },
            manyAggregates: $"The data steps of {id} are one change of the data, recorded as run in the same transaction",
            cancellationToken: cancellationToken).ConfigureAwait(false);
#pragma warning restore EF1002, S2077
    }

    // A migration is the whole database's: every tenant's rows, as a step's UpdateEach means them.
    private static async Task RunStepsAsync(List<Func<Task>> steps)
    {
        using (Tenant.Across())
        {
            foreach (var step in steps)
            {
                await step().ConfigureAwait(false);
            }
        }
    }

    // Whether the model surface (Db) writes to this context's database, so a step's writes can join one transaction.
    private static bool OnTheModelSurface(DbContext db)
    {
        if (!Db.HasContext)
        {
            return false;
        }

        using var surface = Db.CreateOwnContext();
        return string.Equals(surface.Database.GetConnectionString(), db.Database.GetConnectionString(), StringComparison.Ordinal);
    }

    // Each migration of the context's assembly that declares a step, in the order they apply.
    private static List<(string Id, List<Func<Task>> Steps)> Declared(DbContext db)
    {
        var migrations = db.GetService<IMigrationsAssembly>();
        var provider = db.Database.ProviderName ?? "";
        var declared = new List<(string, List<Func<Task>>)>();
        foreach (var (id, type) in migrations.Migrations)
        {
            var steps = migrations.CreateMigration(type, provider).UpOperations.Select(DataStep.Of).OfType<Func<Task>>().ToList();
            if (steps.Count > 0)
            {
                declared.Add((id, steps));
            }
        }

        return declared;
    }

    // Made when missing, in each provider's own words for that.
    private static string CreateTable(string? provider, ISqlGenerationHelper sql)
    {
        var table = sql.DelimitIdentifier(Table);
        var column = sql.DelimitIdentifier(Column);
        return string.Equals(provider, ProviderNames.SqlServer, StringComparison.Ordinal)
            ? $"IF OBJECT_ID(N'{Table}') IS NULL CREATE TABLE {table} ({column} nvarchar(150) NOT NULL PRIMARY KEY);"
            : $"CREATE TABLE IF NOT EXISTS {table} ({column} varchar(150) NOT NULL PRIMARY KEY);";
    }
}
