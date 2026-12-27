using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Providers.E2E.Tests;

/// <summary>A crate as the release before wrote it: a label, a note it no longer keeps.</summary>
public sealed class RetiringCrateRow
{
    public Guid Id { get; set; }

    public string Label { get; set; } = "";

    public string Note { get; set; } = "";

    public int Version { get; set; } = 1;
}

/// <summary>A table the release before had and this one does not.</summary>
public sealed class RetiringTagRow
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";
}

/// <summary>
///     The crate now: its label kept in a column of another name, no note, no tags. The label may be empty: the column it
///     moves to is added beside the release before, which does not write it — and a SQLite table rebuilt in the same
///     migration keeps no default for a NOT NULL column it adds.
/// </summary>
public sealed class RetiringCrate : Aggregate<Guid>
{
    private RetiringCrate() { } // EF materialization

    public string? Label { get; private set; }

    internal static RetiringCrate Labelled(string label) => new() { Label = label };
}

/// <summary>The release before.</summary>
public sealed class RetiringBeforeContext(DbContextOptions<RetiringBeforeContext> options) : DbContext(options)
{
    public const string Schema = "rask_retirement";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) => ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<RetiringCrateRow>(b =>
        {
            b.ToTable("retiring_crates");
            b.Property(r => r.Label).HasColumnName("label");
            b.Property(r => r.Note).HasColumnName("note");
        });
        modelBuilder.Entity<RetiringTagRow>().ToTable("retiring_tags");
        modelBuilder.ApplyRaskConventions();
    }
}

/// <summary>This release, scaffolding its first migration over the release before's snapshot.</summary>
public sealed class RetiringStepOneContext(DbContextOptions<RetiringStepOneContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) => ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) => RetiringModel.Map(modelBuilder, Database.IsSqlite());
}

/// <summary>This release, running on the first migration's snapshot and scaffolding the next.</summary>
public sealed class RetiringStepTwoContext(DbContextOptions<RetiringStepTwoContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) => ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) => RetiringModel.Map(modelBuilder, Database.IsSqlite());
}

internal static class RetiringModel
{
    public static void Map(ModelBuilder modelBuilder, bool sqlite)
    {
        modelBuilder.HasDefaultSchema(sqlite ? null : RetiringBeforeContext.Schema);
        modelBuilder.Entity<RetiringCrate>(b =>
        {
            b.ToTable("retiring_crates");
            b.Property(c => c.Label).HasColumnName("title");
        });
        modelBuilder.ApplyRaskConventions();
    }
}

