using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Providers.E2E.Tests;

/// <summary>When a card is lent: from a day, to the day it is given back (that day no longer its), or open.</summary>
public sealed record LeasePeriod(DateOnly From, DateOnly? To);

/// <summary>A fuel card lent to a driver for a while — TA's chips: one code is one holder's at a time.</summary>
public sealed class CardLease
{
    public int Id { get; set; }

    public string Code { get; set; } = "";

    public string Note { get; set; } = "";

    public required LeasePeriod Period { get; set; }
}

/// <summary>The app before: the leases' periods are a plain value object, with no rule yet.</summary>
public sealed class LeaseBeforeContext(DbContextOptions<LeaseBeforeContext> options) : DbContext(options)
{
    public const string Schema = "rask_exclusive_migration";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) => LeaseTables.Map(modelBuilder, Database.IsNpgsql());
}

/// <summary>The app after: the same columns, now the period says <c>Exclusive&lt;CardCode&gt;</c>.</summary>
public sealed class LeaseAfterContext(DbContextOptions<LeaseAfterContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var lease = LeaseTables.Map(modelBuilder, Database.IsNpgsql());
        // What the generated model does for `LeasePeriod : Range(From, To), Exclusive<CardCode>`.
        ExclusiveRanges.Declare(lease, nameof(CardLease.Period), tenant: false, by: [], values: [nameof(CardLease.Code)], rows: null, condition: null);
    }
}

internal static class LeaseTables
{
    internal static EntityTypeBuilder<CardLease> Map(ModelBuilder modelBuilder, bool postgres)
    {
        if (postgres)
        {
            modelBuilder.HasDefaultSchema(LeaseBeforeContext.Schema);
        }

        var lease = modelBuilder.Entity<CardLease>();
        lease.Property(l => l.Id).ValueGeneratedNever();
        lease.Property(l => l.Code).HasMaxLength(20);
        lease.ComplexProperty(l => l.Period);
        return lease;
    }
}

