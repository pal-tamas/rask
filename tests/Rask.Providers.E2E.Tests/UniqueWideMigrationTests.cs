using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.Providers.E2E.Tests;

/// <summary>The pump a record is made at: named by the row's <c>NozzleId</c>, which the key reads.</summary>
public sealed class Nozzle;

/// <summary>What a pump records of one fueling: three values, one column each.</summary>
public sealed record NozzleRecord(int Number, DateTime At, string Chip);

/// <summary>The app before: the record's columns are plain properties, under a unique index written by hand.</summary>
public sealed class NozzleRowBefore
{
    public Guid Id { get; set; }

    public Guid? TenantId { get; set; }

    public int Number { get; set; }

    public DateTime At { get; set; }

    public string Chip { get; set; } = "";

    public Guid NozzleId { get; set; }

    public string Host { get; set; } = "";
}

/// <summary>
///     The app after: the same columns, the record one value object unique within the nozzle and the tenant (the tenant
///     written by the row itself, as a table Rask does not stamp keeps it).
/// </summary>
public sealed class NozzleRow
{
    private NozzleRow() { }

    public Guid Id { get; private set; } = Guid.NewGuid();

    public Guid? TenantId { get; private set; }

    public NozzleRecord Recorded { get; private set; } = null!;

    public Guid NozzleId { get; private set; }

    public string Host { get; private set; } = "";

    public static NozzleRow Of(Guid tenant, Guid nozzle, int number, DateTime at, string chip, string? host = null) => new()
    {
        TenantId = tenant, NozzleId = nozzle, Recorded = new NozzleRecord(number, at, chip), Host = host ?? Guid.NewGuid().ToString("N"),
    };
}

/// <summary>The constraint names a schema made by hand has: the table, the columns, <c>_key</c> — as TA's.</summary>
internal static class NozzleNames
{
    internal const string Schema = "rask_unique_wide";

    internal static ModelConfigurationBuilder Conventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder)
            .ConstraintNames(static n => n.Kind == ConstraintKind.Unique ? n.Table + "_" + n.Joined + "_key" : null);
}

public sealed class NozzleBeforeContext(DbContextOptions<NozzleBeforeContext> options) : DbContext(options), ITenantScoped
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) => NozzleNames.Conventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : NozzleNames.Schema);
        modelBuilder.Entity<NozzleRowBefore>(b =>
        {
            b.ToTable("nozzle_rows");
            b.Property(r => r.TenantId).HasColumnName("tenantId");
            b.Property(r => r.Number).HasColumnName("number");
            b.Property(r => r.At).HasColumnName("dateTime");
            b.Property(r => r.Chip).HasColumnName("driverChip").HasMaxLength(40);
            b.Property(r => r.NozzleId).HasColumnName("nozzleId");
            b.Property(r => r.Host).HasColumnName("host").HasMaxLength(40);
            b.HasIndex(r => new { r.Number, r.At, r.Chip, r.NozzleId, r.TenantId }).IsUnique();
            b.HasIndex(r => r.Host).IsUnique();
        });
        modelBuilder.ApplyRaskConventions(this);
    }
}

public sealed class NozzleAfterContext(DbContextOptions<NozzleAfterContext> options) : DbContext(options), ITenantScoped
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) => NozzleNames.Conventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : NozzleNames.Schema);
        var row = modelBuilder.Entity<NozzleRow>(b =>
        {
            b.ToTable("nozzle_rows");
            b.Property(r => r.TenantId).HasColumnName("tenantId");
            b.ComplexProperty(r => r.Recorded, recorded =>
            {
                recorded.Property(v => v.Number).HasColumnName("number");
                recorded.Property(v => v.At).HasColumnName("dateTime");
                recorded.Property(v => v.Chip).HasColumnName("driverChip").HasMaxLength(40);
            });
            b.Property(r => r.NozzleId).HasColumnName("nozzleId");
            b.Property(r => r.Host).HasColumnName("host").HasMaxLength(40);
        });

        // As the generated registry declares `record NozzleRecord(…) : Unique<Nozzle, Tenant>` and a host that says UniqueAcrossTenants.
        UniqueIndexes.Declare(row, nameof(NozzleRow.Recorded), display: null, members: ["Number", "At", "Chip"], within: [typeof(Nozzle), typeof(ITenant)], rows: null, condition: null);
        UniqueIndexes.Declare(row, nameof(NozzleRow.Host), display: null, members: [], within: [], rows: null, condition: null);
        modelBuilder.ApplyRaskConventions(this);
        UniqueIndexes.Apply(modelBuilder);
    }
}

