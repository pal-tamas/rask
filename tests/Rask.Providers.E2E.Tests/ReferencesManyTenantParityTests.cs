using Microsoft.EntityFrameworkCore;
using Rask.Cqrs;

namespace Rask.Providers.E2E.Tests;

/// <summary>An agency's pier.</summary>
public sealed class TenantPier : Aggregate<Guid>, IBelongsTo<Agency>
{
    private TenantPier() { }

    public string Name { get; private set; } = "";

    public static TenantPier Named(string name) => new() { Name = name };
}

/// <summary>An agency's liner, calling at a set of the agency's piers.</summary>
public sealed partial class TenantLiner : Aggregate<Guid>, IBelongsTo<Agency>
{
    private TenantLiner() { }

    public string Name { get; private set; } = "";

    public ReferencesMany<TenantPier> Calls { get; } = [];

    public static TenantLiner Named(string name) => new() { Name = name };

    public void CallsAt(Guid pier) => Calls.Add(References.Of<TenantPier, Guid>(pier));
}

public sealed class TenantLinerDbContext(DbContextOptions<TenantLinerDbContext> options) : DbContext(options), ITenantScoped
{
    public const string Schema = "rask_references_many_tenants";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (string.Equals(Database.ProviderName, "Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal))
        {
            modelBuilder.HasDefaultSchema(Schema);
        }

        modelBuilder.Entity<TenantPier>().ToTable("TenantPiers");
        modelBuilder.Entity<TenantLiner>().ToTable("TenantLiners");
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     A per-tenant aggregate's <c>ReferencesMany</c> on each provider: an id of another tenant's row is refused at the save
///     under the set's name, as no such row, and nothing is written; the tenant's own ids save, its rows partitioned with it.
/// </summary>
public abstract class ReferencesManyTenantParityTests(ProviderLeg leg) : ParityTests<TenantLinerDbContext>(leg)
{
    private static readonly Guid Acme = new("7b2e1d4f-3c8e-4fab-9d2c-0000000000a1");
    private static readonly Guid Globex = new("7b2e1d4f-3c8e-4fab-9d2c-0000000000b2");

    [Fact]
    public async Task A_set_holding_another_tenants_pier_is_refused_under_the_sets_name()
    {
        RequireServer();
        var acmePier = await PierAsync(Acme, "south");
        var globexPier = await PierAsync(Globex, "north");
        await using var db = Open();

        using (TenantInFlight.Use(Acme))
        {
            var liner = TenantLiner.Named("Acme Star");
            liner.CallsAt(acmePier);
            liner.CallsAt(globexPier);
            db.Add(liner);

            var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => db.SaveChangesAsync(Ct));

            Assert.Equal(["No such tenant pier."], refused.Errors["Calls"]);
        }

        await using var read = Open();
        using (TenantInFlight.Across())
        {
            Assert.Equal(0, await read.Set<TenantLiner>().CountAsync(Ct));
        }
    }

    [Fact]
    public async Task A_set_of_the_tenants_own_piers_saves_and_is_read_by_that_tenant_alone()
    {
        RequireServer();
        var south = await PierAsync(Acme, "south");
        var east = await PierAsync(Acme, "east");
        Guid id;
        await using (var db = Open())
        {
            using (TenantInFlight.Use(Acme))
            {
                var liner = TenantLiner.Named("Acme Star");
                liner.CallsAt(south);
                liner.CallsAt(east);
                db.Add(liner);
                await db.SaveChangesAsync(Ct);
                id = liner.Id;
            }
        }

        await using var read = Open();
        using (TenantInFlight.Use(Acme))
        {
            var liner = await read.Set<TenantLiner>().Include("__CallsRows").SingleAsync(l => l.Id == id, Ct);
            Assert.Equal(new Guid[] { east, south }.Order(), liner.Calls.Select(static held => (Guid)held.Key!).Order());
        }

        using (TenantInFlight.Use(Globex))
        {
            Assert.Equal(0, await read.Set<TenantLiner>().CountAsync(Ct));
        }
    }

    private protected override TenantLinerDbContext Open() => Leg.Open<TenantLinerDbContext>(o => new TenantLinerDbContext(o));

    private async Task<Guid> PierAsync(Guid tenant, string name)
    {
        await using var db = Open();
        using (TenantInFlight.Use(tenant))
        {
            var pier = TenantPier.Named(name);
            db.Add(pier);
            await db.SaveChangesAsync(Ct);
            return pier.Id;
        }
    }
}

public sealed class SqliteReferencesManyTenantParityTests() : ReferencesManyTenantParityTests(ProviderLeg.Sqlite("references-many-tenants"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerReferencesManyTenantParityTests() : ReferencesManyTenantParityTests(ProviderLeg.SqlServer("rask_e2e_references_many_tenants"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresReferencesManyTenantParityTests() : ReferencesManyTenantParityTests(ProviderLeg.Postgres(TenantLinerDbContext.Schema));
