using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>A shelf of one agency's, keyed by a typed id.</summary>
public readonly partial record struct ShelfOfAgencyId(Guid Value);

/// <summary>An agency's own shelf.</summary>
public sealed class ShelfOfAgency : Aggregate<ShelfOfAgencyId>, IBelongsTo<Agency>
{
    private ShelfOfAgency() { } // EF materialization

    public Guid? TenantId { get; private set; }

    public string Name { get; private set; } = "";

    public static ShelfOfAgency Named(string name) => new() { Id = ShelfOfAgencyId.Create(), Name = name };
}

/// <summary>A blend every agency shares, which each files on a shelf of its own.</summary>
public sealed class SharedBlend : Aggregate<Guid>, ISharedBy<Agency>
{
    private SharedBlend() { } // EF materialization

    public string Code { get; private set; } = "";

    public PerTenant<ShelfOfAgency>? Shelf { get; private set; }

    public static SharedBlend Coded(string code) => new() { Id = Guid.NewGuid(), Code = code };

    public void File(ShelfOfAgencyId shelf) => Shelf = shelf;
}

/// <summary>
///     The app's own context, as an app on any provider writes it — a <see cref="RaskDbContext" />, whose options bring the
///     query rewrite that reads a <see cref="PerTenant{TAggregate}" /> where it is kept (UseRaskSqlServer, unlike
///     UseRaskSqlite and UseRaskPostgres, brings none to a plain DbContext) — holding the two aggregates these tests are
///     about and the blend's sharing table: the others of this assembly are each another test's.
/// </summary>
public sealed class TenantValueDbContext(DbContextOptions<TenantValueDbContext> options) : RaskDbContext(options)
{
    public const string Schema = "rask_tenant_values";

    private static readonly HashSet<Type> Kept = [typeof(SharedBlend), typeof(ShelfOfAgency)];

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        base.OnModelCreating(modelBuilder);

        foreach (var other in modelBuilder.Model.GetEntityTypes()
                     .Where(static e => !e.IsOwned() && !Kept.Contains(e.ClrType) && e.Name != nameof(SharedBlend) + "Sharing")
                     .ToList())
        {
            if (other.HasSharedClrType)
            {
                modelBuilder.Ignore(other.Name);
            }
            else
            {
                modelBuilder.Ignore(other.ClrType);
            }
        }
    }
}

/// <summary>
///     <see cref="PerTenant{TAggregate}" /> on every provider: each agency's value is written on its own sharing row —
///     the row made by the write when the agency had none — and a query compares the agency in flight's value in SQL.
/// </summary>
public abstract class TenantValueParityTests(ProviderLeg leg) : ParityTests<TenantValueDbContext>(leg)
{
    private static readonly Guid Acme = new("9e1a2b3c-1b0c-4a3e-9b1a-0000000000a1");
    private static readonly Guid Globex = new("9e1a2b3c-1b0c-4a3e-9b1a-0000000000b2");

    [Fact]
    public async Task Each_agency_files_a_shared_row_on_a_shelf_of_its_own_and_reads_only_its_own()
    {
        RequireServer();
        var blend = SharedBlend.Coded("95");
        var mine = ShelfOfAgency.Named("A");
        var theirs = ShelfOfAgency.Named("G");

        var (acme, globex, globexOwn) = await OnTheSurface(async () =>
        {
            await AddInAsync(Acme, blend, mine);
            await AddInAsync(Globex, theirs);
            await FileAsync(Acme, blend.Id, mine.Id);
            await FileAsync(Globex, blend.Id, theirs.Id);

            return (await FiledAsync(Acme, mine.Id), await FiledAsync(Globex, mine.Id), await FiledAsync(Globex, theirs.Id));
        });

        Assert.Equal((1, 0, 1), (acme, globex, globexOwn));
    }

    private protected override TenantValueDbContext Open() => Leg.Open<TenantValueDbContext>(o => new TenantValueDbContext(o));

    private async Task AddInAsync(Guid agency, params object[] rows)
    {
        await using var db = Open();
        using (TenantInFlight.Use(agency))
        {
            db.AddRange(rows);
            await db.SaveChangesAsync(Ct);
        }
    }

    // Read with no agency — every shared row — and filed for one: the save makes the agency's sharing row and sets its value.
    private async Task FileAsync(Guid agency, Guid blend, ShelfOfAgencyId shelf)
    {
        await using var db = Open();
        var found = await db.Set<SharedBlend>().SingleAsync(b => b.Id == blend, Ct);
        using (TenantInFlight.Use(agency))
        {
            found.File(shelf);
            await db.SaveChangesAsync(Ct);
        }
    }

    private async Task<int> FiledAsync(Guid agency, ShelfOfAgencyId shelf)
    {
        await using var db = Open();
        using (TenantInFlight.Use(agency))
        {
            return await db.Set<SharedBlend>().CountAsync(b => b.Shelf == shelf, Ct);
        }
    }
}

// Db.Configure is process-wide, so the SQLite legs run in a collection that runs alone, as the servers' do.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteTenantValueParityTests() : TenantValueParityTests(ProviderLeg.Sqlite("tenant_values"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerTenantValueParityTests() : TenantValueParityTests(ProviderLeg.SqlServer("rask_e2e_tenant_values"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresTenantValueParityTests() : TenantValueParityTests(ProviderLeg.Postgres(TenantValueDbContext.Schema));
