using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>A tenant-scoped aggregate: <c>IBelongsTo&lt;GuidShop&gt;</c> on the class, and it never mentions the tenant again.</summary>
public sealed class Ledger : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    private readonly List<LedgerEntry> _entries = [];

    private Ledger() { }

    public string Reference { get; private set; } = "";

    public IReadOnlyCollection<LedgerEntry> Entries => _entries;

    public static Ledger For(string reference) => new() { Reference = reference };

    public LedgerEntry Add(string description)
    {
        var entry = LedgerEntry.For(description);
        _entries.Add(entry);
        return entry;
    }

    public new void Delete() => base.Delete();
}

/// <summary>A child. It names nothing, takes its root's tenancy, and belongs to its tenant through its root.</summary>
public sealed class LedgerEntry : Entity<Guid>
{
    private LedgerEntry() { }

    public string Description { get; private set; } = "";

    internal static LedgerEntry For(string description) =>
        new() { Description = description };
}

/// <summary>A tenant-scoped aggregate that READS its tenant, so it declares the column itself.</summary>
public sealed class Vault : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    private Vault() { }

    public Guid? TenantId { get; private set; }

    public string Code { get; private set; } = "";

    public static Vault For(string code) => new() { Code = code };

    public new void Delete() => base.Delete();
}

/// <summary>Not partitioned, but it keeps a tenant as data of its own — the shape a queue's rows have.</summary>
/// <remarks>The shape RASK375 refuses in an app; suppressed here to pin what the data layer does with it all the same.</remarks>
#pragma warning disable RASK375 // the refused shape, kept to pin that a member's name alone never filters
public sealed class Haulier : Aggregate<Guid>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    private Haulier() { }

    public Guid? TenantId { get; private set; }

    public string Name { get; private set; } = "";

    public static Haulier For(string name, Guid? tenant) => new() { Name = name, TenantId = tenant };

    public new void Delete() => base.Delete();
}
#pragma warning restore RASK375

/// <summary>A ledger's reference and the tenant it belongs to, read across tenants.</summary>
public sealed record LedgerOwner(string Reference, Guid? Tenant);

/// <summary>An aggregate that does not say <c>IBelongsTo</c>, so it is one table for everybody.</summary>
public sealed class RateCard : Aggregate<Guid>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    private RateCard() { }

    public string Country { get; private set; } = "";

    public static RateCard For(string country) => new() { Country = country };

    public new void Delete() => base.Delete();
}

