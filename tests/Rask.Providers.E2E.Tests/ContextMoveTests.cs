using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace Rask.Providers.E2E.Tests;

/// <summary>
/// An app that kept a context of its own moves to <see cref="RaskAppDbContext"/> (docs/data.md, "Moving an app's own
/// context to RaskAppDbContext"): its migrations keep their ids, and only their <c>[DbContext]</c> attribute — and the
/// snapshot's — names the new context. <c>__EFMigrationsHistory</c> has no column for the context, so a database the
/// old context migrated is, to <see cref="RaskAppDbContext"/>, migrated up to the same migration: nothing runs again,
/// no row is lost, and the next migration — the one <c>rask db add</c> writes after the move — is applied after it.
/// </summary>
/// <remarks>
/// In an app the moved migration is the same file with its attribute changed. Here the before and the after live in
/// one assembly, so the after is a second class with the same id. The model check RaskApp's start makes
/// (<c>HasPendingModelChanges</c>) is not this test's: <see cref="RaskAppDbContext"/> here maps every aggregate of
/// this assembly, which no snapshot of the ledger describes, so the moved context ignores EF's warning for it.
/// </remarks>
internal static class ContextMoveScenario
{
    internal const string Kept = "kept across the move";

    /// <summary>The assembly the app's migrations are in: RaskApp points RaskAppDbContext at the app's own.</summary>
    internal static string Migrations => typeof(LedgerLine).Assembly.GetName().Name!;

    internal static string DatabaseName() => $"rask_move_{Guid.NewGuid():N}";

    internal static async Task<ContextMove> RunAsync(Action<DbContextOptionsBuilder> provider)
    {
        var cancellation = TestContext.Current.CancellationToken;

        // Before: the app's own context makes its table, and a row is written to it.
        var before = new DbContextOptionsBuilder<LedgerContext>();
        provider(before);
        await using (var own = new LedgerContext(before.Options))
        {
            await own.Database.MigrateAsync(cancellation);
            await own.Database.ExecuteSqlAsync(
                $"""INSERT INTO "LedgerLines" ("Id", "Title") VALUES ({Guid.NewGuid()}, {Kept})""", cancellation);
        }

        // After: the same database, opened by RaskAppDbContext over the migrations attributed to it.
        var after = new DbContextOptionsBuilder<RaskAppDbContext>();
        provider(after);
        after.ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning));
        await using var moved = new RaskAppDbContext(after.Options);
        var pending = (await moved.Database.GetPendingMigrationsAsync(cancellation)).ToList();
        var snapshot = moved.GetService<IMigrationsAssembly>().ModelSnapshot?.GetType();
        await moved.Database.MigrateAsync(cancellation);

        var history = await moved.Database
            .SqlQueryRaw<string>("""SELECT "MigrationId" AS "Value" FROM "__EFMigrationsHistory" ORDER BY "MigrationId" """)
            .ToListAsync(cancellation);
        var titles = await moved.Database
            .SqlQueryRaw<string>("""SELECT "Title" AS "Value" FROM "LedgerLines" WHERE "Note" IS NULL""")
            .ToListAsync(cancellation);
        return new ContextMove(pending, snapshot, history, titles);
    }

    /// <summary>Drops the scenario's database, which is always one of ours by name.</summary>
    internal static async Task DropAsync(Action<DbContextOptionsBuilder> provider)
    {
        var options = new DbContextOptionsBuilder<LedgerContext>();
        provider(options);
        await using var db = new LedgerContext(options.Options);
        await db.Database.EnsureDeletedAsync();
    }
}

/// <summary>What the moved context saw and left: pending before it migrated, its snapshot, the history, the rows.</summary>
internal sealed record ContextMove(
    IReadOnlyList<string> Pending, Type? Snapshot, IReadOnlyList<string> History, IReadOnlyList<string> Titles);

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerContextMoveTests : IAsyncDisposable
{
    private readonly string _connection = SqlServer.Available
        ? SqlServer.Database(ContextMoveScenario.DatabaseName())
        : "";

    [Fact]
    public async Task A_context_moved_to_RaskAppDbContext_keeps_its_history_and_rows_and_applies_only_the_next_migration()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);

        var moved = await ContextMoveScenario.RunAsync(Provider);

        Assert.Equal([AddLedgerNotes.Id], moved.Pending);
        Assert.Equal(typeof(MovedLedgerSnapshot), moved.Snapshot);
        Assert.Equal([CreateLedgerLines.Id, AddLedgerNotes.Id], moved.History);
        Assert.Equal([ContextMoveScenario.Kept], moved.Titles);
    }

    public async ValueTask DisposeAsync()
    {
        if (SqlServer.Available)
        {
            await ContextMoveScenario.DropAsync(Provider);
        }
    }

    private void Provider(DbContextOptionsBuilder o) =>
        o.UseSqlServer(_connection, s => s.MigrationsAssembly(ContextMoveScenario.Migrations));
}

