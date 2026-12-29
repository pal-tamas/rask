using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data.Tests;

// Which of a Create's rules each load of many rows asks, pinned so https://rask.sh/docs/guides/data-writes/ stays true. X.Import goes through
// the aggregate — every rule New + Save() asks, which is not the roles of Create: those guard the entry a user calls.
// BulkInsert is not a Create either: it never asks the roles of Create; through the
// change tracker the save's interceptors still stamp the tenant, ask Validate() and publish the events, and the fast
// path (SkipChangeTracking) keeps only the tenant stamp — no Validate(), and events refused rather than lost.
public sealed class BulkRulesTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly Guid _acme = Guid.NewGuid();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Import_is_not_asked_the_role_of_Create_as_New_and_Save_are_not()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Deckhand"));
        using var acme = TenantInFlight.Use(_acme);

        await Cask.Import(["A-1", "A-2"], static m => Cask.Built(m, 10, null), cancellationToken: Token);

        Assert.Equal(new[] { 10, 10 }, await StoredWeightsAsync());
    }

    [Fact]
    public async Task Import_stamps_the_tenant_asks_Validate_and_publishes_each_event_once()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Stevedore"));
        using var acme = TenantInFlight.Use(_acme);
        using var events = Events.Fake();

        var result = await Cask.Import([("A-1", 10), ("A-2", 5000), ("A-3", 20)], static r => Cask.Built(r.Item1, r.Item2, null),
            static o => o.OnInvalid = ImportFailure.Collect, Token);

        Assert.Equal(2, result.Inserted);
        Assert.Equal(Cask.TooHeavy, Assert.Single(Assert.Single(result.Failures).Refusal.Failures).Message);
        Assert.Equal(new[] { 10, 20 }, await StoredWeightsAsync());
        events.Published<CaskLoaded>().Twice();
    }

    [Fact]
    public async Task BulkInsert_is_not_a_Create_and_asks_none_of_its_roles()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Deckhand"));
        using var acme = TenantInFlight.Use(_acme);

        await database.Context.BulkInsert([Cask.Built("A-1", 10, null), Cask.Built("A-2", 20, null)], cancellationToken: Token);

        Assert.Equal(new[] { 10, 20 }, await StoredWeightsAsync());
    }

    [Fact]
    public async Task BulkInsert_through_the_change_tracker_asks_Validate_and_publishes_the_events()
    {
        await using var database = await StartDatabaseAsync();
        using var acme = TenantInFlight.Use(_acme);
        using var events = Events.Fake();
        await database.Context.BulkInsert([Cask.Built("A-1", 10, null)], cancellationToken: Token);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() =>
            database.Context.BulkInsert([Cask.Built("A-2", 5000, null)], cancellationToken: Token));

        Assert.Equal(Cask.TooHeavy, Assert.Single(refused.Failures).Message);
        Assert.Equal(new[] { 10 }, await StoredWeightsAsync());
        events.Published<CaskLoaded>().Once();
    }

    [Fact]
    public async Task BulkInsert_skipping_change_tracking_stamps_the_tenant_but_asks_no_Validate()
    {
        await using var database = await StartDatabaseAsync();
        using var acme = TenantInFlight.Use(_acme);
        var cask = Cask.Built("A-1", 5000, null);
        cask.ClearDomainEvents();

        await database.Context.BulkInsert([cask], static o => o.SkipChangeTracking = true, Token);

        Assert.Equal(new[] { 5000 }, await StoredWeightsAsync());
        Assert.Equal(_acme, cask.TenantId);
    }

    private static async Task<int[]> StoredWeightsAsync()
    {
        using (TenantInFlight.Across())
        {
            return [.. (await Cask.Select(static c => c.Weight)).Order()];
        }
    }

    private static ClaimsPrincipal Signed(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    // The batch writes (Import) is going — one save is one aggregate — so their tests run with the check off.
    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(
            o => o.UseSqlite(_sqlite.ConnectionString),
            services: static s => s.Configure<RaskDataOptions>(static o => o.OneAggregatePerTransaction = AggregatePolicy.Off));
}
