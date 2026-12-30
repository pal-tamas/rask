using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Globalization;
using Rask.Data.Tests.Quays;
using Rask.Values;

namespace Rask.Data.Tests;

using ShownPage = ShownWritesTests.ShownPage;

/// <summary>
///     The request of a step written by hand over a list of references: it opens with the ids the aggregate keeps, so a save of
///     something else leaves them, and what somebody else made of them is noticed.
/// </summary>
public sealed class ReferenceListRequestTests : IDisposable
{
    private static readonly Guid Acme = new("7b2e1d4f-3c8a-4f0b-9d2c-0000000000a1");
    private static readonly Guid Globex = new("7b2e1d4f-3c8a-4f0b-9d2c-0000000000b2");

    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task It_opens_with_the_ids_the_aggregate_keeps_and_a_save_of_the_name_alone_leaves_them()
    {
        await using var db = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var (red, green, blue) = (await Lit("red"), await Lit("green"), await Lit("blue"));
        var chain = await LightChain.Create("North", [red, green], [blue]);

        var update = await LightChain.UpdateRequest.Of(chain.Id, Token);
        var held = (update.Lights.ToHashSet(), update.Spares.ToHashSet());
        update.Name = "South";
        await LightChain.Update(chain.Id, update, Token);

        var stored = (await db.Load<LightChain>(chain.Id, Token))!;
        Assert.Equivalent((new[] { red, green }.ToHashSet(), new[] { blue }.ToHashSet()), held);
        Assert.Equal("South", stored.Name);
        Assert.Equal(new[] { red, green }.ToHashSet(), stored.Lights.Select(l => l.Id).ToHashSet());
        Assert.Equal(blue, Assert.Single(stored.Spares).Id);
    }

    [Fact]
    public async Task A_parameter_named_for_the_ids_opens_with_them_too_and_the_list_still_wants_one()
    {
        await using var db = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var (red, green) = (await Lit("red"), await Lit("green"));
        var chain = await LightChain.Create("North", [red, green], []);

        var swap = await LightChain.SwapRequest.Of(chain.Id, Token);
        var held = swap.LightIds.ToHashSet();
        swap.LightIds.Remove(red);
        await LightChain.Swap(chain.Id, swap, Token);
        swap = await LightChain.SwapRequest.Of(chain.Id, Token);
        swap.LightIds.Clear();
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => LightChain.Swap(chain.Id, swap, Token));

