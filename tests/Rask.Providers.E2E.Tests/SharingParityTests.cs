using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Providers.E2E.Tests;

/// <summary>A fuel grade every agency may sell: one row, shared by the agencies that use it.</summary>
public sealed class SharedGrade : Aggregate<Guid>, ISharedBy<Agency>
{
    private SharedGrade() { } // EF materialization

    public string Code { get; private set; } = "";

    public static SharedGrade Coded(string code) => new() { Id = Guid.NewGuid(), Code = code };

    public static void Configure(EntityTypeBuilder<SharedGrade> builder) =>
        builder.HasIndex(g => g.Code).IsUnique("That grade exists.");
}

/// <summary>An agency's sale of a shared grade.</summary>
public sealed class GradeSale : Aggregate<Guid>, IBelongsTo<Agency>
{
    private GradeSale() { } // EF materialization

    public Guid? TenantId { get; private set; }

    public BelongsTo<SharedGrade> Grade { get; private set; }

    public static GradeSale Of(SharedGrade grade) => new() { Id = Guid.NewGuid(), Grade = grade };
}

public sealed class SharingDbContext(DbContextOptions<SharingDbContext> options) : DbContext(options), ITenantScoped
{
    public const string Schema = "rask_sharing";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<SharedGrade>(SharedGrade.Configure);
        modelBuilder.Entity<GradeSale>();
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     <see cref="ISharedBy{TTenant}" /> on every provider: a tenant reads the shared rows it uses, a use is recorded once
///     however many saves race to record it — <c>ON CONFLICT DO NOTHING</c> on SQLite and PostgreSQL, <c>MERGE … WITH
///     (HOLDLOCK)</c> on SQL Server — and two loaders creating the same shared row both get the one that won.
/// </summary>
public abstract class SharingParityTests(ProviderLeg leg) : ParityTests<SharingDbContext>(leg)
{
    private static readonly Guid Acme = new("7e1a2b3c-1b0c-4a3e-9b1a-0000000000a1");
    private static readonly Guid Globex = new("7e1a2b3c-1b0c-4a3e-9b1a-0000000000b2");

    [Fact]
    public async Task A_tenant_reads_the_shared_rows_it_named_and_every_row_is_read_across()
    {
        RequireServer();
        var (diesel, _) = await GradesAsync();

        var (acme, globex, across) = await OnTheSurface(async () =>
        {
            using (TenantInFlight.Use(Acme))
            {
                await GradeSale.Of(diesel).Save(cancellationToken: Ct);
            }

            return (await CodesIn(Acme), await CodesIn(Globex), await AcrossAsync());
        });

        Assert.Equal(["diesel"], acme);
        Assert.Empty(globex);
        Assert.Equal(2, across);
    }

    [Fact]
    public async Task Saves_that_race_to_record_one_use_both_commit_and_record_it_once()
    {
        RequireServer();
        var (diesel, _) = await GradesAsync();

        await OnTheSurface(async () =>
        {
            using (TenantInFlight.Use(Acme))
            {
                await Task.WhenAll(
                    Task.Run(() => GradeSale.Of(diesel).Save(cancellationToken: Ct), Ct),
                    Task.Run(() => GradeSale.Of(diesel).Save(cancellationToken: Ct), Ct));
            }

            return true;
        });

        await using var db = Open();
        Assert.Equal(2, await db.Set<GradeSale>().IgnoreQueryFilters().CountAsync(Ct));
        Assert.Equal(1, await db.Set<Dictionary<string, object>>("SharedGradeSharing").CountAsync(Ct));
    }

    [Fact]
    public async Task Two_loaders_that_create_one_shared_row_at_once_both_get_the_row_that_won()
    {
        RequireServer();
        SharedGrade? rival = null;

        var mine = await OnTheSurface(async () =>
        {
            using (TenantInFlight.Use(Acme))
            {
                return await SharedGrade.FindOrCreate(g => g.Code == "95", async () =>
                {
                    using (TenantInFlight.Use(Globex))
                    {
                        rival = await SharedGrade.FindOrCreate(g => g.Code == "95", () => SharedGrade.Coded("95"), Ct);
                    }

                    return SharedGrade.Coded("95");
                }, Ct);
            }
        });

        await using var db = Open();
        Assert.Equal(rival!.Id, mine.Id);
        Assert.Equal(1, await db.Set<SharedGrade>().IgnoreQueryFilters().CountAsync(Ct));
    }

    [Fact]
    public async Task A_shared_row_only_its_uses_hold_is_deleted_with_them_and_a_named_one_is_refused()
    {
        RequireServer();
        var (diesel, _) = await GradesAsync();
        var lpg = SharedGrade.Coded("lpg");

        var (refused, left) = await OnTheSurface(async () =>
        {
            await using (var db = Open())
            {
                using (TenantInFlight.Use(Acme))
                {
                    db.Add(lpg);
                    await db.SaveChangesAsync(Ct);
                    await GradeSale.Of(diesel).Save(cancellationToken: Ct);
                }
            }

            await using (var db = Open())
            {
                db.Remove(await db.Set<SharedGrade>().SingleAsync(g => g.Id == lpg.Id, Ct));
                await db.SaveChangesAsync(Ct);
            }

            await using var again = Open();
            again.Remove(await again.Set<SharedGrade>().SingleAsync(g => g.Id == diesel.Id, Ct));
            var error = await Record.ExceptionAsync(() => again.SaveChangesAsync(Ct));

            await using var read = Open();
            return (error, await read.Set<Dictionary<string, object>>("SharedGradeSharing").CountAsync(Ct));
        });

        await using var db = Open();
        Assert.NotNull(refused);
        Assert.Equal(1, left);
        Assert.Equal(["diesel", "petrol"], await db.Set<SharedGrade>().Select(static g => g.Code).OrderBy(static c => c).ToListAsync(Ct));
    }

    private protected override SharingDbContext Open() => Leg.Open<SharingDbContext>(o => new SharingDbContext(o));

    private async Task<List<string>> CodesIn(Guid tenant)
    {
        await using var db = Open();
        using (TenantInFlight.Use(tenant))
        {
            return await db.Set<SharedGrade>().Select(static g => g.Code).ToListAsync(Ct);
        }
    }

    private async Task<int> AcrossAsync()
    {
        await using var db = Open();
        using (TenantInFlight.Across())
        {
            return await db.Set<SharedGrade>().CountAsync(Ct);
        }
    }

    private async Task<(SharedGrade Diesel, SharedGrade Petrol)> GradesAsync()
    {
        await using var db = Open();
        var diesel = SharedGrade.Coded("diesel");
        var petrol = SharedGrade.Coded("petrol");
        db.AddRange(diesel, petrol);
        await db.SaveChangesAsync(Ct);
        return (diesel, petrol);
    }
}

// Db.Configure is process-wide, so the SQLite legs run in a collection that runs alone, as the servers' do.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteSharingParityTests() : SharingParityTests(ProviderLeg.Sqlite("sharing"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerSharingParityTests() : SharingParityTests(ProviderLeg.SqlServer("rask_e2e_sharing"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresSharingParityTests() : SharingParityTests(ProviderLeg.Postgres(SharingDbContext.Schema));