/// <summary>
///     A value object of several members that comes to say <c>Unique&lt;…&gt;</c> over columns a hand-written index already
///     covers — its members, then what its type arguments name, in that order — is NO migration on any provider: the same
///     columns, the same order, the same name. Once it holds, a record the nozzle already has is refused under the value's
///     fields, while another nozzle's or another tenant's is saved; a value unique across tenants is refused in another
///     tenant too.
/// </summary>
/// <param name="leg">The provider.</param>
public abstract class UniqueWideMigrationTests(ProviderLeg leg) : IAsyncLifetime
{
    private static readonly Guid Acme = new("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11");
    private static readonly Guid Globex = new("a1b2c3d4-0000-4000-8000-00000000beef");
    private static readonly Guid First = new("11111111-1111-4111-8111-111111111111");
    private static readonly Guid Second = new("22222222-2222-4222-8222-222222222222");
    private static readonly DateTime Noon = new(2026, 5, 4, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (leg.Available)
        {
            await using var db = After();
            await leg.Recreate(db);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (leg.Available)
        {
            await using var db = After();
            await leg.Drop(db);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public void Adopting_the_value_over_the_hand_written_index_owes_no_migration()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);

        var operations = Differences();

        Assert.Empty(operations);
    }

    [Fact]
    public void The_index_is_the_values_columns_then_the_nozzle_then_the_tenant_under_the_name_the_schema_had()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        using var before = Before();
        using var after = After();

        var had = Assert.Single(Unique(before), static i => i.Columns.Count > 1);
        var made = Assert.Single(Unique(after), static i => i.Columns.Count > 1);

        Assert.Equal(["number", "dateTime", "driverChip", "nozzleId", "tenantId"], made.Columns.Select(static c => c.Name));
        Assert.Equal(had.Name, made.Name);
        Assert.Equal("nozzle_rows_number_dateTime_driverChip_nozzleId_tenantId_key", made.Name);
    }

    [Fact]
    public async Task A_record_the_nozzle_already_holds_is_refused_under_the_values_fields()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await SaveAsync(NozzleRow.Of(Acme, First, 7, Noon, "AB12"));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAsync(NozzleRow.Of(Acme, First, 7, Noon, "AB12")));

        Assert.Contains("Recorded.Number", Assert.Single(refused.Failures).Fields);
    }

    [Fact]
    public async Task The_same_record_at_another_nozzle_or_of_another_tenant_and_one_that_differs_in_a_member_are_saved()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await SaveAsync(NozzleRow.Of(Acme, First, 7, Noon, "AB12"));

        await SaveAsync(NozzleRow.Of(Acme, Second, 7, Noon, "AB12"));
        await SaveAsync(NozzleRow.Of(Globex, First, 7, Noon, "AB12"));
        await SaveAsync(NozzleRow.Of(Acme, First, 7, Noon, "AB13"));

        Assert.Equal(4, await CountAsync());
    }

    [Fact]
    public async Task A_value_unique_across_tenants_is_refused_in_another_tenant()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await SaveAsync(NozzleRow.Of(Acme, First, 1, Noon, "AB12", host: "10.0.0.7"));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAsync(NozzleRow.Of(Globex, Second, 2, Noon, "CD34", host: "10.0.0.7")));

        Assert.Equal(["Host"], Assert.Single(refused.Failures).Fields);
    }

    private static IEnumerable<ITableIndex> Unique(DbContext context) =>
        context.GetService<IDesignTimeModel>().Model.GetRelationalModel().Tables
            .Single(static t => t.Name == "nozzle_rows").Indexes.Where(static i => i.IsUnique);

    private IReadOnlyList<MigrationOperation> Differences()
    {
        using var before = Before();
        using var after = After();
        return after.GetService<IMigrationsModelDiffer>().GetDifferences(
            before.GetService<IDesignTimeModel>().Model.GetRelationalModel(),
            after.GetService<IDesignTimeModel>().Model.GetRelationalModel());
    }

    private async Task SaveAsync(NozzleRow row)
    {
        await using var db = After();
        using (TenantInFlight.Across())
        {
            db.Add(row);
            await db.SaveChangesAsync(Ct);
        }
    }

    private async Task<int> CountAsync()
    {
        await using var db = After();
        using (TenantInFlight.Across())
        {
            return await db.Set<NozzleRow>().CountAsync(Ct);
        }
    }

    private NozzleBeforeContext Before() => leg.Open<NozzleBeforeContext>(static o => new NozzleBeforeContext(o));

    private NozzleAfterContext After() => leg.Open<NozzleAfterContext>(static o => new NozzleAfterContext(o));
}

public sealed class SqliteUniqueWideMigrationTests() : UniqueWideMigrationTests(ProviderLeg.Sqlite("unique-wide"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerUniqueWideMigrationTests() : UniqueWideMigrationTests(ProviderLeg.SqlServer("rask_e2e_unique_wide"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresUniqueWideMigrationTests() : UniqueWideMigrationTests(ProviderLeg.Postgres(NozzleNames.Schema));
