using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
/// The generated Update takes the aggregate's children as rows, and a save makes the stored ones match them.
/// </summary>
/// <remarks>
/// The rule under test is the sharp one: <b>what the posted list holds is what the aggregate holds afterwards</b> —
/// and only ITS children are reachable by id; a list left out leaves them as they are.
/// </remarks>
public sealed class ChildFormSyncTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>The documented edge of the rule the owner chose: an empty list empties the aggregate.</summary>
    [Fact]
    public async Task An_empty_list_removes_every_child()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await StockedAsync("Swift");

        await Schooner.Update(schooner.Id, schooner.Version, new() { Name = "Swift", Masts = 2, Hogsheads = [] }, Token);

        Assert.Empty((await database.Load<Schooner>(schooner.Id, Token))!.Hogsheads);
    }

    [Fact]
    public async Task A_list_left_out_leaves_the_children_as_they_are()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await StockedAsync("Swift");

        await Schooner.Update(schooner.Id, schooner.Version, new() { Name = "Swifter", Masts = 2 }, Token);

        var after = (await database.Load<Schooner>(schooner.Id, Token))!;
        Assert.Equal("Swifter", after.Name);
        Assert.Equal(["Rum", "Water"], after.Hogsheads.Select(static h => h.Contents!).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// A posted id that matches nothing in THIS aggregate adds a row rather than reaching one — so a forged id
    /// cannot move another aggregate's child, and cannot delete it either.
    /// </summary>
    [Fact]
    public async Task An_id_from_another_aggregate_is_treated_as_a_new_row()
    {
        await using var database = await StartDatabaseAsync();
        var mine = await StockedAsync("Swift");
        var theirs = await StockedAsync("Grace");
        var stolen = theirs.Hogsheads.First().Id;

        await Schooner.Update(mine.Id, mine.Version, new() { Name = "Swift", Masts = 2, Hogsheads = [new() { Litres = 1, Contents = "forged", Id = stolen }] }, Token);

        var updated = (await database.Load<Schooner>(mine.Id, Token))!;
        var untouched = (await database.Load<Schooner>(theirs.Id, Token))!;
        Assert.Equal(["forged"], updated.Hogsheads.Select(static h => h.Contents));
        Assert.NotEqual(stolen, updated.Hogsheads.Single().Id);
        Assert.Equal(2, untouched.Hogsheads.Count);
    }

    private static Task<Schooner> StockedAsync(string name) =>
        Schooner.Create(new() { Name = name, Masts = 2, Hogsheads = [new() { Litres = 40, Contents = "Rum" }, new() { Litres = 10, Contents = "Water" }] }, Token);

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
