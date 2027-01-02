using Microsoft.EntityFrameworkCore;
using Rask.Core.Forms;
using Rask.Data.Tests.Quays;

namespace Rask.Data.Tests;

/// <summary>The references of an aggregate in its generated requests: a list of ids, read back and saved, required where the aggregate holds one at least.</summary>
public sealed class OneOrManyRequestTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_request_holds_the_ids_and_what_it_leaves_out_stays()
    {
        await using var db = await Start();
        var (red, green, blue) = (await QuayLamp.Create("red"), await QuayLamp.Create("green"), await QuayLamp.Create("blue"));
        var pier = await LitPier.Create(new() { Name = "North", Lamps = [red.Id, green.Id], Spares = [blue.Id, red.Id], Planks = [new() { Wood = "oak" }] }, Token);

        var update = await LitPier.UpdateRequest.Of(pier.Id, Token);
        var read = (update.Lamps.ToHashSet(), update.Spares.ToHashSet());
        update.Lamps = [blue.Id];
        await LitPier.Update(pier.Id, update, Token);
        await LitPier.Update(pier.Id, new LitPier.UpdateRequest { Name = "South" }, Token);

        var stored = (await db.Load<LitPier>(pier.Id, Token))!;
        Assert.Equivalent((new[] { red.Id, green.Id }.ToHashSet(), new[] { blue.Id, red.Id }.ToHashSet()), read);
        Assert.Equal(("South", blue.Id, 1), (stored.Name, Assert.Single(stored.Lamps).Id, stored.Planks.Count));
        Assert.Equal(new[] { blue.Id, red.Id }.ToHashSet(), stored.Spares.Select(l => l.Id).ToHashSet());
    }

    // With the other fields, before anything is asked of the database.
    [Fact]
    public async Task The_first_submit_says_every_list_that_needs_one_and_the_form_marks_it()
    {
        await using var db = await Start();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => LitPier.Create(new LitPier.CreateRequest { Lamps = [], Planks = [] }, Token));

        Assert.Equal(["Lamps", "Planks"], refused.Errors.Keys.Order());
        Assert.All(refused.Errors.Values, said => Assert.Equal([Rules.Required], said));
        Assert.Equal(["Lamps", "Planks"], new[] { "Lamps", "Name", "Planks", "Spares" }.Where(field => RaskValidation.IsRequired(typeof(LitPier.CreateRequest), field)));
        Assert.True(RaskValidation.IsRequired(typeof(LitPier.UpdateRequest), "Lamps"));
        Assert.True(RaskValidation.IsRequired(typeof(LitPier.RelightRequest), "Lamps"));
    }

    [Fact]
    public async Task A_list_cleared_in_an_update_is_refused_and_one_set_empty_too()
    {
        await using var db = await Start();
        var red = await QuayLamp.Create("red");
        var pier = await LitPier.Create(new() { Name = "North", Lamps = [red.Id], Planks = [new() { Wood = "oak" }] }, Token);
        var update = await LitPier.UpdateRequest.Of(pier.Id, Token);
        update.Lamps.Clear();

        var read = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => LitPier.Update(pier.Id, update, Token));
        var made = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => LitPier.Update(pier.Id, new LitPier.UpdateRequest { Lamps = [] }, Token));
        var step = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => LitPier.Relight(pier.Id, new LitPier.RelightRequest { Lamps = [] }, Token));

        Assert.All([read, made, step], refused => Assert.Equal("Lamps", Assert.Single(refused.Errors.Keys)));
        Assert.Equal(red.Id, Assert.Single((await db.Load<LitPier>(pier.Id, Token))!.Lamps).Id);
    }

    private Task<TestDatabase> Start() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Token);
}
