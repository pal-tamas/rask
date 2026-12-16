using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Providers.E2E.Tests;

/// <summary>The app before: the ferries' values are plain value objects, with no unique index yet.</summary>
public sealed class FerryBeforeContext(DbContextOptions<FerryBeforeContext> options) : DbContext(options), ITenantScoped
{
    public const string Schema = "rask_unique_migration";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        FerryTables.Map(modelBuilder, Database.IsSqlite());
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>The app after: the same columns, now the values say <c>Unique&lt;Agency&gt;</c> (and the slip its condition).</summary>
public sealed class FerryAfterContext(DbContextOptions<FerryAfterContext> options) : DbContext(options), ITenantScoped
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var ferry = FerryTables.Map(modelBuilder, Database.IsSqlite());
        UniqueIndexes.Declare(ferry, nameof(Ferry.Name), display: null, members: [], within: [typeof(ITenant)], rows: null, condition: null);
        UniqueIndexes.Declare(ferry, nameof(Ferry.Callsign), display: null, members: [], within: [typeof(ITenant)], rows: null, condition: null);
        UniqueIndexes.Declare(ferry, nameof(Ferry.Slip), display: null, members: [], within: [typeof(ITenant)], rows: SailingSlip.When, condition: "SailingSlip.When");
        modelBuilder.ApplyRaskConventions(this);
        UniqueIndexes.Apply(modelBuilder);
    }
}

internal static class FerryTables
{
    internal static EntityTypeBuilder<Ferry> Map(ModelBuilder modelBuilder, bool sqlite)
    {
        modelBuilder.HasDefaultSchema(sqlite ? null : FerryBeforeContext.Schema);
        var ferry = modelBuilder.Entity<Ferry>();
        Ferry.Configure(ferry);
        ValueObjectColumn.Map<FerryName, string>(ferry.Property(f => f.Name), v => v.Value, new ValueFacets(MaxLength: 40));
        ValueObjectColumn.Map<FerryCallsign, string>(ferry.Property(f => f.Callsign), v => v.Value, new ValueFacets(MaxLength: 40));
        ValueObjectColumn.Map(ferry.Property(f => f.Slip), (SailingSlip v) => v.Value);
        return ferry;
    }
}

