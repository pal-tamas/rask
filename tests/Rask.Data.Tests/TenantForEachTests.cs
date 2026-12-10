using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Rask.Data.Tests;

/// <summary>
///     <c>await Tenant.Where(t =&gt; …).ForEach(t =&gt; …)</c>: a walk over the app's tenants runs each step inside its
///     tenant, as the system — the loop a recurring job or a data step writes, with no <c>Tenant.Use</c> of its own.
/// </summary>
public sealed class TenantForEachTests : IDisposable
{
    private static readonly Guid Acme = new("6b1f3c2e-0d4a-4f7e-9c11-0000000000a1");
    private static readonly Guid Globex = new("6b1f3c2e-0d4a-4f7e-9c11-0000000000b2");
    private static readonly Guid Initech = new("6b1f3c2e-0d4a-4f7e-9c11-0000000000c3");

    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        CurrentRows.Reset();
        _sqlite.Dispose();
    }

    [Fact]
    public async Task Each_step_of_a_walk_over_the_tenants_runs_in_the_tenant_it_was_handed()
    {
        await using var database = await StartAsync();
        await SeedAsync(database);
        var seen = new List<(Guid Shop, Guid? InFlight)>();

        await GuidShop.Where(s => !s.Archived).ForEach(s => seen.Add((s.Id, TenantInFlight.Key)));

        Assert.Equal([Acme, Globex], seen.Select(static s => s.Shop).Order());
        Assert.All(seen, static s => Assert.Equal(s.Shop, s.InFlight));
    }

    [Fact]
    public async Task A_write_inside_the_step_lands_in_that_tenant_and_no_other()
    {
        await using var database = await StartAsync();
        await SeedAsync(database);

        await GuidShop.Where(s => !s.Archived).ForEach(async s =>
            await GeneratedModelWrites.Create(Ledger.For($"for {s.Name}"), cancellationToken: Token));

        Assert.Equal(["for Acme"], await ReferencesAsync(database, Acme));
        Assert.Equal(["for Globex"], await ReferencesAsync(database, Globex));
        Assert.Empty(await ReferencesAsync(database, Initech));
    }

    [Fact]
    public async Task The_query_s_filter_leaves_an_archived_tenant_out_of_the_walk()
    {
        await using var database = await StartAsync();
        await SeedAsync(database);
        var walked = new List<string>();

        await GuidShop.Where(s => !s.Archived).ForEach(s => walked.Add(s.Name));

        Assert.DoesNotContain("Initech", walked);
        Assert.Equal(2, walked.Count);
    }

    [Fact]
    public async Task The_step_runs_as_the_system_with_nobody_signed_in_and_puts_the_caller_back_after()
    {
        await using var database = await StartAsync();
        await SeedAsync(database);
        using var signedIn = Current.UsePrincipal(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "ops")], "Test")));
        var principals = new List<ClaimsPrincipal?>();

        await GuidShop.Where(s => !s.Archived).ForEach(_ => principals.Add(Current.Principal));

        Assert.Equal(2, principals.Count);
        Assert.All(principals, Assert.Null);
        Assert.Equal("ops", Current.Principal?.Identity?.Name);
        Assert.Null(TenantInFlight.Key);
    }

    [Fact]
    public async Task A_step_that_throws_stops_the_walk_keeps_what_was_saved_and_puts_the_caller_back()
    {
        await using var database = await StartAsync();
        await SeedAsync(database);
        var caller = Guid.NewGuid();
        using var ops = Current.UsePrincipal(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "ops")], "Test")));
        using var callersTenant = TenantInFlight.Use(caller);
        var walked = new List<string>();

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => GuidShop.Where(_ => true).ForEach(async s =>
        {
            walked.Add(s.Name);
            await GeneratedModelWrites.Create(Ledger.For($"for {s.Name}"), cancellationToken: Token);
            if (s.Id == Globex)
            {
                throw new InvalidOperationException("Globex's books do not add up");
            }
        }));

        Assert.Equal("Globex's books do not add up", thrown.Message);
        Assert.Equal(["Acme", "Globex"], walked); // Initech, after it, is never handed out
        Assert.Equal(["for Acme"], await ReferencesAsync(database, Acme));
        Assert.Equal(["for Globex"], await ReferencesAsync(database, Globex)); // saved before the throw, and kept
        Assert.Empty(await ReferencesAsync(database, Initech));
        Assert.False(Current.IsSystem);
        Assert.Equal("ops", Current.Principal?.Identity?.Name);
        Assert.Equal(caller, TenantInFlight.Key);
    }

    [Fact]
    public async Task A_walk_cancelled_in_one_tenant_s_step_hands_out_no_further_tenant()
    {
        await using var database = await StartAsync();
        await SeedAsync(database);
        using var stop = new CancellationTokenSource();
        using var work = Ambient.Enter(stop.Token);
        var walked = new List<string>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => GuidShop.Where(_ => true).ForEach(async s =>
        {
            walked.Add(s.Name);
            await GeneratedModelWrites.Create(Ledger.For($"for {s.Name}"), cancellationToken: Token);
            await stop.CancelAsync();
        }));

        Assert.Equal(["Acme"], walked);
        Assert.Equal(["for Acme"], await ReferencesAsync(database, Acme));
        Assert.Empty(await ReferencesAsync(database, Globex));
        Assert.False(Current.IsSystem);
        Assert.Null(TenantInFlight.Key);
    }

    [Fact]
    public async Task A_walk_over_no_tenants_never_runs_its_step()
    {
        await using var database = await StartAsync();
        var walked = 0;

        await GuidShop.Where(_ => true).ForEach(_ => walked++);

        Assert.Equal(0, walked);
        Assert.False(Current.IsSystem);
    }

    [Fact]
    public async Task Every_line_a_tenant_s_step_logs_says_it_runs_as_the_system()
    {
        var logs = new CapturedLogs();
        await using var database = await StartAsync(s => s.AddSingleton<ILoggerProvider>(logs));
        await SeedAsync(database);
        using var ops = Current.UsePrincipal(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "ops")], "Test")));

        await GuidShop.Where(s => !s.Archived).ForEach(s =>
            Current.Service<ILoggerFactory>().CreateLogger("Shop.Rounds").LogInformation("Closed the day for {Shop}", s.Name));
        Current.Service<ILoggerFactory>().CreateLogger("Shop.Rounds").LogInformation("Walk done");

        var lines = logs.Entries.Where(static e => e.Category == "Shop.Rounds").ToList();
        Assert.Equal(3, lines.Count);
        Assert.All(lines.Take(2), static line => Assert.Contains("actor=system", line.Scopes));
        Assert.DoesNotContain("actor=system", lines[2].Scopes); // the caller's own line, after the walk, is not the system's
    }

    private static async Task<List<string>> ReferencesAsync(TestDatabase database, Guid tenant)
    {
        using (TenantInFlight.Use(tenant))
        {
            return await database.Context.Set<Ledger>().AsNoTracking().Select(l => l.Reference).ToListAsync(Token);
        }
    }

    [Fact]
    public async Task A_write_the_callers_rights_would_refuse_is_the_systems_and_not_asked()
    {
        await using var database = await StartAsync();
        await SeedAsync(database);
        using var sailor = Current.UsePrincipal(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "sailor")], "Test")));
        var system = new List<bool>();

        await GuidShop.Where(s => !s.Archived).ForEach(async s =>
        {
            system.Add(Current.IsSystem);
            await Lantern.New(s.Name, 1).Save(cancellationToken: Token);
        });

        Assert.Equal([true, true], system);
        Assert.Equal(2, await database.Context.Set<Lantern>().CountAsync(Token));
        Assert.False(Current.IsSystem);
    }

    // Not async: the database and the tenant's registration bind the test's own flow, which an awaited helper's would not.
    private Task<TestDatabase> StartAsync(Action<IServiceCollection>? services = null)
    {
        // GuidShop is the app's tenant here, as the generated registration of the aggregate that says ITenant names it.
        CurrentRows.Use(new CurrentRow<GuidShopRead, Guid>(
            CurrentRowKind.Tenant, typeof(GuidShop), static key => row => row.Id == key, static row => row.Id));
        return TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), services: services, cancellationToken: Token);
    }

    private static async Task SeedAsync(TestDatabase database)
    {
        var closed = GuidShop.Open(Initech, "Initech");
        closed.Archive();
        database.Context.AddRange(GuidShop.Open(Acme, "Acme"), GuidShop.Open(Globex, "Globex"), closed);
        await database.Context.SaveChangesAsync(Token);
        database.Context.ChangeTracker.Clear();
    }
}
