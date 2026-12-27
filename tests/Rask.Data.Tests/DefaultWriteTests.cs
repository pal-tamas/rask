using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// The Create and Update an aggregate opens with the generated request: every stored value a member, a reference as the id it
// holds, children as rows — added on a create, written by id on an update — and every rule a save asks still asked; a
// member under its own [Authorize] is written by the Update only for whom its rule admits.
public sealed class DefaultWriteTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_generated_Create_saves_every_value_its_reference_and_its_rows()
    {
        await using var database = await StartDatabaseAsync();
        var roadstead = await Roadstead.Create(new() { Name = "Tortuga" }, Token);

        var schooner = await Schooner.Create(new() { Name = "Swift", Masts = 2, Motto = "Fair winds", Roadstead = roadstead.Id, Hogsheads = [new() { Litres = 40, Contents = "Rum" }, new() { Litres = 10 }] }, Token);

        var stored = await database.Load<Schooner>(schooner.Id, Token);
        Assert.Equal(("Swift", 2, "Fair winds", roadstead.Id), (stored!.Name, stored.Masts, stored.Motto, stored.Roadstead?.Id));
        Assert.Equal([(40, "Rum"), (10, null)], stored.Hogsheads.OrderByDescending(static c => c.Litres).Select(static c => (c.Litres, c.Contents)));
    }

    [Fact]
    public async Task The_generated_Update_writes_the_values_and_the_rows_by_id()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await Schooner.Create(new() { Name = "Swift", Masts = 2, Hogsheads = [new() { Litres = 40, Contents = "Rum" }, new() { Litres = 10, Contents = "Water" }] }, Token);
        var rum = schooner.Hogsheads.Single(static c => c.Contents == "Rum");

        await Schooner.Update(schooner.Id, schooner.Version, new() { Name = "Swifter", Masts = 3, Hogsheads = [new() { Litres = 60, Contents = "Rum", Id = rum.Id }, new() { Litres = 5, Contents = "Tea" }] }, Token);

        var stored = await database.Load<Schooner>(schooner.Id, Token);
        Assert.Equal(("Swifter", 3, null, 2), (stored!.Name, stored.Masts, stored.Motto, stored.Version.Value));
        Assert.Equal(60, stored.Hogsheads.Single(c => c.Id == rum.Id).Litres);
        Assert.Equal(["Rum", "Tea"], stored.Hogsheads.Select(static c => c.Contents!).Order());
    }

    // Like Create, the Update hands back the aggregate as saved — its new version on it — so whoever called it (an
    // editor's saved: hook) needs no second read.
    [Fact]
    public async Task The_generated_Update_hands_back_the_saved_aggregate_at_its_new_version()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await Schooner.Create(new() { Name = "Swift", Masts = 2 }, Token);

        var saved = await Schooner.Update(schooner.Id, schooner.Version, new() { Name = "Swifter", Masts = 3 }, Token);
        var again = await Schooner.Update(saved.Id, saved.Version, new() { Name = "Swiftest", Masts = 4 }, Token);

        Assert.Equal(("Swifter", 3, 2), (saved.Name, saved.Masts, saved.Version.Value));
        Assert.Equal(("Swiftest", 3), (again.Name, again.Version.Value));
        Assert.Equal(3, (await database.Load<Schooner>(schooner.Id, Token))!.Version.Value);
    }

    [Fact]
    public async Task The_generated_writes_ask_the_rules_a_save_asks_under_each_field_and_row()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => Schooner.Create(new() { Name = "A name far too long", Masts = 2, Hogsheads = [new() { Litres = 40 }, new() { Litres = 900 }] }, Token));

        Assert.Contains(refused.Failures, static f => f.Fields.Contains("Name"));
        Assert.Contains(refused.Failures, static f => f.Fields.Contains("Hogsheads[1].Litres"));
        Assert.Empty(await database.Context.Set<Schooner>().ToListAsync(Token));
    }

    [Fact]
    public async Task The_generated_Update_keeps_a_member_under_its_own_Authorize_for_whom_its_rule_does_not_admit_and_writes_the_rest()
    {
        await using var database = await StartDatabaseAsync();
        var brig = await Brig.Create(new() { Name = "Hispaniola", Pay = 10 }, Token);

        using (Current.UsePrincipal(Signed("Sailor")))
        {
            await Brig.Update(brig.Id, brig.Version, new() { Name = "Walrus", Pay = 99 }, Token);
        }

        var stored = (await database.Load<Brig>(brig.Id, Token))!;
        Assert.Equal(("Walrus", 10m), (stored.Name, stored.Pay));
    }

    [Fact]
    public async Task The_generated_Update_writes_a_member_under_its_own_Authorize_for_whom_its_rule_admits()
    {
        await using var database = await StartDatabaseAsync();
        var brig = await Brig.Create(new() { Name = "Hispaniola", Pay = 10 }, Token);

        using (Current.UsePrincipal(Signed("Purser")))
        {
            await Brig.Update(brig.Id, brig.Version, new() { Name = "Walrus", Pay = 12 }, Token);
        }

        var stored = (await database.Load<Brig>(brig.Id, Token))!;
        Assert.Equal(("Walrus", 12m), (stored.Name, stored.Pay));
    }

    // The opener takes no token of its own: the generated overload hands it to the write.
    [Fact]
    public async Task The_token_beside_the_request_cancels_the_create()
    {
        await using var database = await StartDatabaseAsync();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Roadstead.Create(new() { Name = "Tortuga" }, cancelled.Token));

        Assert.Empty(await database.Context.Set<Roadstead>().ToListAsync(Token));
    }

    [Fact]
    public async Task An_Update_of_the_aggregate_in_hand_is_checked_against_the_version_it_was_read_at()
    {
        await using var database = await StartDatabaseAsync();
        var brig = await Brig.Create(new() { Name = "Hispaniola", Pay = 10 }, Token);
        using var purser = Current.UsePrincipal(Signed("Purser"));

        var saved = await Brig.Update(brig, new() { Name = "Walrus", Pay = 12 }, Token);
        var stale = await Assert.ThrowsAsync<Stale>(() => Brig.Update(brig, new() { Name = "Ranger", Pay = 14 }, Token));

        Assert.NotNull(stale);
        Assert.Equal(("Walrus", 12m), (saved.Name, saved.Pay));
        Assert.Equal("Walrus", (await database.Load<Brig>(brig.Id, Token))!.Name);
    }

    private static ClaimsPrincipal Signed(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
