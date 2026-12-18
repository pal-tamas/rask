using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Providers.E2E.Tests;

/// <summary>A tenant's safe, holding drawers: the root of a tenant-scoped aggregate.</summary>
public sealed class Safe : Aggregate<Guid>, IDeletable, IBelongsTo<Agency>
{
    private readonly List<SafeDrawer> _drawers = [];

    private Safe() { }

    public string Name { get; private set; } = "";

    public IReadOnlyList<SafeDrawer> Drawers => _drawers;

    public static Safe Of(string name, params string[] drawers)
    {
        var safe = new Safe { Name = name };
        safe._drawers.AddRange(drawers.Select(SafeDrawer.Of));
        return safe;
    }
}

/// <summary>A drawer of a safe: a child, filtered through its safe and stamped with its tenant.</summary>
public sealed class SafeDrawer : Entity<Guid>
{
    private SafeDrawer() { }

    public string Label { get; private set; } = "";

    internal static SafeDrawer Of(string label) => new() { Label = label };
}

/// <summary>
///     The safes, with a way to make the tenant filter name a tenant other than the one in flight — the failure the read
///     guard is there for, which nothing in Rask produces on purpose.
/// </summary>
public sealed class SafeDbContext(DbContextOptions<SafeDbContext> options) : DbContext(options), ITenantScoped
{
    public const string Schema = "rask_tenant_guard";

    // The tenant the filter binds instead of the one in flight, for the test that sets it.
    private static readonly AsyncLocal<Guid?> Forced = new();

    Guid? ITenantScoped.CurrentTenant => Forced.Value ?? TenantInFlight.Resolve();

