using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// Who may write an aggregate: every write asks — the generated entries, and the writes that are no entry (Save(),
// X.Create(x), X.Update(id, x => …), X.Delete(id), x.Delete() then Save()) — its own roles, else the roles of every
// write (b.Writes, [WrittenBy] on a trait), refusing with a ForbiddenException before anything is read or written.
public sealed class WriteRolesTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_generated_entry_asks_the_roles_of_every_write_it_names_none_of_its_own()
    {
        await using var database = await StartDatabaseAsync();
        var lantern = await KeptAsync();

        using var signedIn = Current.UsePrincipal(Signed("Sailor"));

        await Assert.ThrowsAsync<ForbiddenException>(() => Lantern.Create("Pier", 1, Token));
        await Assert.ThrowsAsync<ForbiddenException>(() => Lantern.Update(lantern.Id, 0, "Pier", 1, Token));
        await Assert.ThrowsAsync<ForbiddenException>(() => Lantern.Polish(lantern.Id, 0, Token));
        await Assert.ThrowsAsync<ForbiddenException>(() => Lantern.Delete(lantern.Id, 0, Token));
        Assert.False(Lantern.MayCreate || Lantern.MayUpdate || Lantern.MayPolish || Lantern.MayDelete);
        Assert.Equal(("Harbour", 0), await StoredAsync(database, lantern.Id));
    }

    [Fact]
    public async Task The_writes_that_are_no_entry_ask_them_too_before_anything_is_read()
    {
        await using var database = await StartDatabaseAsync();
        var lantern = await KeptAsync();
        var applied = false;

        using var signedIn = Current.UsePrincipal(Signed("Sailor"));
        var found = (await Lantern.Find(lantern.Id, Token))!;
        found.Polish();

        await Assert.ThrowsAsync<ForbiddenException>(() => Lantern.Update(lantern.Id, _ => { applied = true; }, cancellationToken: Token));
        await Assert.ThrowsAsync<ForbiddenException>(() => Lantern.Update(lantern.Id, _ => { applied = true; }, db: database.Context, cancellationToken: Token));
        await Assert.ThrowsAsync<ForbiddenException>(() => Lantern.Delete(lantern.Id, db: database.Context, cancellationToken: Token));
        await Assert.ThrowsAsync<ForbiddenException>(() => found.Save(cancellationToken: Token));
        await Assert.ThrowsAsync<ForbiddenException>(() => Lantern.New("Pier", 1).Save(cancellationToken: Token));
        await Assert.ThrowsAsync<ForbiddenException>(() => Lantern.Create(Lantern.New("Pier", 1), cancellationToken: Token));
        found.Delete();
        await Assert.ThrowsAsync<ForbiddenException>(() => found.Save(cancellationToken: Token));
        Assert.False(applied);
        Assert.Equal(("Harbour", 0), await StoredAsync(database, lantern.Id));
    }

    [Fact]
    public async Task A_holder_of_the_roles_writes_through_every_one_of_them()
    {
        await using var database = await StartDatabaseAsync();
        var lantern = await KeptAsync();

        using var signedIn = Current.UsePrincipal(Signed("Keeper"));
        await Lantern.Polish(lantern.Id, 0, Token);
        await Lantern.Update(lantern.Id, l => l.Light(3), version: 1, cancellationToken: Token);
        var pier = Lantern.New("Pier", 1);
        await pier.Save(cancellationToken: Token);
        await Lantern.Delete(pier.Id, cancellationToken: Token);

        Assert.Equal(("HARBOUR", 3), await StoredAsync(database, lantern.Id));
        Assert.Null(await database.Load<Lantern>(pier.Id, Token));
    }

    [Fact]
    public async Task A_step_that_names_roles_of_its_own_runs_for_them_through_its_entry_but_not_through_a_save()
    {
        await using var database = await StartDatabaseAsync();
        var lantern = await KeptAsync();

        using var signedIn = Current.UsePrincipal(Signed("Lamplighter"));
        await Lantern.Light(lantern.Id, 0, 6, Token);
        var found = (await Lantern.Find(lantern.Id, Token))!;
        found.Light(9);

        await Assert.ThrowsAsync<ForbiddenException>(() => found.Save(cancellationToken: Token));
        Assert.True(Lantern.MayLight);
        Assert.Equal(("Harbour", 6), await StoredAsync(database, lantern.Id));
    }

    [Fact]
    public async Task A_dry_run_writes_nothing_so_asks_no_roles()
    {
        await using var database = await StartDatabaseAsync();
        var lantern = await KeptAsync();

        using var signedIn = Current.UsePrincipal(Signed("Sailor"));
        var polish = await Lantern.DryRunPolish(lantern.Id, 0, Token);
        var create = await Lantern.DryRunCreate("Pier", 1, Token);

        Assert.Empty(polish);
        Assert.Empty(create);
    }

    [Fact]
    public async Task Roles_on_a_trait_close_every_write_of_an_aggregate_that_carries_it()
    {
        await using var database = await StartDatabaseAsync();

        using (Current.UsePrincipal(Signed("Sailor")))
        {
            await Assert.ThrowsAsync<ForbiddenException>(() => Buoy.Create("Red", Token));
            await Assert.ThrowsAsync<ForbiddenException>(() => Buoy.New("Green").Save(cancellationToken: Token));
        }

        using var signedIn = Current.UsePrincipal(Signed("Harbourmaster"));
        var buoy = await Buoy.Create("Red", Token);

        Assert.NotNull(await database.Load<Buoy>(buoy.Id, Token));
    }

    [Fact]
    public async Task The_roles_of_Update_and_Delete_are_asked_by_the_writes_of_those_names_that_are_no_entry()
    {
        await using var database = await StartDatabaseAsync();
        Galleon galleon;
        using (Current.UsePrincipal(Signed("Quartermaster")))
        {
            galleon = await Galleon.Create("Revenge", 12, Token);
        }

        var expedition = Expedition.Planned("North", 2);
        await expedition.Save(cancellationToken: Token);

        await Assert.ThrowsAsync<ForbiddenException>(() => Galleon.Update(galleon.Id, g => g.Arm(40), cancellationToken: Token));
        await Assert.ThrowsAsync<ForbiddenException>(() => Expedition.Delete(expedition.Id, db: database.Context, cancellationToken: Token));
        expedition.Delete();
        await Assert.ThrowsAsync<ForbiddenException>(() => expedition.Save(cancellationToken: Token));
        Assert.Equal(12, (await database.Load<Galleon>(galleon.Id, Token))!.Guns);
        Assert.NotNull(await database.Load<Expedition>(expedition.Id, Token));
    }

    // A lantern a keeper made, at version 0.
    private static async Task<Lantern> KeptAsync()
    {
        using var keeper = Current.UsePrincipal(Signed("Keeper"));
        return await Lantern.Create("Harbour", 0, Token);
    }

    private static async Task<(string Name, int Hours)> StoredAsync(TestDatabase database, Guid id)
    {
        var stored = (await database.Load<Lantern>(id, Token))!;
        return (stored.Name, stored.Hours);
    }

    private static ClaimsPrincipal Signed(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
