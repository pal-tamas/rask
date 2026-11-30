using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// The CRUD entries: Create hands back the saved aggregate, every step takes the aggregate in place of (id, version),
// and New builds one in memory that Save() inserts — asking Create's roles as the entry does.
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
        Assert.Equal((20, true, 1), (stored!.Guns, stored.Moored, stored.Version));
        Assert.Equal(1, galleon.Version);
    }

    [Fact]
    public async Task A_step_takes_the_aggregate_in_place_of_its_id_and_version_and_a_stale_one_is_refused()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Quartermaster"));
        var galleon = await Galleon.Create("Revenge", 12, Token);

        await Galleon.Arm(galleon, 30, Token);
        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => Galleon.Update(galleon, "Fancy", Token));

        Assert.Empty(Assert.Single(refused.Failures).Fields);
        var stored = await database.Load<Galleon>(galleon.Id, Token);
        Assert.Equal(("Revenge", 30), (stored!.Name, stored.Guns));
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

        var galleon = Galleon.New("Adventure", 4);
        galleon.Arm(8);
        var unsaved = await database.Load<Galleon>(galleon.Id, Token);
        await galleon.Save(cancellationToken: Token);

        Assert.Null(unsaved);
        Assert.Equal(8, (await database.Load<Galleon>(galleon.Id, Token))!.Guns);
    }

    [Fact]
    public async Task Saving_a_new_aggregate_asks_the_roles_its_Create_names()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Deckhand"));
        var galleon = Galleon.New("Adventure", 4);

        await Assert.ThrowsAsync<ForbiddenException>(() => galleon.Save(cancellationToken: Token));
        await Assert.ThrowsAsync<ForbiddenException>(() => Galleon.Create("Adventure", 4, Token));

        Assert.Null(await database.Load<Galleon>(galleon.Id, Token));
    }

    private static ClaimsPrincipal Signed(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
