using System.Security.Claims;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// The Create and Update an aggregate that writes none gets: every stored value a parameter, a reference as the id it
// holds, children as rows — added on a create, written by id on an update — and every rule a save asks still asked; a
// member under its own [Authorize] is written by the Create and the Update only for whom its rule admits.
public sealed class DefaultWriteTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_generated_Create_saves_every_value_its_reference_and_its_rows()
    {
        await using var database = await StartDatabaseAsync();
        var roadstead = await Roadstead.Create("Tortuga", Token);

        var schooner = await Schooner.Create("Swift", 2, "Fair winds", roadstead.Id, [new HogsheadRow(40, "Rum"), new HogsheadRow(10)], Token);

        var stored = await database.Load<Schooner>(schooner.Id, Token);
        Assert.Equal(("Swift", 2, "Fair winds", roadstead.Id), (stored!.Name, stored.Masts, stored.Motto, stored.Roadstead?.Id));
        Assert.Equal([(40, "Rum"), (10, null)], stored.Hogsheads.OrderByDescending(static c => c.Litres).Select(static c => (c.Litres, c.Contents)));
    }

    [Fact]
    public async Task The_generated_Update_writes_the_values_and_the_rows_by_id()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await Schooner.Create("Swift", 2, hogsheads: [new HogsheadRow(40, "Rum"), new HogsheadRow(10, "Water")], cancellationToken: Token);
        var rum = schooner.Hogsheads.Single(static c => c.Contents == "Rum");

        await Schooner.Update(schooner.Id, schooner.Version, "Swifter", 3, hogsheads: [new HogsheadRow(60, "Rum", rum.Id), new HogsheadRow(5, "Tea")], cancellationToken: Token);

        var stored = await database.Load<Schooner>(schooner.Id, Token);
        Assert.Equal(("Swifter", 3, null, 1), (stored!.Name, stored.Masts, stored.Motto, stored.Version));
        Assert.Equal(60, stored.Hogsheads.Single(c => c.Id == rum.Id).Litres);
        Assert.Equal(["Rum", "Tea"], stored.Hogsheads.Select(static c => c.Contents!).Order());
    }

    // Like Create, the Update hands back the aggregate as saved — its new version on it — so whoever called it (an
    // editor's saved: hook) needs no second read.
    [Fact]
    public async Task The_generated_Update_hands_back_the_saved_aggregate_at_its_new_version()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await Schooner.Create("Swift", 2, cancellationToken: Token);

        var saved = await Schooner.Update(schooner.Id, schooner.Version, "Swifter", 3, cancellationToken: Token);
        var again = await Schooner.Update(saved.Id, saved.Version, "Swiftest", 4, cancellationToken: Token);

        Assert.Equal(("Swifter", 3, 1), (saved.Name, saved.Masts, saved.Version));
        Assert.Equal(("Swiftest", 2), (again.Name, again.Version));
        Assert.Equal(2, (await database.Load<Schooner>(schooner.Id, Token))!.Version);
    }

    [Fact]
    public async Task The_generated_writes_ask_the_rules_a_save_asks_under_each_field_and_row()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(
            () => Schooner.Create("A name far too long", 2, hogsheads: [new HogsheadRow(40), new HogsheadRow(900)], cancellationToken: Token));

        Assert.Contains(refused.Failures, static f => f.Fields.Contains("Name"));
        Assert.Contains(refused.Failures, static f => f.Fields.Contains("Hogsheads[1].Litres"));
        Assert.Empty(await database.Context.Set<Schooner>().ToListAsync(Token));
    }

    [Fact]
    public async Task New_runs_the_generated_Create_and_Save_inserts_it()
    {
        await using var database = await StartDatabaseAsync();

        var schooner = Schooner.New("Swift", 1);
        await schooner.Save(cancellationToken: Token);

        Assert.Equal("Swift", (await database.Load<Schooner>(schooner.Id, Token))!.Name);
    }

    [Fact]
    public async Task The_generated_Update_keeps_a_member_under_its_own_Authorize_for_whom_its_rule_does_not_admit_and_writes_the_rest()
    {
        await using var database = await StartDatabaseAsync();
        var brig = await Brig.Create("Hispaniola", 10, Token);

        using (Current.UsePrincipal(Signed("Sailor")))
        {
            await Brig.Update(brig.Id, brig.Version, "Walrus", 99, Token);
        }

        var stored = (await database.Load<Brig>(brig.Id, Token))!;
        Assert.Equal(("Walrus", 10m), (stored.Name, stored.Pay));
    }

    [Fact]
    public async Task The_generated_Update_writes_a_member_under_its_own_Authorize_for_whom_its_rule_admits()
    {
        await using var database = await StartDatabaseAsync();
        var brig = await Brig.Create("Hispaniola", 10, Token);

        using (Current.UsePrincipal(Signed("Purser")))
        {
            await Brig.Update(brig.Id, brig.Version, "Walrus", 12, Token);
        }

        var stored = (await database.Load<Brig>(brig.Id, Token))!;
        Assert.Equal(("Walrus", 12m), (stored.Name, stored.Pay));
    }

    [Fact]
    public async Task The_generated_Create_keeps_the_default_of_a_member_under_its_own_Authorize_for_whom_its_rule_does_not_admit_and_writes_the_rest()
    {
        await using var database = await StartDatabaseAsync();

        Brig brig;
        using (Current.UsePrincipal(Signed("Sailor")))
        {
            brig = await Brig.Create("Hispaniola", 99, Token);
        }

        var stored = (await database.Load<Brig>(brig.Id, Token))!;
        Assert.Equal(("Hispaniola", Brig.DefaultPay), (stored.Name, stored.Pay));
    }

    [Fact]
    public async Task The_generated_Create_writes_a_member_under_its_own_Authorize_for_whom_its_rule_admits()
    {
        await using var database = await StartDatabaseAsync();

        Brig brig;
        using (Current.UsePrincipal(Signed("Purser")))
        {
            brig = await Brig.Create("Hispaniola", 12, Token);
        }

        var stored = (await database.Load<Brig>(brig.Id, Token))!;
        Assert.Equal(("Hispaniola", 12m), (stored.Name, stored.Pay));
    }

    [Fact]
    public async Task Work_with_no_principal_writes_a_member_under_its_own_Authorize_on_a_Create_and_an_Update()
    {
        await using var database = await StartDatabaseAsync();

        var brig = await Brig.Create("Hispaniola", 10, Token);
        await Brig.Update(brig.Id, brig.Version, "Walrus", 11, Token);

        var stored = (await database.Load<Brig>(brig.Id, Token))!;
        Assert.Equal(("Walrus", 11m), (stored.Name, stored.Pay));
    }

    private static ClaimsPrincipal Signed(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
