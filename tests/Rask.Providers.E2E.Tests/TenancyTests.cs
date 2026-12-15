using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>A tenant-scoped aggregate: <c>IBelongsTo&lt;Agency&gt;</c>, nothing else configured.</summary>
public sealed class Ledger : Aggregate<Guid>, IBelongsTo<Agency>
{
    public global::Rask.Values.Timestamp CreatedAt { get; }
    public global::Rask.Values.Timestamp UpdatedAt { get; }

    private Ledger() { }

    public string Reference { get; private set; } = "";

    public static Ledger For(string reference) => new() { Reference = reference };

    public new void Delete() => base.Delete();
}

/// <summary>A table whose tenants are numbered: the declared property's type is the column's.</summary>
public sealed class Depot : Aggregate<int>, IBelongsTo<Agency>
{
    public global::Rask.Values.Timestamp CreatedAt { get; }
    public global::Rask.Values.Timestamp UpdatedAt { get; }

    private Depot() { }

    public int? TenantId { get; private set; }

    public string Name { get; private set; } = "";

    public static Depot Named(string name) => new() { Name = name };

    public new void Delete() => base.Delete();
}

/// <summary>
/// The shape the accounts table has: a NULLABLE tenant inside a unique index. This is the one the providers
/// disagree about, so it is modelled here rather than only reasoned about.
/// </summary>
public sealed class Member : Aggregate<Guid>
{
    public global::Rask.Values.Timestamp CreatedAt { get; }
    public global::Rask.Values.Timestamp UpdatedAt { get; }

    private Member() { }

    public string Email { get; private set; } = "";

    public Guid? Owner { get; private set; }

    public static Member For(string email, Guid? owner) =>
        new() { Email = email, Owner = owner };

    public new void Delete() => base.Delete();
}

public sealed class TenancyDbContext(DbContextOptions<TenancyDbContext> options)
    : DbContext(options), ITenantScoped
{
    public DbSet<Ledger> Ledgers => Set<Ledger>();

    public DbSet<Depot> Depots => Set<Depot>();

    public DbSet<Member> Members => Set<Member>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Ledger>().ToTable("Ledger", "tenancy");
        modelBuilder.Entity<Depot>().ToTable("Depots", "tenancy");

        modelBuilder.Entity<Member>(b =>
        {
            b.ToTable("Member", "tenancy");

            // Deliberately over the NULLABLE column, which is what Rask.Auth does NOT do. Pinning the
            // divergence is the point: this is the index TenantKey exists to avoid.
            b.HasIndex(m => new { m.Owner, m.Email }).IsUnique();
        });

        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
/// Tenancy against every engine Rask supports. The filter's SQL and the behaviour of NULL inside a unique
/// index are both provider-specific, and the second is the reason <c>TenantKey</c> exists at all.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PostgresTenancyTests
{
    private const string Schema = "tenancy";
    private readonly Guid _acme = Guid.NewGuid();
    private readonly Guid _globex = Guid.NewGuid();

    [Fact]
    public async Task A_tenant_sees_only_its_own_rows_and_Across_sees_all()
    {
        Assert.SkipUnless(Postgres.Available, Postgres.SkipReason);

        await using (var db = NewContext())
        {
            await Postgres.ResetSchemaAsync(db, Schema);

            using (TenantInFlight.Use(_acme))
            {
                db.Add(Ledger.For("ACME-1"));
                await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            using (TenantInFlight.Use(_globex))
            {
                db.Add(Ledger.For("GLOBEX-1"));
                await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            }
        }

        await using (var db = NewContext())
        {
            using (TenantInFlight.Use(_acme))
            {
                Assert.Equal(["ACME-1"], await db.Ledgers.Select(l => l.Reference).ToListAsync(cancellationToken: TestContext.Current.CancellationToken));
            }

            using (TenantInFlight.Use(_globex))
            {
                Assert.Equal(["GLOBEX-1"], await db.Ledgers.Select(l => l.Reference).ToListAsync(cancellationToken: TestContext.Current.CancellationToken));
            }

            using (TenantInFlight.Across())
            {
                Assert.Equal(2, await db.Ledgers.CountAsync(cancellationToken: TestContext.Current.CancellationToken));
            }
        }

        await using (var drop = NewContext())
        {
            await Postgres.DropSchemaAsync(drop, Schema);
        }
    }

    [Fact]
    public async Task Two_nulls_in_a_unique_index_are_distinct_here_which_is_why_TenantKey_exists()
    {
        Assert.SkipUnless(Postgres.Available, Postgres.SkipReason);

        await using var db = NewContext();
        await Postgres.ResetSchemaAsync(db, Schema);

        try
        {
            // PostgreSQL treats two NULLs as distinct, so BOTH rows are accepted — meaning a unique index
            // over a nullable tenant would let any number of administrators share one address. SQL Server
            // treats them as equal and would refuse the second. Same schema, opposite outcomes; Rask.Auth
            // indexes TenantKey, which folds the null to Guid.Empty, so neither behaviour applies.
            using (TenantInFlight.Across())
            {
                db.Add(Member.For("root@example.com", owner: null));
                await db.SaveChangesAsync(TestContext.Current.CancellationToken);

                db.Add(Member.For("root@example.com", owner: null));
                await db.SaveChangesAsync(TestContext.Current.CancellationToken);

                Assert.Equal(2, await db.Members.CountAsync(cancellationToken: TestContext.Current.CancellationToken));
            }
        }
        finally
        {
            await Postgres.DropSchemaAsync(db, Schema);
        }
    }

    // The interceptors are wired the way an application wires them — AddRaskData registers them and the
    // context adds them. Without that nothing stamps TenantId, every insert stores null, and the rows become
    // invisible to every tenant: the same shape as forgetting them and losing CreatedAt.
    private static TenancyDbContext NewContext() =>
        new(new DbContextOptionsBuilder<TenancyDbContext>()
            .UseRaskPostgresAt(Postgres.Required)
            .AddInterceptors(new AuditingInterceptor(TimeProvider.System))
            .Options);
}
