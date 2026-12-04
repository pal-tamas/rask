using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// A loader's batch — Cask.New(…) for each row, every Save() inside ONE Db.Transaction, or all staged on one context and
// saved once — asks exactly what a single Cask.Create(…) asks: the tenant, the roles of Create, the value objects'
// rules, Validate(), and the events, published after the commit. A refusal anywhere rolls the whole batch back.
public sealed class LoaderBatchTests : IDisposable
{
    private const string OneLoad = "A loader's rows are stored together or not at all";

    private readonly InMemorySqlite _sqlite = new();
    private readonly Guid _acme = Guid.NewGuid();
    private readonly Guid _globex = Guid.NewGuid();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_batch_of_New_casks_saved_in_one_transaction_is_stamped_with_the_tenant_in_flight()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Stevedore"));
        using var acme = TenantInFlight.Use(_acme);

        await Db.Transaction(async () =>
        {
            foreach (var mark in new[] { "A-1", "A-2", "A-3" })
            {
                await Cask.New(mark, 10, null).Save(cancellationToken: Token);
            }
        }, OneLoad, cancellationToken: Token);

        Assert.Equal(new Guid?[] { _acme, _acme, _acme }, await StoredTenantsAsync());
    }

    [Fact]
    public async Task A_New_cask_of_another_tenant_in_the_middle_of_a_batch_rolls_the_batch_back_as_Create_refuses_it()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Stevedore"));
        using var acme = TenantInFlight.Use(_acme);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Db.Transaction(async () =>
        {
            await Cask.New("A-1", 10, null).Save(cancellationToken: Token);
            await Cask.New("G-1", 10, _globex).Save(cancellationToken: Token);
            await Cask.New("A-2", 10, null).Save(cancellationToken: Token);
        }, OneLoad, cancellationToken: Token));
        var created = await Assert.ThrowsAsync<InvalidOperationException>(() => Cask.Create("G-1", 10, _globex, Token));

        Assert.Equal(created.GetType(), refused.GetType());
        Assert.Empty(await StoredTenantsAsync());
    }

    [Fact]
    public async Task A_batch_with_no_tenant_resolved_is_refused_as_Create_is()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Stevedore"));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Db.Transaction(async () =>
        {
            await Cask.New("A-1", 10, null).Save(cancellationToken: Token);
        }, OneLoad, cancellationToken: Token));
        var created = await Assert.ThrowsAsync<InvalidOperationException>(() => Cask.Create("A-1", 10, null, Token));

        Assert.Equal(created.Message, refused.Message);
        Assert.Empty(await StoredTenantsAsync());
    }

    [Fact]
    public async Task A_principal_without_the_role_of_Create_is_refused_in_the_middle_of_a_batch_and_nothing_is_kept()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Stevedore"));
        using var acme = TenantInFlight.Use(_acme);

        var refused = await Assert.ThrowsAsync<ForbiddenException>(() => Db.Transaction(async () =>
        {
            await Cask.New("A-1", 10, null).Save(cancellationToken: Token);
            using var deckhand = Current.UsePrincipal(Signed("Deckhand"));
            await Cask.New("A-2", 10, null).Save(cancellationToken: Token);
        }, OneLoad, cancellationToken: Token));

        Assert.Contains("Cask.Create", refused.Message, StringComparison.Ordinal);
        Assert.Empty(await StoredTenantsAsync());
    }

    [Fact]
    public async Task A_value_objects_rule_refuses_at_New_exactly_as_at_Create()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Stevedore"));
        using var acme = TenantInFlight.Use(_acme);

        var atNew = Assert.Throws<RaskValidationException>(() => Cask.New("FAR-TOO-LONG", 10, null));
        var atCreate = await Assert.ThrowsAsync<RaskValidationException>(() => Cask.Create("FAR-TOO-LONG", 10, null, Token));

        Assert.Equal(Messages(atCreate), Messages(atNew));
        Assert.Empty(await StoredTenantsAsync());
    }

    [Fact]
    public async Task Validate_refuses_a_New_cask_in_the_middle_of_a_batch_as_it_refuses_Create_and_the_batch_rolls_back()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Stevedore"));
        using var acme = TenantInFlight.Use(_acme);

        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => Db.Transaction(async () =>
        {
            await Cask.New("A-1", 10, null).Save(cancellationToken: Token);
            await Cask.New("A-2", 5000, null).Save(cancellationToken: Token);
            await Cask.New("A-3", 10, null).Save(cancellationToken: Token);
        }, OneLoad, cancellationToken: Token));
        var created = await Assert.ThrowsAsync<RaskValidationException>(() => Cask.Create("A-2", 5000, null, Token));

        Assert.Equal([Cask.TooHeavy], Messages(refused));
        Assert.Equal(Messages(created), Messages(refused));
        Assert.Empty(await StoredTenantsAsync());
    }

    [Fact]
    public async Task The_events_of_a_batch_are_published_once_each_and_only_after_the_commit()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Stevedore"));
        using var acme = TenantInFlight.Use(_acme);
        using var events = Events.Fake();
        var beforeTheCommit = -1;

        await Db.Transaction(async () =>
        {
            foreach (var mark in new[] { "A-1", "A-2", "A-3" })
            {
                await Cask.New(mark, 10, null).Save(cancellationToken: Token);
            }

            beforeTheCommit = events.Count;
        }, OneLoad, cancellationToken: Token);

        Assert.Equal(0, beforeTheCommit);
        events.Published<CaskLoaded>().Exactly(3);
        Assert.Equal(["A-1", "A-2", "A-3"], events.Published<CaskLoaded>().All.Select(static e => e.Mark).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_batch_rolled_back_publishes_none_of_its_events()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Stevedore"));
        using var acme = TenantInFlight.Use(_acme);
        using var events = Events.Fake();

        await Assert.ThrowsAsync<RaskValidationException>(() => Db.Transaction(async () =>
        {
            await Cask.New("A-1", 10, null).Save(cancellationToken: Token);
            await Cask.New("A-2", 10, null).Save(cancellationToken: Token);
            await Cask.New("A-3", 5000, null).Save(cancellationToken: Token);
        }, OneLoad, cancellationToken: Token));

        events.Published<CaskLoaded>().None();
        Assert.Empty(await StoredTenantsAsync());
    }

    [Fact]
    public async Task New_casks_staged_on_one_context_are_saved_in_one_go_stamped_and_announced_once_each()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Stevedore"));
        using var acme = TenantInFlight.Use(_acme);
        using var events = Events.Fake();
        var db = database.Context;

        await Db.Transaction(async () =>
        {
            foreach (var mark in new[] { "A-1", "A-2", "A-3" })
            {
                await Cask.New(mark, 10, null).Save(db: db, cancellationToken: Token);
            }

            await db.SaveChangesAsync(Token);
        }, OneLoad, cancellationToken: Token);

        Assert.Equal(new Guid?[] { _acme, _acme, _acme }, await StoredTenantsAsync());
        events.Published<CaskLoaded>().Exactly(3);
    }

    [Fact]
    public async Task One_context_saving_New_casks_in_one_go_is_refused_whole_by_one_casks_Validate()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Stevedore"));
        using var acme = TenantInFlight.Use(_acme);
        using var events = Events.Fake();
        var db = database.Context;

        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => Db.Transaction(async () =>
        {
            foreach (var (mark, weight) in new[] { ("A-1", 10), ("A-2", 5000), ("A-3", 10) })
            {
                await Cask.New(mark, weight, null).Save(db: db, cancellationToken: Token);
            }

            await db.SaveChangesAsync(Token);
        }, OneLoad, cancellationToken: Token));

        Assert.Equal([Cask.TooHeavy], Messages(refused));
        events.Published<CaskLoaded>().None();
        Assert.Empty(await StoredTenantsAsync());
    }

    [Fact]
    public async Task Staging_a_New_cask_on_a_shared_context_asks_the_role_of_Create()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Deckhand"));
        using var acme = TenantInFlight.Use(_acme);

        await Assert.ThrowsAsync<ForbiddenException>(() => Cask.New("A-1", 10, null).Save(db: database.Context, cancellationToken: Token));

        Assert.Empty(database.Context.ChangeTracker.Entries<Cask>());
    }

    [Fact]
    public async Task A_New_cask_refused_once_still_asks_the_role_of_Create_when_it_is_saved_again()
    {
        await using var database = await StartDatabaseAsync();
        using var acme = TenantInFlight.Use(_acme);
        var cask = Cask.New("A-1", 5000, null);
        using (Current.UsePrincipal(Signed("Stevedore")))
        {
            await Assert.ThrowsAsync<RaskValidationException>(() => cask.Save(cancellationToken: Token));
        }

        cask.Weigh(10);
        using var deckhand = Current.UsePrincipal(Signed("Deckhand"));
        await Assert.ThrowsAsync<ForbiddenException>(() => cask.Save(cancellationToken: Token));

        Assert.Empty(await StoredTenantsAsync());
    }

    private static string[] Messages(RaskValidationException refused) => [.. refused.Failures.Select(static f => f.Message)];

    private static async Task<Guid?[]> StoredTenantsAsync()
    {
        using (TenantInFlight.Across())
        {
            return [.. await Cask.Select(static c => c.TenantId)];
        }
    }

    private static ClaimsPrincipal Signed(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