/// <summary>
///     A range that comes to say <c>Exclusive&lt;…&gt;</c> over a table that already holds rows, on every provider — what a
///     migration does with overlaps that stood before it, and two rows of one key and one start above all: TA keeps 27 such
///     pairs as the owner's exceptions. SQL Server's and SQLite's triggers ask only the rows a save writes, so the pair
///     stands, an edit of another of its columns goes through, and moving its range, or a new row onto it, is refused.
///     PostgreSQL's exclusion constraint is over every row: it cannot be added while the pair is there, so the migration
///     stops and the rows are as they were. Once the rule holds, a second row of one key and one start is refused
///     everywhere.
/// </summary>
/// <param name="leg">The provider.</param>
/// <param name="holdsWhatStood">Whether the provider's rule lets an overlap that stood before it stand.</param>
public abstract class ExclusiveMigrationTests(ProviderLeg leg, bool holdsWhatStood) : IAsyncLifetime
{
    private static readonly DateOnly Day = new(2026, 3, 1);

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
        if (leg.Available)
        {
            await using var db = Before();
            await leg.Drop(db);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task A_table_with_no_overlap_takes_the_rule_and_keeps_its_rows_neighbours_included()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await SaveBeforeAsync(Lease(1, "C-1", 0, 5));
        await SaveBeforeAsync(Lease(2, "C-1", 5, null));
        await SaveBeforeAsync(Lease(3, "C-2", 0, null));

        await MigrateAsync();

        Assert.Equal([1, 2, 3], await IdsAfterAsync());
        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAfterAsync(Lease(4, "C-1", 7, 9)));
        await SaveAfterAsync(Lease(5, "C-3", 0, null));
        Assert.Equal([1, 2, 3, 5], await IdsAfterAsync());
    }

    [Fact]
    public async Task Two_rows_of_one_code_and_one_start_are_refused_once_the_rule_holds()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await MigrateAsync();
        await SaveAfterAsync(Lease(1, "C-1", 0, 10));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAfterAsync(Lease(2, "C-1", 0, 3)));
        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAfterAsync(Lease(3, "C-1", 0, null)));
        await SaveAfterAsync(Lease(4, "C-2", 0, 3));                                    // another code: no conflict

        Assert.Equal(["Period"], Assert.Single(refused.Failures).Fields);
        Assert.Equal([1, 4], await IdsAfterAsync());
    }

    [Fact]
    public async Task A_pair_of_one_code_and_one_start_that_stood_before_the_rule_stands_or_stops_the_migration_as_the_provider_holds_it()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await SaveBeforeAsync(Lease(1, "C-1", 0, null));
        await SaveBeforeAsync(Lease(2, "C-1", 0, 10));                                  // the owner's exception: one start
        await SaveBeforeAsync(Lease(3, "C-2", 0, 5));

        if (!holdsWhatStood)
        {
            await Assert.ThrowsAnyAsync<Exception>(MigrateAsync);

            Assert.Equal([1, 2, 3], await IdsBeforeAsync());
            return;
        }

        await MigrateAsync();

        Assert.Equal([1, 2, 3], await IdsAfterAsync());
        await EditAfterAsync(2, static l => l.Note = "kept by the owner");              // another column: asked nothing
        Assert.Equal("kept by the owner", (await FindAfterAsync(2)).Note);

        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => EditAfterAsync(2, static l => l.Period = new LeasePeriod(Day, Day.AddDays(9))));
        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAfterAsync(Lease(4, "C-1", 20, null)));
        Assert.Equal(new LeasePeriod(Day, Day.AddDays(10)), (await FindAfterAsync(2)).Period);
        Assert.Equal([1, 2, 3], await IdsAfterAsync());
    }

    [Fact]
    public async Task An_overlap_of_different_starts_that_stood_before_the_rule_is_held_as_the_one_start_pair_is()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await SaveBeforeAsync(Lease(1, "C-1", 0, 10));
        await SaveBeforeAsync(Lease(2, "C-1", 4, 12));

        if (!holdsWhatStood)
        {
            await Assert.ThrowsAnyAsync<Exception>(MigrateAsync);

            Assert.Equal([1, 2], await IdsBeforeAsync());
            return;
        }

        await MigrateAsync();

        await EditAfterAsync(1, static l => l.Note = "checked");
        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => EditAfterAsync(1, static l => l.Period = new LeasePeriod(Day, Day.AddDays(11))));
        Assert.Equal([1, 2], await IdsAfterAsync());
    }

    private static CardLease Lease(int id, string code, int from, int? to) =>
        new() { Id = id, Code = code, Period = new LeasePeriod(Day.AddDays(from), to is { } end ? Day.AddDays(end) : null) };

    private async Task MigrateAsync()
    {
        await using var before = Before();
        await using var after = After();
        var operations = after.GetService<IMigrationsModelDiffer>().GetDifferences(Model(before), Model(after));
        var commands = after.GetService<IMigrationsSqlGenerator>().Generate(operations, after.GetService<IDesignTimeModel>().Model);
        await after.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(commands, after.GetService<IRelationalConnection>(), Ct);
    }

    private async Task SaveBeforeAsync(CardLease lease)
    {
        await using var db = Before();
        db.Add(lease);
        await db.SaveChangesAsync(Ct);
    }

    private async Task SaveAfterAsync(CardLease lease)
    {
        await using var db = After();
        db.Add(lease);
        await db.SaveChangesAsync(Ct);
    }

    private async Task EditAfterAsync(int id, Action<CardLease> edit)
    {
        await using var db = After();
        edit(await db.Set<CardLease>().SingleAsync(l => l.Id == id, Ct));
        await db.SaveChangesAsync(Ct);
    }

    private async Task<CardLease> FindAfterAsync(int id)
    {
        await using var db = After();
        return await db.Set<CardLease>().AsNoTracking().SingleAsync(l => l.Id == id, Ct);
    }

    private async Task<List<int>> IdsAfterAsync()
    {
        await using var db = After();
        return await db.Set<CardLease>().Select(static l => l.Id).OrderBy(static id => id).ToListAsync(Ct);
    }

    private async Task<List<int>> IdsBeforeAsync()
    {
        await using var db = Before();
        return await db.Set<CardLease>().Select(static l => l.Id).OrderBy(static id => id).ToListAsync(Ct);
    }

    private static IRelationalModel Model(DbContext context) => context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

    private LeaseBeforeContext Before() => leg.Open<LeaseBeforeContext>(static o => new LeaseBeforeContext(o));

    private LeaseAfterContext After() => leg.Open<LeaseAfterContext>(static o => new LeaseAfterContext(o));
}

public sealed class SqliteExclusiveMigrationTests() : ExclusiveMigrationTests(ProviderLeg.Sqlite("exclusive-migration"), holdsWhatStood: true);

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerExclusiveMigrationTests() : ExclusiveMigrationTests(ProviderLeg.SqlServer("rask_e2e_exclusive_migration"), holdsWhatStood: true);

[Collection(PostgresCollection.Name)]
public sealed class PostgresExclusiveMigrationTests() : ExclusiveMigrationTests(ProviderLeg.Postgres(LeaseBeforeContext.Schema), holdsWhatStood: false);
