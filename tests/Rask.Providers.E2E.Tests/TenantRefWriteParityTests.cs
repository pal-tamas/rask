using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Rask.Providers.E2E.Tests;

/// <summary>A wharf's typed id over a <see cref="Guid" />.</summary>
public readonly partial record struct WharfId(Guid Value);

/// <summary>An agency's wharf: the tenant's row the others name.</summary>
public sealed class Wharf : Aggregate<WharfId>, IBelongsTo<Agency>
{
    private Wharf() { } // EF materialization

    public string Name { get; private set; } = "";

    public static Wharf Named(string name) => new() { Name = name };
}

/// <summary>An agency's tender: berthed at a wharf (a <see cref="BelongsTo{TTarget}" />), its holds each unloaded at one.</summary>
public sealed class Tender : Aggregate<Guid>, IBelongsTo<Agency>
{
    private readonly List<TenderHold> _holds = [];

    private Tender() { } // EF materialization

    public string Name { get; private set; } = "";

    public BelongsTo<Wharf>? Berth { get; private set; }

    public IReadOnlyList<TenderHold> Holds => _holds;

    public static Tender Named(string name, Wharf? berth = null) => new() { Name = name, Berth = berth };

    public void UnloadAt(Wharf wharf) => _holds.Add(TenderHold.At(wharf));
}

/// <summary>A hold of a tender, unloaded at a wharf: a child that names another aggregate of the tenant.</summary>
public sealed class TenderHold : Entity<Guid>
{
    private TenderHold() { } // EF materialization

    public BelongsTo<Wharf> UnloadedAt { get; private set; }

    internal static TenderHold At(Wharf wharf) => new() { UnloadedAt = wharf };
}

public sealed class TenderDbContext(DbContextOptions<TenderDbContext> options) : DbContext(options), ITenantScoped
{
    public const string Schema = "rask_tenant_ref_writes";

    // A reference read as its column on every leg, as a RaskDbContext reads it.
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => ValueObjectQueryOptionsExtension.Add(optionsBuilder);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (string.Equals(Database.ProviderName, "Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal))
        {
            modelBuilder.HasDefaultSchema(Schema);
        }

        modelBuilder.Entity<Wharf>();
        modelBuilder.Entity<Tender>();
        modelBuilder.Entity<TenderHold>();
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     A tenant's write never points a reference at another tenant's row, on each provider: a save that sets a
///     <see cref="BelongsTo{TTarget}" /> or a child's reference to one is refused under its field, and so is an
///     <c>ExecuteUpdate</c>, whose statement is rolled back — while the tenant's own rows are named freely.
/// </summary>
public abstract class TenantRefWriteParityTests(ProviderLeg leg) : ParityTests<TenderDbContext>(leg)
{
    private readonly Guid _acme = Guid.NewGuid();
    private readonly Guid _globex = Guid.NewGuid();

    [Fact]
    public async Task A_save_whose_reference_names_another_tenants_row_is_refused_under_it()
    {
        RequireServer();
        var (acmeWharf, globexWharf) = await WharvesAsync();
        await using var db = Open();
        using var inAcme = TenantInFlight.Use(_acme);

        db.Add(Tender.Named("own", acmeWharf));
        await db.SaveChangesAsync(Ct);
        db.Add(Tender.Named("theirs", globexWharf));
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => db.SaveChangesAsync(Ct));

        Assert.Equal(["Berth"], Assert.Single(refused.Failures).Fields);
        db.ChangeTracker.Clear();
        Assert.Equal(["own"], await db.Set<Tender>().Select(t => t.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task A_childs_reference_to_another_tenants_row_is_refused_under_its_row()
    {
        RequireServer();
        var (acmeWharf, globexWharf) = await WharvesAsync();
        await using var db = Open();
        using var inAcme = TenantInFlight.Use(_acme);

        var tender = Tender.Named("holds");
        tender.UnloadAt(acmeWharf);
        tender.UnloadAt(globexWharf);
        db.Add(tender);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => db.SaveChangesAsync(Ct));

        Assert.Equal(["Holds[1].UnloadedAt"], Assert.Single(refused.Failures).Fields);
        db.ChangeTracker.Clear();
        Assert.Equal(0, await db.Set<Tender>().CountAsync(Ct));
    }

    [Fact]
    public async Task A_set_write_that_points_a_reference_at_another_tenants_row_is_refused_and_rolled_back()
    {
        RequireServer();
        var (acmeWharf, globexWharf) = await WharvesAsync();
        var id = await TenderAsync(acmeWharf);

        var refused = await OnTheSurface(async () =>
        {
            using var inAcme = TenantInFlight.Use(_acme);
            return await Assert.ThrowsAnyAsync<UnprocessableContent>(() =>
                Tender.Where(t => t.Id == id).ExecuteUpdate(s => s.SetProperty(t => t.Berth, globexWharf.Id), Ct));
        });

        Assert.Equal(["Berth"], Assert.Single(refused.Failures).Fields);
        Assert.True(await BerthedAtAsync(id, acmeWharf));
    }

    [Fact]
    public async Task A_set_write_that_points_a_reference_at_the_tenants_own_row_writes()
    {
        RequireServer();
        var (acmeWharf, _) = await WharvesAsync();
        var other = await WharfAsync(_acme, "acme two");
        var id = await TenderAsync(acmeWharf);

        var written = await OnTheSurface(async () =>
        {
            using var inAcme = TenantInFlight.Use(_acme);
            return await Tender.Where(t => t.Id == id).ExecuteUpdate(s => s.SetProperty(t => t.Berth, other.Id), Ct);
        });

        Assert.Equal(1, written);
        Assert.True(await BerthedAtAsync(id, other));
    }

    private protected override TenderDbContext Open() => Leg.Open<TenderDbContext>(o => new TenderDbContext(o));

    private async Task<(Wharf Acme, Wharf Globex)> WharvesAsync() =>
        (await WharfAsync(_acme, "acme"), await WharfAsync(_globex, "globex"));

    private async Task<Wharf> WharfAsync(Guid tenant, string name)
    {
        await using var db = Open();
        using var inTenant = TenantInFlight.Use(tenant);
        var wharf = Wharf.Named(name);
        db.Add(wharf);
        await db.SaveChangesAsync(Ct);
        return wharf;
    }

    private async Task<Guid> TenderAsync(Wharf berth)
    {
        await using var db = Open();
        using var inAcme = TenantInFlight.Use(_acme);
        var tender = Tender.Named("tender", berth);
        db.Add(tender);
        await db.SaveChangesAsync(Ct);
        return tender.Id;
    }

    private async Task<bool> BerthedAtAsync(Guid id, Wharf wharf)
    {
        await using var db = Open();
        using var inAcme = TenantInFlight.Use(_acme);
        var wharfId = wharf.Id;
        return await db.Set<Tender>().AnyAsync(t => t.Id == id && t.Berth == wharfId, Ct);
    }
}

public sealed class SqliteTenantRefWriteParityTests() : TenantRefWriteParityTests(ProviderLeg.Sqlite("tenant-ref-writes"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerTenantRefWriteParityTests() : TenantRefWriteParityTests(ProviderLeg.SqlServer("rask_e2e_tenant_ref_writes"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresTenantRefWriteParityTests() : TenantRefWriteParityTests(ProviderLeg.Postgres(TenderDbContext.Schema));