    /// <summary>Makes the filter of every read in this flow name <paramref name="tenant" /> until disposed.</summary>
    public static IDisposable FilterAs(Guid tenant)
    {
        Forced.Value = tenant;
        return new Restore();
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (string.Equals(Database.ProviderName, "Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal))
        {
            modelBuilder.HasDefaultSchema(Schema);
        }

        modelBuilder.Entity<Safe>();
        modelBuilder.Entity<SafeDrawer>();
        modelBuilder.ApplyRaskConventions(this);
    }

    private sealed class Restore : IDisposable
    {
        public void Dispose() => Forced.Value = null;
    }
}

/// <summary>
///     The tenant read guard on each provider: a read that would hand back another tenant's row throws
///     <see cref="TenantLeakBlocked" /> — tracked, untracked, projected, included — while an ordinary read, a read across
///     tenants and a test's <c>IgnoreQueryFilters()</c> pass, and parallel sessions of many tenants never see a foreign row.
/// </summary>
public abstract class TenantReadGuardParityTests(ProviderLeg leg) : ParityTests<SafeDbContext>(leg)
{
    private readonly Guid _acme = Guid.NewGuid();
    private readonly Guid _globex = Guid.NewGuid();

    [Fact]
    public async Task An_ordinary_read_in_a_tenant_sees_its_own_rows_on_every_path()
    {
        RequireServer();
        await SeedAsync();
        await using var db = Open();
        using var inAcme = TenantInFlight.Use(_acme);

        var tracked = await db.Set<Safe>().Include(s => s.Drawers).ToListAsync(Ct);
        var untracked = await db.Set<Safe>().AsNoTracking().Select(s => new { Safe = s, s.Name }).ToListAsync(Ct);
        var names = await db.Set<Safe>().Select(s => s.Name).ToListAsync(Ct);
        var drawers = await db.Set<SafeDrawer>().AsNoTracking().Select(d => d.Label).OrderBy(l => l).ToListAsync(Ct);

        Assert.Equal(["acme"], tracked.Select(s => s.Name));
        Assert.Equal(["a1", "a2"], tracked.Single().Drawers.Select(d => d.Label).Order());
        Assert.Equal(["acme"], untracked.Select(s => s.Safe.Name));
        Assert.Equal(["acme"], names);
        Assert.Equal(["a1", "a2"], drawers);
    }

    [Fact]
    public async Task A_read_across_tenants_and_a_tests_IgnoreQueryFilters_pass()
    {
        RequireServer();
        await SeedAsync();
        await using var db = Open();

        List<Safe> across;
        using (TenantInFlight.Across())
        {
            across = await db.Set<Safe>().AsNoTracking().Include(s => s.Drawers).ToListAsync(Ct);
        }

        List<string> ignored;
        using (TenantInFlight.Use(_acme))
        using (SafeDbContext.FilterAs(_globex))
        {
            ignored = await db.Set<Safe>().IgnoreQueryFilters().Select(s => s.Name).ToListAsync(Ct);
        }

        Assert.Equal(["acme", "globex"], across.Select(s => s.Name).Order());
        Assert.Equal(4, across.Sum(s => s.Drawers.Count));
        Assert.Equal(["acme", "globex"], ignored.Order());
    }

    [Fact]
    public async Task A_read_whose_filter_names_another_tenant_is_stopped_before_it_runs()
    {
        RequireServer();
        await SeedAsync();
        await using var db = Open();
        using var inAcme = TenantInFlight.Use(_acme);
        using var wrong = SafeDbContext.FilterAs(_globex);

        var entities = await Assert.ThrowsAsync<TenantLeakBlocked>(() => db.Set<Safe>().ToListAsync(Ct));
        var projected = await Assert.ThrowsAsync<TenantLeakBlocked>(() => db.Set<Safe>().Select(s => new { s.Name }).ToListAsync(Ct));
        var counted = await Assert.ThrowsAsync<TenantLeakBlocked>(() => db.Set<Safe>().CountAsync(Ct));

        Assert.All(new[] { entities, projected, counted }, blocked =>
        {
            Assert.Equal(_acme, blocked.Expected);
            Assert.Null(blocked.Found);
        });
    }

    // TA (2026-12-18): a Contains over an empty list is folded by EF to a WHERE that is false, and the tenant's parameter
    // goes with the rest of the predicate. Nothing can be read, so nothing can leak: the read returns nothing and the
    // guard stands aside — on every path.
    [Fact]
    public async Task A_read_whose_whole_filter_is_folded_to_false_by_an_empty_list_reads_nothing_and_is_not_a_leak()
    {
        RequireServer();
        await SeedAsync();
        await using var db = Open();
        using var inAcme = TenantInFlight.Use(_acme);
        string[] none = [];

        var tracked = await db.Set<Safe>().Where(s => none.Contains(s.Name)).ToListAsync(Ct);
        var projected = await db.Set<Safe>().Where(s => none.Contains(s.Name)).Select(s => new { s.Name }).ToListAsync(Ct);
        var counted = await db.Set<Safe>().CountAsync(s => none.Contains(s.Name), Ct);
        var included = await db.Set<Safe>().Include(s => s.Drawers).Where(s => none.Contains(s.Name)).ToListAsync(Ct);
        var drawers = await db.Set<SafeDrawer>().Where(d => none.Contains(d.Label)).Select(d => d.Label).ToListAsync(Ct);

        Assert.Empty(tracked);
        Assert.Empty(projected);
        Assert.Equal(0, counted);
        Assert.Empty(included);
        Assert.Empty(drawers);
    }

    // The same empty list, where the filter lost its tenant all the same: a false predicate inside a part of the read
    // proves nothing about the rest, which is still stopped.
    [Fact]
    public async Task A_read_whose_false_predicate_covers_only_part_of_it_is_still_stopped_when_its_filter_names_another_tenant()
    {
        RequireServer();
        await SeedAsync();
        await using var db = Open();
        using var inAcme = TenantInFlight.Use(_acme);
        using var wrong = SafeDbContext.FilterAs(_globex);
        string[] none = [];

        var partly = await Assert.ThrowsAsync<TenantLeakBlocked>(() =>
            db.Set<Safe>().Select(s => new { s.Name, Any = s.Drawers.Any(d => none.Contains(d.Label)) }).ToListAsync(Ct));
        var either = await Assert.ThrowsAsync<TenantLeakBlocked>(() =>
            db.Set<Safe>().Where(s => none.Contains(s.Name) || s.Name != "").Select(s => s.Name).ToListAsync(Ct));

        Assert.Equal(_acme, partly.Expected);
        Assert.Equal(_acme, either.Expected);
    }

    [Fact]
    public async Task A_filter_that_lifts_only_soft_delete_is_still_guarded()
    {
        RequireServer();
        await SeedAsync();
        await using var db = Open();
        using var inAcme = TenantInFlight.Use(_acme);
        using var wrong = SafeDbContext.FilterAs(_globex);

        var blocked = await Assert.ThrowsAsync<TenantLeakBlocked>(() =>
            db.Set<Safe>().IgnoreQueryFilters([ModelBuilderExtensions.SoftDeleteFilter]).ToListAsync(Ct));

        Assert.Equal(_acme, blocked.Expected);
    }

    [Fact]
    public async Task An_included_child_of_another_tenant_is_stopped_as_it_is_materialized()
    {
        RequireServer();
        await SeedAsync();
        await StampDrawersAsync(_globex);
        await using var db = Open();
        using var inAcme = TenantInFlight.Use(_acme);

        var included = await Assert.ThrowsAsync<TenantLeakBlocked>(() => db.Set<Safe>().Include(s => s.Drawers).ToListAsync(Ct));
        var untracked = await Assert.ThrowsAsync<TenantLeakBlocked>(() => db.Set<SafeDrawer>().AsNoTracking().ToListAsync(Ct));
        var projected = await Assert.ThrowsAsync<TenantLeakBlocked>(() =>
            db.Set<SafeDrawer>().Select(d => new { Drawer = d, d.Label }).ToListAsync(Ct));

        Assert.All(new[] { included, untracked, projected }, blocked =>
        {
            Assert.Equal(nameof(SafeDrawer), blocked.Table);
            Assert.Equal(_acme, blocked.Expected);
            Assert.Equal(_globex, blocked.Found);
        });
    }

    [Fact]
    public async Task Parallel_sessions_of_many_tenants_never_see_a_foreign_row()
    {
        RequireServer();
        var tenants = Enumerable.Range(0, 8).Select(_ => Guid.NewGuid()).ToArray();
        await using (var seed = Open())
        {
            foreach (var tenant in tenants)
            {
                using var inIt = TenantInFlight.Use(tenant);
                seed.Add(Safe.Of(tenant.ToString(), tenant + "/1", tenant + "/2"));
                await seed.SaveChangesAsync(Ct);
            }
        }

        var reads = Enumerable.Range(0, 64).Select(i => Task.Run(async () =>
        {
            var tenant = tenants[i % tenants.Length];
            using var inIt = TenantInFlight.Use(tenant);
            await using var db = Open();
            var safes = await db.Set<Safe>().AsNoTracking().Include(s => s.Drawers).ToListAsync(Ct);
            var labels = await db.Set<SafeDrawer>().Select(d => d.Label).ToListAsync(Ct);
            return (Tenant: tenant, Safes: safes.Select(s => s.Name).ToList(), Labels: labels);
        }, Ct));
        var seen = await Task.WhenAll(reads);

        Assert.All(seen, read =>
        {
            Assert.Equal([read.Tenant.ToString()], read.Safes);
            Assert.Equal(2, read.Labels.Count);
            Assert.All(read.Labels, label => Assert.StartsWith(read.Tenant.ToString(), label, StringComparison.Ordinal));
        });
    }

    private protected override SafeDbContext Open() => Leg.Open<SafeDbContext>(o => new SafeDbContext(o));

    private async Task SeedAsync()
    {
        await using var db = Open();
        using (TenantInFlight.Use(_acme))
        {
            db.Add(Safe.Of("acme", "a1", "a2"));
            await db.SaveChangesAsync(Ct);
        }

        using (TenantInFlight.Use(_globex))
        {
            db.Add(Safe.Of("globex", "g1", "g2"));
            await db.SaveChangesAsync(Ct);
        }
    }

    // Writes every drawer's own tenant column as tenant — a child whose stamp disagrees with its safe, which its filter,
    // reading through the safe, does not see.
    private async Task StampDrawersAsync(Guid tenant)
    {
        await using var db = Open();
        var type = db.Model.FindEntityType(typeof(SafeDrawer))!;
        var column = type.FindProperty(Columns.TenantId)!;
        var table = StoreObjectIdentifier.Table(type.GetTableName()!, type.GetSchema());
        var sql = db.GetService<ISqlGenerationHelper>();
        var value = column.GetTypeMapping().Converter?.ConvertToProvider(tenant) ?? tenant;
        // Names from the model, delimited by the provider; the value is a parameter.
        var update = "UPDATE " + sql.DelimitIdentifier(table.Name, table.Schema) + " SET " +
                     sql.DelimitIdentifier(column.GetColumnName(table)!) + " = {0}";
        using var across = TenantInFlight.Across();

        await db.Database.ExecuteSqlRawAsync(update, [value], Ct);
    }
}

public sealed class SqliteTenantReadGuardParityTests() : TenantReadGuardParityTests(ProviderLeg.Sqlite("tenant-guard"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerTenantReadGuardParityTests() : TenantReadGuardParityTests(ProviderLeg.SqlServer("rask_e2e_tenant_guard"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresTenantReadGuardParityTests() : TenantReadGuardParityTests(ProviderLeg.Postgres(SafeDbContext.Schema));
