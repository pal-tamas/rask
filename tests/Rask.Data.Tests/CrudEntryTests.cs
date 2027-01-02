using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// The CRUD entries: Create hands back the saved aggregate, every step takes the aggregate in place of (id, version),
// and New builds one in memory that Save() inserts. Create's roles guard the entry a user calls; an insert the app's own
// code makes — a job, an ingester, nobody signed in — is not asked them.
public sealed class CrudEntryTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_hands_back_the_saved_aggregate_which_a_step_and_Save_continue()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Quartermaster"));

        var galleon = await Galleon.Create("Revenge", 12, Token);
        galleon.Arm(20);
        galleon.Moor();
        await galleon.Save(cancellationToken: Token);

        var stored = await database.Load<Galleon>(galleon.Id, Token);
        Assert.Equal((20, true, 2), (stored!.Guns, stored.Moored, stored.Version.Value));
        Assert.Equal(2, galleon.Version.Value);
    }

    [Fact]
    public async Task A_step_takes_the_aggregate_in_place_of_its_id_and_version_and_a_stale_one_is_refused()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Quartermaster"));
        var galleon = await Galleon.Create("Revenge", 12, Token);

        await Galleon.Arm(galleon, 30, Token);
        var refused = await Assert.ThrowsAsync<Stale>(() => Galleon.Update(galleon, "Fancy", Token));

        Assert.Empty(Assert.Single(refused.Failures).Fields);
        var stored = await database.Load<Galleon>(galleon.Id, Token);
        Assert.Equal(("Revenge", 30), (stored!.Name, stored.Guns));
    }

    // A step that hands back its own aggregate: the entry hands back the one saved, at its new version.
    [Fact]
    public async Task A_step_that_returns_its_aggregate_hands_back_the_saved_one()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Quartermaster"));
        var galleon = await Galleon.Create("Revenge", 12, Token);

        var renamed = await Galleon.Rename(galleon, "Ranger", Token);

        Assert.Equal(("Ranger", 2), (renamed.Name, renamed.Version.Value));
        Assert.Equal("Ranger", (await database.Load<Galleon>(galleon.Id, Token))!.Name);
    }

    [Fact]
    public async Task Delete_takes_the_aggregate_as_it_was_read()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Quartermaster"));
        var galleon = await Galleon.Create("Revenge", 12, Token);

        await Galleon.Delete(galleon, Token);

        Assert.Null(await database.Load<Galleon>(galleon.Id, Token));
    }

    [Fact]
    public async Task New_builds_in_memory_and_Save_inserts_it_with_every_step_taken_before()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Quartermaster"));

        var galleon = Galleon.Built("Adventure", 4);
        galleon.Arm(8);
        var unsaved = await database.Load<Galleon>(galleon.Id, Token);
        await galleon.Save(cancellationToken: Token);

        Assert.Null(unsaved);
        Assert.Equal(8, (await database.Load<Galleon>(galleon.Id, Token))!.Guns);
    }

    [Fact]
    public async Task The_Create_entry_refuses_a_user_without_the_role_its_factory_names()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Deckhand"));

        await Assert.ThrowsAnyAsync<Forbidden>(() => Galleon.Create("Adventure", 4, Token));

        Assert.Empty(await database.Context.Set<Galleon>().ToListAsync(Token));
    }

    [Fact]
    public async Task The_Create_entry_creates_for_a_user_holding_the_role()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Quartermaster"));

        var galleon = await Galleon.Create("Adventure", 4, Token);

        Assert.Equal("Adventure", (await database.Load<Galleon>(galleon.Id, Token))!.Name);
    }

    [Fact]
    public async Task An_insert_the_apps_own_code_makes_with_nobody_signed_in_is_not_asked_the_roles_of_Create()
    {
        await using var database = await StartDatabaseAsync();
        var saved = Galleon.Built("Adventure", 4);
        var created = Galleon.Built("Ranger", 6);

        await saved.Save(cancellationToken: Token);
        await Galleon.Create(created, cancellationToken: Token);

        Assert.Equal("Adventure", (await database.Load<Galleon>(saved.Id, Token))!.Name);
        Assert.Equal("Ranger", (await database.Load<Galleon>(created.Id, Token))!.Name);
    }

    private static ClaimsPrincipal Signed(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