        Assert.Equal(new[] { red, green }.ToHashSet(), held);
        Assert.Equal(("LightIds", Rules.Required), (Assert.Single(refused.Errors.Keys), Assert.Single(refused.Errors["LightIds"])));
        Assert.Equal(green, Assert.Single((await db.Load<LightChain>(chain.Id, Token))!.Lights).Id);
    }

    [Fact]
    public async Task A_list_somebody_else_changed_meanwhile_is_told_and_what_the_request_never_held_is_not()
    {
        await using var db = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var (red, green, blue) = (await Lit("red"), await Lit("green"), await Lit("blue"));
        var chain = await LightChain.Create("North", [red, green], []);

        var past = await LightChain.UpdateRequest.Of(chain.Id, Token);
        await LightChain.Check(chain.Id, Token);
        past.Name = "South";
        await LightChain.Update(chain.Id, past, Token);
        var mine = await LightChain.UpdateRequest.Of(chain.Id, Token);
        await LightChain.Swap(chain.Id, [red, blue], Token);
        mine.Name = "East";
        await Assert.ThrowsAsync<Stale>(() => LightChain.Update(chain.Id, mine, Token));

        var stored = (await db.Load<LightChain>(chain.Id, Token))!;
        Assert.Equal(("South", 1), (stored.Name, stored.Checks));
        Assert.Equal(new[] { red, blue }.ToHashSet(), stored.Lights.Select(l => l.Id).ToHashSet());
    }

    // The table keeps no order: the ids come back in one the reader never chose, which is no change of anybody's.
    [Fact]
    public async Task The_ids_in_another_order_are_the_same_list_so_the_page_that_saved_them_saves_again()
    {
        await using var db = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var (red, green, blue) = (await Lit("red"), await Lit("green"), await Lit("blue"));
        var chain = await LightChain.Create("North", [red, green], []);
        var row = await LightRow.Create(new() { Name = "North", Lights = [red, green] }, Token);
        var page = ShownPage.Showing();
        var ofChain = await LightChain.UpdateRequest.Of(chain.Id, Token);
        var ofRow = await LightRow.UpdateRequest.Of(row.Id, Token);

        using (ShownPage.Use(page))
        {
            (ofChain.Lights, ofRow.Lights) = ([blue, green, red], [blue, green, red]);
            await LightChain.Update(chain.Id, ofChain, Token);
            await LightRow.Update(row.Id, ofRow, Token);
            await LightChain.Check(chain.Id, Token);
            (ofChain.Name, ofRow.Name) = ("South", "South");
            await LightChain.Update(chain.Id, ofChain, Token);
            await LightRow.Update(row.Id, ofRow, Token);
        }

        Assert.Empty(page.Refusals);
        Assert.Equal(("South", "South"), ((await db.Load<LightChain>(chain.Id, Token))!.Name, (await db.Load<LightRow>(row.Id, Token))!.Name));
    }

    [Theory]
    [InlineData("en", "No such jelzőfény.", "No such harbour light.")]
    [InlineData("hu", "Nincs ilyen jelzőfény.", "Nincs ilyen harbour light.")]
    public async Task An_id_of_no_row_and_one_of_another_tenants_are_called_what_the_list_is_displayed_as(string language, string named, string unnamed)
    {
        await using var db = await Start(services => services.AddRaskCulture(c => c.SupportedCultures.Add(Culture.Of(language))));
        using var tenant = TenantInFlight.Use(Acme);
        HarbourLightId theirs;
        using (TenantInFlight.Use(Globex))
        {
            theirs = await Lit("theirs");
        }

        var red = await Lit("red");
        var chain = await LightChain.Create("North", [red], []);

        foreach (var id in new[] { HarbourLightId.Create(), theirs })
        {
            var made = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => LightChain.Create("South", [id], []));
            var changed = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => LightChain.Swap(chain.Id, [red, id], Token));
            var tried = await LightChain.DryRunSwap(chain.Id, [red, id], Token);
            var spare = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => LightChain.Update(chain.Id, "North", [red], [id], Token));

            Assert.Equal(named, Assert.Single(Assert.Single(made.Errors).Value));
            Assert.Equal(named, Assert.Single(Assert.Single(changed.Errors).Value));
            Assert.Equal(named, Assert.Single(tried).Message);
            Assert.Equal(unnamed, Assert.Single(Assert.Single(spare.Errors).Value));
        }
    }

    // A list's label is its plural, "Jelzőrakéták": the one row that is missing is called by its own class's name.
    [Theory]
    [InlineData("en", "No such jelzőrakéta.", "No such kéznél lévő rakéta.")]
    [InlineData("hu", "Nincs ilyen jelzőrakéta.", "Nincs ilyen kéznél lévő rakéta.")]
    public async Task A_missing_row_of_a_list_is_called_by_its_classs_own_name_and_a_single_reference_by_its_label(string language, string ofList, string single)
    {
        await using var db = await Start(services => services.AddRaskCulture(c => c.SupportedCultures.Add(Culture.Of(language))));
        var red = (await Flare.Create("red")).Id;
        var box = await FlareBox.Create([red], null);

        var made = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => FlareBox.Create([FlareId.Create()], null));
        var changed = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => FlareBox.Pack(box.Id, [red, FlareId.Create()], null, Token));
        var tried = await FlareBox.DryRunPack(box.Id, [red, FlareId.Create()], null, Token);
        var atHand = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => FlareBox.Pack(box.Id, [red], FlareId.Create(), Token));
        var opened = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => FlareBox.Create([red], FlareId.Create()));

        Assert.Equal(ofList, Assert.Single(Assert.Single(made.Errors).Value));
        Assert.Equal(ofList, Assert.Single(Assert.Single(changed.Errors).Value));
        Assert.Equal(ofList, Assert.Single(tried).Message);
        Assert.Equal(single, Assert.Single(Assert.Single(atHand.Errors).Value));
        Assert.Equal(single, Assert.Single(Assert.Single(opened.Errors).Value));
    }

    [Fact]
    public async Task The_delete_of_a_row_a_list_names_is_refused_in_the_lists_own_words()
    {
        await using var db = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var red = await Lit("red");
        await LightRow.Create(new() { Name = "North", Lights = [red] }, Token);

        var tried = await HarbourLight.DryRunDelete(red, Token);
        var refused = await Assert.ThrowsAnyAsync<Conflict>(() => HarbourLight.Delete(red, Token));

        Assert.Equal((LightRow.InUse, LightRow.InUse), (Assert.Single(tried).Message, refused.Message));
    }

    [Fact]
    public async Task A_getter_over_the_lists_is_read_by_a_query()
    {
        await using var db = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var (red, green) = (await Lit("red"), await Lit("green"));
        var both = await LightChain.Create("North", [red], [red, green]);
        var one = await LightChain.Create("South", [red], []);

        var read = await LightChain.Where(c => c.Total == 3).Select(c => c.Id);

        Assert.Equal(both.Id, Assert.Single(read));
        Assert.Equal((3, 1), (both.Total, one.Total));
    }

    // Work across tenants may link one tenant's row to another's: the join to the target is what keeps even its id from being read.
    [Fact]
    public async Task A_link_made_across_tenants_is_read_from_neither_end_not_even_as_an_id()
    {
        await using var db = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var ours = await Lit("ours");
        var row = await LightRow.Create(new() { Name = "North", Lights = [ours] }, Token);
        HarbourLightId theirs;
        using (TenantInFlight.Use(Globex))
        {
            theirs = await Lit("theirs");
        }

        using (TenantInFlight.Across())
        {
            await LightRow.Update(row.Id, new LightRow.UpdateRequest { Lights = [ours, theirs] }, Token);
        }

        var ids = await LightRow.Where(r => r.Id == row.Id).Select(r => r.Lights.Select(l => l.Id).ToList());
        var any = await LightRow.Where(r => r.Lights.Any(l => l.Id == theirs)).Count(Token);
        var counted = await LightRow.Select(r => r.Lights.Count);

        Assert.Equal(2, await db.Context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM \"light_row_lights\"").SingleAsync(Token));
        Assert.Equal((ours, 0, 1), (Assert.Single(Assert.Single(ids)), any, Assert.Single(counted)));
    }

    private static async Task<HarbourLightId> Lit(string name) => (await HarbourLight.Create(name)).Id;

    private Task<TestDatabase> Start(Action<IServiceCollection>? services = null) =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), services: services, cancellationToken: Token);
}