[Collection(PostgresCollection.Name)]
public sealed class PostgresContextMoveTests : IAsyncDisposable
{
    private readonly string _connection = Postgres.Available
        ? new NpgsqlConnectionStringBuilder(Postgres.Required) { Database = ContextMoveScenario.DatabaseName() }.ConnectionString
        : "";

    [Fact]
    public async Task A_context_moved_to_RaskAppDbContext_keeps_its_history_and_rows_and_applies_only_the_next_migration()
    {
        Assert.SkipUnless(Postgres.Available, Postgres.SkipReason);

        var moved = await ContextMoveScenario.RunAsync(Provider);

        Assert.Equal([AddLedgerNotes.Id], moved.Pending);
        Assert.Equal(typeof(MovedLedgerSnapshot), moved.Snapshot);
        Assert.Equal([CreateLedgerLines.Id, AddLedgerNotes.Id], moved.History);
        Assert.Equal([ContextMoveScenario.Kept], moved.Titles);
    }

    public async ValueTask DisposeAsync()
    {
        if (Postgres.Available)
        {
            await ContextMoveScenario.DropAsync(Provider);
        }
    }

    private void Provider(DbContextOptionsBuilder o) =>
        o.UseNpgsql(_connection, s => s.MigrationsAssembly(ContextMoveScenario.Migrations));
}

/// <summary>A row of the ledger the app kept before the move.</summary>
public sealed class LedgerLine
{
    public Guid Id { get; set; }

    public string Title { get; set; } = "";
}

/// <summary>The app's own context, before the move: what <c>TaDomain</c> or <c>EszafDomainContext</c> was.</summary>
public sealed class LedgerContext(DbContextOptions<LedgerContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<LedgerLine>().ToTable("LedgerLines");
}

[DbContext(typeof(LedgerContext))]
[Migration(Id)]
public sealed class CreateLedgerLines : Migration
{
    public const string Id = "20261208000000_CreateLedgerLines";

    internal static void Make(MigrationBuilder migrationBuilder) =>
        migrationBuilder.CreateTable(
            name: "LedgerLines",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                Title = table.Column<string>(nullable: false),
            },
            constraints: table => table.PrimaryKey("PK_LedgerLines", x => x.Id));

    protected override void Up(MigrationBuilder migrationBuilder) => Make(migrationBuilder);
}

[DbContext(typeof(LedgerContext))]
public sealed class LedgerContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder) => MovedLedgerSnapshot.Ledger(modelBuilder);
}

/// <summary>The same migration after the move: the same id, its attribute naming <see cref="RaskAppDbContext"/>.</summary>
[DbContext(typeof(RaskAppDbContext))]
[Migration(CreateLedgerLines.Id)]
public sealed class MovedCreateLedgerLines : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => CreateLedgerLines.Make(migrationBuilder);
}

/// <summary>The first migration written after the move, as <c>rask db add</c> attributes it.</summary>
[DbContext(typeof(RaskAppDbContext))]
[Migration(Id)]
public sealed class AddLedgerNotes : Migration
{
    public const string Id = "20261208000100_AddLedgerNotes";

    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(name: "Note", table: "LedgerLines", nullable: true);
}

/// <summary>The app's snapshot after the move: found by its attribute, so the next migration is diffed against it.</summary>
[DbContext(typeof(RaskAppDbContext))]
public sealed class MovedLedgerSnapshot : ModelSnapshot
{
    internal static void Ledger(ModelBuilder modelBuilder)
    {
        modelBuilder.HasAnnotation("ProductVersion", "10.0.13");
        modelBuilder.Entity("Rask.Providers.E2E.Tests.LedgerLine", b =>
        {
            b.Property<Guid>("Id").ValueGeneratedOnAdd();
            b.Property<string>("Title").IsRequired();
            b.HasKey("Id");
            b.ToTable("LedgerLines");
        });
    }

    protected override void BuildModel(ModelBuilder modelBuilder) => Ledger(modelBuilder);
}