/// <summary>
///     A value object that comes to say <c>Unique&lt;…&gt;</c> is one migration on every provider: unique indexes over the
///     tenant and the value, the conditioned one filtered, and nothing else — no column changes. The rows a migration finds
///     keep their values; a value two rows already share stops it, and once it ran a duplicate is refused under its field.
/// </summary>
/// <param name="leg">The provider.</param>
public abstract class UniqueValueMigrationTests(ProviderLeg leg) : IAsyncLifetime
{
    private static readonly Guid Acme = new("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11");
    private static readonly Guid Globex = new("a1b2c3d4-0000-4000-8000-00000000beef");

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
    public void The_migration_is_three_unique_indexes_over_the_tenant_and_the_value_and_nothing_else()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);

        var operations = Differences();

        var indexes = operations.OfType<CreateIndexOperation>().ToList();
        Assert.Equal(operations.Count, indexes.Count + operations.OfType<DropIndexOperation>().Count());
        Assert.Equal(3, indexes.Count(static i => i.IsUnique));
        Assert.All(indexes.Where(static i => i.IsUnique), static i => Assert.Equal(2, i.Columns.Length));
        // SQL Server filters a unique index over a nullable column by its not-null rows itself; only the slip's says more.
        Assert.False(OnlyNotNull(Assert.Single(indexes, static i => i.IsUnique && i.Columns.Any(static c => c.Contains("slip", StringComparison.OrdinalIgnoreCase))).Filter));
        Assert.True(OnlyNotNull(Assert.Single(indexes, static i => i.IsUnique && i.Columns.Any(static c => c.Contains("name", StringComparison.OrdinalIgnoreCase))).Filter));
        Assert.DoesNotContain(operations, static o => o is AlterColumnOperation or AddColumnOperation or DropColumnOperation);
    }

    [Fact]
    public async Task The_rows_a_migration_finds_keep_their_values_and_a_duplicate_is_refused_after_it()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await SaveBeforeAsync(Acme, Ferry.Named("Sirius", slip: 3));
        await SaveBeforeAsync(Acme, Ferry.Named("Vega", slip: 3));                       // docked: the condition lets both be
        await SaveBeforeAsync(Globex, Ferry.Named("Sirius", slip: 3, state: FerryState.Sailing));

        await MigrateAsync();

        await using (var after = After())
        using (TenantInFlight.Across())
        {
            var ferries = await after.Set<Ferry>().AsNoTracking().ToListAsync(Ct);
            Assert.Equal(["Sirius", "Sirius", "Vega"], ferries.Select(static f => f.Name.Value).Order(StringComparer.Ordinal));
        }

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAfterAsync(Acme, Ferry.Named("Vega")));
        Assert.Equal(["Name"], Assert.Single(refused.Failures).Fields);

        await SaveAfterAsync(Acme, Ferry.Named("Altair", slip: 3, state: FerryState.Sailing));
        await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAfterAsync(Acme, Ferry.Named("Deneb", slip: 3, state: FerryState.Sailing)));
    }

    [Fact]
    public async Task A_value_two_rows_of_one_tenant_already_share_stops_the_migration()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await SaveBeforeAsync(Acme, Ferry.Named("Sirius"));
        await SaveBeforeAsync(Acme, Ferry.Named("Sirius"));

        await Assert.ThrowsAnyAsync<Exception>(MigrateAsync);

        await using var before = Before();
        using (TenantInFlight.Across())
        {
            Assert.Equal(2, await before.Set<Ferry>().CountAsync(Ct));
        }
    }

    // No filter, or one that only keeps the rows whose columns hold a value: "[tenant_id] IS NOT NULL AND …".
    private static bool OnlyNotNull(string? filter) =>
        filter is null ||
        System.Text.RegularExpressions.Regex.IsMatch(filter, @"^\s*[\[""]?\w+[\]""]? IS NOT NULL(\s+AND\s+[\[""]?\w+[\]""]? IS NOT NULL)*\s*$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1));

    private IReadOnlyList<MigrationOperation> Differences()
    {
        using var before = Before();
        using var after = After();
        return after.GetService<IMigrationsModelDiffer>().GetDifferences(Model(before), Model(after));
    }

    private async Task MigrateAsync()
    {
        await using var after = After();
        var commands = after.GetService<IMigrationsSqlGenerator>().Generate(Differences(), after.GetService<IDesignTimeModel>().Model);
        await after.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(commands, after.GetService<IRelationalConnection>(), Ct);
    }

    private async Task SaveBeforeAsync(Guid tenant, Ferry ferry)
    {
        await using var db = Before();
        using (TenantInFlight.Use(tenant))
        {
            db.Add(ferry);
            await db.SaveChangesAsync(Ct);
        }
    }

    private async Task SaveAfterAsync(Guid tenant, Ferry ferry)
    {
        await using var db = After();
        using (TenantInFlight.Use(tenant))
        {
            db.Add(ferry);
            await db.SaveChangesAsync(Ct);
        }
    }

    private static IRelationalModel Model(DbContext context) => context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

    private FerryBeforeContext Before() => leg.Open<FerryBeforeContext>(static o => new FerryBeforeContext(o));

    private FerryAfterContext After() => leg.Open<FerryAfterContext>(static o => new FerryAfterContext(o));
}

public sealed class SqliteUniqueValueMigrationTests() : UniqueValueMigrationTests(ProviderLeg.Sqlite("unique-migration"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerUniqueValueMigrationTests() : UniqueValueMigrationTests(ProviderLeg.SqlServer("rask_e2e_unique_migration"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresUniqueValueMigrationTests() : UniqueValueMigrationTests(ProviderLeg.Postgres(FerryBeforeContext.Schema));
