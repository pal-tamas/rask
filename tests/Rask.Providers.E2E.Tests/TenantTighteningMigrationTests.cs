using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.Providers.E2E.Tests;

/// <summary>A marina: the tenant the slips belong to. The contexts below map only its key, kept in each slip's row.</summary>
public sealed class Marina : Aggregate<Guid>;

/// <summary>A slip as the app kept it while a slip could belong to no marina: <c>BelongsTo&lt;Marina&gt;?</c>.</summary>
public sealed class MarinaSlipBefore : Aggregate<Guid>
{
    private MarinaSlipBefore() { }

    public BelongsTo<Marina>? Tenant { get; }

    public string Code { get; private set; } = "";

    public static MarinaSlipBefore Coded(string code) => new() { Code = code };
}

/// <summary>The same slip once every slip belongs to a marina: <c>BelongsTo&lt;Marina&gt;</c>, NOT NULL in the database.</summary>
public sealed class MarinaSlip : Aggregate<Guid>
{
    private MarinaSlip() { }

    public BelongsTo<Marina> Tenant { get; }

    public string Code { get; private set; } = "";

    public static MarinaSlip Coded(string code) => new() { Code = code };
}

/// <summary>The slips' table under Rask's conventions, mapped by the release before the change or the one after.</summary>
public abstract class MarinaDbContext(DbContextOptions options) : DbContext(options), ITenantScoped
{
    public const string Schema = "rask_tenant_tightening";

    public const string Table = "marina_slips";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (string.Equals(Database.ProviderName, "Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal))
        {
            modelBuilder.HasDefaultSchema(Schema);
        }

        MapSlips(modelBuilder);
        modelBuilder.ApplyRaskConventions(this);
    }

    private protected abstract void MapSlips(ModelBuilder modelBuilder);
}

/// <summary>The release before: a slip's tenant may be NULL.</summary>
public sealed class OptionalMarinaDbContext(DbContextOptions<OptionalMarinaDbContext> options) : MarinaDbContext(options)
{
    private protected override void MapSlips(ModelBuilder modelBuilder) => modelBuilder.Entity<MarinaSlipBefore>().ToTable(Table);
}

/// <summary>The release after: every slip's tenant is required.</summary>
public sealed class RequiredMarinaDbContext(DbContextOptions<RequiredMarinaDbContext> options) : MarinaDbContext(options)
{
    private protected override void MapSlips(ModelBuilder modelBuilder) => modelBuilder.Entity<MarinaSlip>().ToTable(Table);
}

/// <summary>
///     On each provider, the migration an app adds when a table's <c>BelongsTo&lt;Tenant&gt;?</c> becomes
///     <c>BelongsTo&lt;Tenant&gt;</c>: the tenant column is altered to NOT NULL over the rows that are there, keeping them
///     in their tenants — and the database refuses it, changing nothing, while a row of no tenant is left.
/// </summary>
/// <remarks>
///     The suite's table is made by the context of BEFORE the change, as the database is when the migration comes. The
///     migration runs in one transaction, as <c>rask db migrate</c> runs it.
/// </remarks>
public abstract class TenantTighteningMigrationTests(ProviderLeg leg) : ParityTests<OptionalMarinaDbContext>(leg)
{
    private static readonly Guid Acme = new("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11");
    private static readonly Guid Globex = new("a1b2c3d4-0000-4000-8000-00000000beef");

    [Fact]
    public async Task Requiring_the_Tenant_alters_its_column_to_NOT_NULL_over_rows_that_all_have_one_and_keeps_them_in_their_tenants()
    {
        RequireServer();
        await SaveAsync(Acme, "A-1");
        await SaveAsync(Globex, "G-1");

        var operations = await MigrateAsync();

        var altered = Assert.Single(operations.OfType<AlterColumnOperation>());
        Assert.Equal(MarinaDbContext.Table, altered.Table);
        Assert.False(altered.IsNullable);
        Assert.True(altered.OldColumn.IsNullable);
        Assert.Null(altered.DefaultValue);
        Assert.Equal(["A-1"], await ReadAsync(Acme));
        Assert.Equal(["G-1"], await ReadAsync(Globex));
        await Assert.ThrowsAsync<DbUpdateException>(() => SaveOfNoTenantAsync("NONE-1"));
    }

    [Fact]
    public async Task Requiring_the_Tenant_is_refused_by_the_database_while_a_row_of_no_tenant_is_left_and_every_row_stays()
    {
        RequireServer();
        await SaveAsync(Acme, "A-1");
        await SaveOfNoTenantAsync("NONE-1");

        var refused = await Record.ExceptionAsync(() => MigrateAsync());

        Assert.IsAssignableFrom<DbException>(refused);
        Assert.Equal(["A-1", "NONE-1"], await ReadAcrossAsync());
    }

    private protected override OptionalMarinaDbContext Open() => Leg.Open<OptionalMarinaDbContext>(static o => new OptionalMarinaDbContext(o));

    private RequiredMarinaDbContext OpenRequired() => Leg.Open<RequiredMarinaDbContext>(static o => new RequiredMarinaDbContext(o));

    // The migration `rask db add` writes from the model the app had to the one it has, applied in one transaction.
    private async Task<IReadOnlyList<MigrationOperation>> MigrateAsync()
    {
        await using var before = Open();
        await using var after = OpenRequired();
        var target = after.GetService<IDesignTimeModel>().Model;
        var operations = after.GetService<IMigrationsModelDiffer>().GetDifferences(
            before.GetService<IDesignTimeModel>().Model.GetRelationalModel(), target.GetRelationalModel());

        await using var transaction = await after.Database.BeginTransactionAsync(Ct);
        foreach (var command in after.GetService<IMigrationsSqlGenerator>().Generate(operations, target))
        {
            await after.Database.ExecuteSqlRawAsync(command.CommandText, Ct);
        }

        await transaction.CommitAsync(Ct);
        return operations;
    }

    private async Task SaveAsync(Guid tenant, string code)
    {
        await using var db = Open();
        using (TenantInFlight.Use(tenant))
        {
            db.Add(MarinaSlipBefore.Coded(code));
            await db.SaveChangesAsync(Ct);
        }
    }

    // A slip saved for no tenant, as the release before let one be: its column is left NULL.
    private async Task SaveOfNoTenantAsync(string code)
    {
        await using var db = Open();
        using (TenantInFlight.None())
        {
            db.Add(MarinaSlipBefore.Coded(code));
            await db.SaveChangesAsync(Ct);
        }
    }

    private async Task<List<string>> ReadAsync(Guid tenant)
    {
        await using var db = OpenRequired();
        using (TenantInFlight.Use(tenant))
        {
            return await db.Set<MarinaSlip>().Select(static slip => slip.Code).ToListAsync(Ct);
        }
    }

    private async Task<List<string>> ReadAcrossAsync()
    {
        await using var db = Open();
        using (TenantInFlight.Across())
        {
            var codes = await db.Set<MarinaSlipBefore>().Select(static slip => slip.Code).ToListAsync(Ct);
            return [.. codes.Order(StringComparer.Ordinal)];
        }
    }
}

public sealed class SqliteTenantTighteningMigrationTests() : TenantTighteningMigrationTests(ProviderLeg.Sqlite("tenant-tightening"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerTenantTighteningMigrationTests() : TenantTighteningMigrationTests(ProviderLeg.SqlServer("rask_e2e_tenant_tightening"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresTenantTighteningMigrationTests() : TenantTighteningMigrationTests(ProviderLeg.Postgres(MarinaDbContext.Schema));