/// <summary>
/// <c>IBelongsTo</c> on the class partitions a table by tenant: a <c>TenantId</c> column, a query filter no read can
/// compose away, and a stamp on insert.
/// </summary>
/// <remarks>
/// The filter reaches the current tenant through an instance member of the context, and that is load-bearing
/// rather than a style choice. A query filter is compiled into the CACHED model, so a static read is
/// evaluated once and inlined into the SQL as a literal — measured before this was written: the second tenant
/// to query saw the first tenant's rows, with the first tenant's id sitting in the SQL as a constant.
/// </remarks>
public sealed class TenancyTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly Guid _acme = Guid.NewGuid();
    private readonly Guid _globex = Guid.NewGuid();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task Only_a_table_that_asked_carries_a_tenant_and_a_child_takes_its_roots_answer()
    {
        await using var database = await StartDatabaseAsync();
        var model = database.Context.Model;

        Assert.NotNull(model.FindEntityType(typeof(Ledger))!.FindProperty(Columns.TenantId));

        // The child never says anything: it is part of the aggregate, so it belongs to the root's tenant — it keeps
        // the root's tenant in a nullable column of its own, and LedgerEntry.Where(…) still asks the root (#1251).
        var entry = model.FindEntityType(typeof(LedgerEntry))!;
        Assert.True(entry.FindProperty(Columns.TenantId) is { IsNullable: true });
        Assert.Contains(entry.GetDeclaredQueryFilters(), f => f.Key == "Tenant");

        // A table that said nothing has no such column at all.
        Assert.Null(model.FindEntityType(typeof(RateCard))!.FindProperty(Columns.TenantId));
    }

    [Fact]
    public async Task A_tenant_sees_only_its_own_rows()
    {
        await using var database = await StartDatabaseAsync();

        await SaveAsync(database, _acme, "ACME-1");
        await SaveAsync(database, _globex, "GLOBEX-1");

        using (TenantInFlight.Use(_acme))
        {
            Assert.Equal(["ACME-1"], await Ledger.Select(l => l.Reference));
        }

        using (TenantInFlight.Use(_globex))
        {
            Assert.Equal(["GLOBEX-1"], await Ledger.Select(l => l.Reference));
        }
    }

    [Fact]
    public async Task An_insert_stamps_the_root_and_the_child_is_read_through_it()
    {
        await using var database = await StartDatabaseAsync();

        using (TenantInFlight.Use(_acme))
        {
            var ledger = Ledger.For("ACME-1");
            ledger.Add("widgets");
            database.Context.Add(ledger);
            await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

            Assert.Equal(_acme, TenantOf(database, ledger));
            Assert.Equal(["widgets"], await LedgerEntry.Select(e => e.Description));
        }

        using (TenantInFlight.Use(_globex))
        {
            Assert.Empty(await LedgerEntry.Select(e => e.Description));
        }
    }

    [Fact]
    public async Task A_read_with_no_tenant_throws_rather_than_returning_nothing()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(database, _acme, "ACME-1");

        // Returning nothing would be safe and indistinguishable from an empty database, which is the failure
        // that keeps costing this codebase; returning everything would be the leak.
        using (TenantInFlight.None())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(async () => await Ledger.All);
        }
    }

    [Fact]
    public async Task Across_sees_every_tenant()
    {
        await using var database = await StartDatabaseAsync();

        await SaveAsync(database, _acme, "ACME-1");
        await SaveAsync(database, _globex, "GLOBEX-1");

        using (TenantInFlight.Across())
        {
            Assert.Equal(
                ["ACME-1", "GLOBEX-1"],
                (await Ledger.Select(l => l.Reference)).Order(StringComparer.Ordinal));
        }
    }

    [Fact]
    public async Task A_read_across_tenants_tells_whose_row_each_one_is()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(database, _acme, "ACME-1");
        await SaveAsync(database, _globex, "GLOBEX-1");

        IReadOnlyList<LedgerOwner> owners;
        using (TenantInFlight.Across())
        {
            owners = await Ledger.OrderBy(l => l.Reference).Select(l => new LedgerOwner(l.Reference, l.TenantId));
        }

        Assert.Equal([new LedgerOwner("ACME-1", _acme), new LedgerOwner("GLOBEX-1", _globex)], owners);
    }

    [Fact]
    public async Task IgnoreQueryFilters_in_a_test_reads_every_tenants_rows()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(database, _acme, "ACME-1");
        await SaveAsync(database, _globex, "GLOBEX-1");

        using var acme = TenantInFlight.Use(_acme);
        var every = await Ledger.IgnoreQueryFilters().Select(l => l.Reference);

        // Test-only (Rask.Testing.Data): the app's own code has no IgnoreQueryFilters, and crosses with Across("why").
        Assert.Equal(["ACME-1", "GLOBEX-1"], every.Order(StringComparer.Ordinal));
        Assert.Equal(["ACME-1"], await Ledger.Where(l => l.Reference != "").Select(l => l.Reference));
    }

    [Fact]
    public async Task A_row_cannot_move_to_another_tenant()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(database, _acme, "ACME-1");

        using (TenantInFlight.Use(_acme))
        {
            var ledger = await database.Context.Set<Ledger>().SingleAsync(l => l.Id == id, cancellationToken: TestContext.Current.CancellationToken);
            database.Context.Entry(ledger).Property(Columns.TenantId).CurrentValue = _globex;

            // The query filter already stops you LOADING another tenant's row. This catches what it cannot:
            // a row whose TenantId is reassigned in code, saved into a tenant it never belonged to.
            await Assert.ThrowsAsync<InvalidOperationException>(() => database.Context.SaveChangesAsync(TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task A_read_inside_a_session_scope_sees_that_sessions_tenant()
    {
        await using var database = await StartDatabaseAsync();

        await SaveAsync(database, _acme, "ACME-1");
        await SaveAsync(database, _globex, "GLOBEX-1");

        // What the host does around a live session's work: the session's own services become ambient, and a
        // read — a static call, outside any DI scope — resolves the tenant of the user that session is for.
        using (Db.UseScope(ScopeFor(_acme)))
        {
            Assert.Equal(["ACME-1"], await Ledger.Select(l => l.Reference));
        }

        using (Db.UseScope(ScopeFor(_globex)))
        {
            Assert.Equal(["GLOBEX-1"], await Ledger.Select(l => l.Reference));
        }
    }

    [Fact]
    public async Task A_session_scope_does_not_outlive_itself()
    {
        await using var database = await StartDatabaseAsync();
        await SaveAsync(database, _acme, "ACME-1");

        using (Db.UseScope(ScopeFor(_acme)))
        {
            Assert.Single(await Ledger.All);
        }

        // The failure this guards against is the worst one available: a scope that leaked past the work it
        // bracketed would hand the NEXT session the previous user's tenant.
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await Ledger.All);
    }

    [Fact]
    public async Task A_nested_scope_restores_exactly_what_it_replaced()
    {
        await using var database = await StartDatabaseAsync();

        await SaveAsync(database, _acme, "ACME-1");
        await SaveAsync(database, _globex, "GLOBEX-1");

        // A handler's dispatch renders, so the scope is entered inside itself.
        using (Db.UseScope(ScopeFor(_acme)))
        {
            using (Db.UseScope(ScopeFor(_globex)))
            {
                Assert.Equal(["GLOBEX-1"], await Ledger.Select(l => l.Reference));
            }

            Assert.Equal(["ACME-1"], await Ledger.Select(l => l.Reference));
        }
    }

    [Fact]
    public async Task An_explicit_scope_beats_the_signed_in_user()
    {
        await using var database = await StartDatabaseAsync();

        await SaveAsync(database, _acme, "ACME-1");
        await SaveAsync(database, _globex, "GLOBEX-1");

        // A background job runs for the tenant its own row recorded, not for whoever enqueued it.
        using (Db.UseScope(ScopeFor(_acme)))
        using (TenantInFlight.Use(_globex))
        {
            Assert.Equal(["GLOBEX-1"], await Ledger.Select(l => l.Reference));
        }
    }

    [Fact]
    public async Task An_insert_takes_the_signed_in_users_tenant_with_no_scope_opened()
    {
        await using var database = await StartDatabaseAsync();

        // The shape of every write a signed-in page makes: the session is ambient, nobody opened Tenant.Use.
        // Reads already filtered by the principal's tenant; the insert stamp must agree with them, or the
        // page can list its tenant's rows and cannot add one.
        using (Db.UseScope(ScopeFor(_acme)))
        {
            var ledger = Ledger.For("ACME-1");
            database.Context.Add(ledger);
            await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

            Assert.Equal(_acme, TenantOf(database, ledger));
            Assert.Equal(["ACME-1"], await Ledger.Select(l => l.Reference));
        }
    }

    [Fact]
    public async Task A_table_that_does_not_declare_its_tenant_keeps_it_as_a_shadow_column()
    {
        await using var database = await StartDatabaseAsync();

        var column = database.Context.Model.FindEntityType(typeof(Ledger))!.FindProperty(Columns.TenantId)!;

        Assert.True(column.IsShadowProperty());
        Assert.Equal(typeof(Guid?), column.ClrType);
        Assert.Equal("tenant_id", column.GetColumnName());
    }

    [Fact]
    public async Task A_table_that_declares_its_tenant_maps_that_property_to_the_same_column()
    {
        await using var database = await StartDatabaseAsync();

        var column = database.Context.Model.FindEntityType(typeof(Vault))!.FindProperty(Columns.TenantId)!;

        Assert.False(column.IsShadowProperty());
        Assert.Equal(typeof(Guid?), column.ClrType);
        Assert.Equal("tenant_id", column.GetColumnName());
    }

    [Fact]
    public async Task A_declared_tenant_reads_the_stamp_after_the_save_and_after_a_load()
    {
        await using var database = await StartDatabaseAsync();
        var vault = Vault.For("V-1");

        using (TenantInFlight.Use(_acme))
        {
            database.Context.Add(vault);
            await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
            database.Context.ChangeTracker.Clear();
            var loaded = await database.Context.Set<Vault>().SingleAsync(TestContext.Current.CancellationToken);

            Assert.Equal(_acme, vault.TenantId);
            Assert.Equal(_acme, loaded.TenantId);
        }
    }

    [Fact]
    public async Task A_bulk_insert_that_skips_change_tracking_stamps_the_tenant_in_flight()
    {
        await using var database = await StartDatabaseAsync();
        var vaults = new[] { Vault.For("V-1"), Vault.For("V-2") };

        using (TenantInFlight.Use(_acme))
        {
            await database.Context.BulkInsert(vaults, o => o.SkipChangeTracking = true, TestContext.Current.CancellationToken);
        }

        using (TenantInFlight.Use(_acme))
        {
            Assert.Equal(["V-1", "V-2"], (await Vault.Select(v => v.Code)).Order(StringComparer.Ordinal));
        }

        Assert.All(vaults, v => Assert.Equal(_acme, v.TenantId));
    }

    [Fact]
    public async Task A_bulk_insert_that_skips_change_tracking_refuses_a_tenant_scoped_row_with_no_tenant()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAnyAsync<Exception>(() =>
            database.Context.BulkInsert([Vault.For("V-1")], o => o.SkipChangeTracking = true, TestContext.Current.CancellationToken));

        Assert.IsNotType<DbUpdateException>(refused);
        using (TenantInFlight.Across())
        {
            Assert.Empty(await Vault.Select(v => v.Code));
        }
    }

    [Fact]
    public async Task A_table_that_declares_its_tenant_is_filtered_like_any_other()
    {
        await using var database = await StartDatabaseAsync();

        foreach (var (tenant, code) in new[] { (_acme, "V-ACME"), (_globex, "V-GLOBEX") })
        {
            using (TenantInFlight.Use(tenant))
            {
                database.Context.Add(Vault.For(code));
                await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
            }
        }

        using (TenantInFlight.Use(_globex))
        {
            Assert.Equal(["V-GLOBEX"], await Vault.Select(v => v.Code));
        }
    }

    [Fact]
    public async Task A_row_that_declares_its_tenant_cannot_move_to_another_tenant_either()
    {
        await using var database = await StartDatabaseAsync();
        var vault = Vault.For("V-1");

        using (TenantInFlight.Use(_acme))
        {
            database.Context.Add(vault);
            await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
            database.Context.Entry(vault).Property(v => v.TenantId).CurrentValue = _globex;

            await Assert.ThrowsAsync<InvalidOperationException>(() => database.Context.SaveChangesAsync(TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task A_set_write_cannot_move_rows_to_another_tenant()
    {
        await using var database = await StartDatabaseAsync();
        using (TenantInFlight.Use(_acme))
        {
            database.Context.Add(Vault.For("V-1"));
            await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        InvalidOperationException refused;
        using (TenantInFlight.Use(_acme))
        {
            refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Vault.Where(v => v.Code == "V-1").ExecuteUpdate(s => s.SetProperty(v => v.TenantId, _globex), TestContext.Current.CancellationToken));
        }

        Assert.Contains("would move rows to another tenant", refused.Message, StringComparison.Ordinal);
        using (TenantInFlight.Use(_acme))
        {
            Assert.Equal(["V-1"], await Vault.Select(v => v.Code));
        }
    }

    [Fact]
    public async Task A_row_whose_tenant_is_a_shadow_guid_is_not_saved_from_another_tenant_either()
    {
        await using var database = await StartDatabaseAsync();
        var id = await SaveAsync(database, _acme, "ACME-1");
        Ledger loaded;
        using (TenantInFlight.Use(_acme))
        {
            loaded = await database.Context.Set<Ledger>().SingleAsync(l => l.Id == id, TestContext.Current.CancellationToken);
        }

        loaded.Add("carriage");
        using (TenantInFlight.Use(_globex))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => database.Context.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        database.Context.ChangeTracker.Clear();
        using (TenantInFlight.Across())
        {
            Assert.Equal(0, await LedgerEntry.Count(cancellationToken: TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task A_new_row_that_names_a_tenant_itself_is_saved_inside_Across_and_refused_in_another_tenant()
    {
        await using var database = await StartDatabaseAsync();
        AddNamingAcme(database, "V-1");

        using (TenantInFlight.Use(_globex))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => database.Context.SaveChangesAsync(TestContext.Current.CancellationToken));
        }

        // The refused row is let go with its save, as a request's context would be: it is added again.
        AddNamingAcme(database, "V-1");
        using (TenantInFlight.Across())
        {
            await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        using (TenantInFlight.Use(_acme))
        {
            Assert.Equal(["V-1"], await Vault.Select(v => v.Code));
        }
    }

    private void AddNamingAcme(TestDatabase database, string code)
    {
        var vault = Vault.For(code);
        database.Context.Add(vault);
        database.Context.Entry(vault).Property(v => v.TenantId).CurrentValue = _acme;
    }

    // Its TenantId is its own data: no tenant in flight says anything about who may change it.
    [Fact]
    public async Task A_row_of_a_table_that_is_not_partitioned_is_saved_whatever_tenant_is_in_flight()
    {
        await using var database = await StartDatabaseAsync();
        var haulier = Haulier.For("acme", _acme);
        database.Context.Add(haulier);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        database.Context.Remove(haulier);
        using (TenantInFlight.Use(_globex))
        {
            await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Empty(await Haulier.Select(c => c.Name));
    }

    [Fact]
    public async Task A_tenant_declared_on_a_table_that_is_not_partitioned_is_an_ordinary_column()
    {
        await using var database = await StartDatabaseAsync();

        // No tenant in flight at all: nothing stamps the row, nothing demands a tenant, nothing filters it.
        database.Context.AddRange(Haulier.For("host", tenant: null), Haulier.For("acme", _acme));
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var hauliers = await Haulier.Select(c => c.Name);

        Assert.Equal(["acme", "host"], hauliers.Order(StringComparer.Ordinal));
        Assert.NotNull(database.Context.Model.FindEntityType(typeof(Haulier))!.FindProperty(Columns.TenantId));
        Assert.Empty(database.Context.Model.FindEntityType(typeof(Haulier))!.GetDeclaredQueryFilters());
    }

    // The stamp of a row that does not declare its tenant: the column is a shadow one, read through the entry.
    private static object? TenantOf(TestDatabase database, object row) =>
        database.Context.Entry(row).Property(Columns.TenantId).CurrentValue;

    private static IServiceProvider ScopeFor(Guid tenant) => new StubScope(new StubTenantSource(tenant));

    private sealed class StubTenantSource(Guid tenant) : IPrincipalSource
    {
        public ClaimsPrincipal? Current { get; } =
            new(new ClaimsIdentity([new Claim(TenantInFlight.ClaimType, tenant.ToString())], "Test"));
    }

    private sealed class StubScope(IPrincipalSource source) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IPrincipalSource) ? source : null;
    }

    private async Task<Guid> SaveAsync(TestDatabase database, Guid tenant, string reference)
    {
        using (TenantInFlight.Use(tenant))
        {
            var ledger = Ledger.For(reference);
            database.Context.Add(ledger);
            await database.Context.SaveChangesAsync();
            return ledger.Id;
        }
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