/// <summary>
///     Expand/contract by itself, on every provider: a column, a renamed column and a table the model stopped mapping are
///     kept, nullable, by the first migration scaffolded after — so the release before still writes them while both run — and
///     dropped by the next; and the two applied in one run are refused, naming what to deploy first.
/// </summary>
/// <param name="leg">The provider.</param>
public abstract class RetirementMigrationTests(ProviderLeg leg) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (leg.Available)
        {
            await using var db = Before();
            await leg.Recreate(db);
        }
    }

    public async ValueTask DisposeAsync()
    {
        RetiredColumns.SnapshotInFlow.Value = null;
        if (leg.Available)
        {
            await using var db = Before();
            await leg.Drop(db);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task The_first_scaffold_keeps_what_left_the_model_nullable_and_the_next_drops_it_with_both_releases_writing_between()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await SeedAsync();
        var (one, two) = await ScaffoldBothAsync();

        await RunAsync(one.Operations, one.Model);
        await using (var old = Before())
        {
            old.Add(new RetiringCrateRow { Id = Guid.NewGuid(), Label = "written by the release before", Note = "still written" });
            await old.SaveChangesAsync(Ct);
        }
        await using (var now = StepTwo())
        {
            now.Add(RetiringCrate.Labelled("written by this release"));
            await now.SaveChangesAsync(Ct);
        }
        var pending = await PendingAsync(one.Model, two.Model);
        await RunAsync(two.Operations, two.Model);
        await using var after = StepTwo();
        var labels = await after.Set<RetiringCrate>().AsNoTracking().Select(static c => c.Label ?? "").ToListAsync(Ct);

        Assert.DoesNotContain(one.Operations, static o => o is DropColumnOperation or DropTableOperation or RenameColumnOperation);
        Assert.Contains(one.Operations, static o => o is AddColumnOperation { Name: "title" });
        Assert.Contains(one.Operations, static o => o is SqlOperation { Sql: var sql } && sql.StartsWith("UPDATE ", StringComparison.Ordinal) && sql.Contains("title", StringComparison.Ordinal));
        Assert.Contains(two.Operations, static o => o is DropColumnOperation { Name: "label" });
        Assert.Contains(two.Operations, static o => o is DropColumnOperation { Name: "note" });
        Assert.Contains(two.Operations, static o => o is DropTableOperation { Name: "retiring_tags" });
        Assert.False(pending);
        Assert.Contains("copied by the first migration", labels);
        Assert.Contains("written by this release", labels);
    }

    [Fact]
    public async Task The_two_migrations_applied_in_one_run_are_refused_saying_to_deploy_the_first_on_its_own()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await SeedAsync();
        var (one, two) = await ScaffoldBothAsync();

        await using var run = StepTwo();
        await run.Database.OpenConnectionAsync(Ct);
        await ExecuteAsync(run, one.Operations, one.Model);
        var refused = await Record.ExceptionAsync(() => ExecuteAsync(run, two.Operations, two.Model));

        Assert.NotNull(refused);
        Assert.Contains("ran in this same run", refused.ToString(), StringComparison.Ordinal);
        Assert.Contains("Deploy the migration that retired it first", refused.ToString(), StringComparison.Ordinal);
    }

    private async Task SeedAsync()
    {
        await using var db = Before();
        db.Add(new RetiringCrateRow { Id = Guid.NewGuid(), Label = "copied by the first migration", Note = "kept until the next" });
        db.Add(new RetiringTagRow { Id = Guid.NewGuid(), Name = "fragile" });
        await db.SaveChangesAsync(Ct);
    }

    // The two scaffolds: the first over the release before's model, the second over the first's.
    private async Task<(Scaffold One, Scaffold Two)> ScaffoldBothAsync()
    {
        IModel before;
        await using (var old = Before())
        {
            before = old.GetService<IDesignTimeModel>().Model;
        }

        RetiredColumns.SnapshotInFlow.Value = before;
        Scaffold one;
        await using (var first = StepOne())
        {
            one = Scaffolded(first, before);
        }

        RetiredColumns.SnapshotInFlow.Value = one.Model;
        await using var second = StepTwo();
        return (one, Scaffolded(second, one.Model));
    }

    private static Scaffold Scaffolded(DbContext context, IModel snapshot)
    {
        var model = context.GetService<IDesignTimeModel>().Model;
        return new Scaffold(model, context.GetService<IMigrationsModelDiffer>().GetDifferences(snapshot.GetRelationalModel(), model.GetRelationalModel()));
    }

    private async Task<bool> PendingAsync(IModel snapshot, IModel model)
    {
        await using var context = StepTwo();
        return context.GetService<IMigrationsModelDiffer>().HasDifferences(snapshot.GetRelationalModel(), model.GetRelationalModel());
    }

    // A deploy of its own: a connection of its own, so nothing of the run before is in its session.
    private async Task RunAsync(IReadOnlyList<MigrationOperation> operations, IModel model)
    {
        await using var context = StepTwo();
        await ExecuteAsync(context, operations, model);
        if (context.Database.GetDbConnection() is SqliteConnection sqlite)
        {
            // A pooled SQLite connection keeps its temporary tables: a deploy is a process of its own.
            SqliteConnection.ClearPool(sqlite);
        }
    }

    private static async Task ExecuteAsync(DbContext context, IReadOnlyList<MigrationOperation> operations, IModel model)
    {
        var commands = context.GetService<IMigrationsSqlGenerator>().Generate(operations, model);
        await context.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(commands, context.GetService<IRelationalConnection>(), Ct);
    }

    private RetiringBeforeContext Before() => leg.Open<RetiringBeforeContext>(static o => new RetiringBeforeContext(o));

    private RetiringStepOneContext StepOne() => leg.Open<RetiringStepOneContext>(static o => new RetiringStepOneContext(o));

    private RetiringStepTwoContext StepTwo() => leg.Open<RetiringStepTwoContext>(static o => new RetiringStepTwoContext(o));

    private sealed record Scaffold(IModel Model, IReadOnlyList<MigrationOperation> Operations);
}

public sealed class SqliteRetirementMigrationTests() : RetirementMigrationTests(ProviderLeg.Sqlite("retirement"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerRetirementMigrationTests() : RetirementMigrationTests(ProviderLeg.SqlServer("rask_e2e_retirement"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresRetirementMigrationTests() : RetirementMigrationTests(ProviderLeg.Postgres(RetiringBeforeContext.Schema));
