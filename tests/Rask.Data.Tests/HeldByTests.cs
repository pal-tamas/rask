using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     A row held by another aggregate's business state: the held aggregate carries <c>HeldBy</c>, set and cleared by its own
///     steps, and its rules refuse a change (<c>Updating(changed)</c>: <c>changed.AnyExcept(() =&gt; HeldBy)</c>) or a delete while it is held — and a
///     set statement, which could ask neither, is refused on it.
/// </summary>
public sealed class HeldByTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_held_fill_refuses_an_edit_and_keeps_its_litres()
    {
        await using var database = await StartDatabaseAsync();
        var fill = await HeldAsync(30m);
        var stored = (await HeldFill.Find(fill.Id, Token))!;

        stored.Correct(45m);
        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => stored.Save(cancellationToken: Token));

        Assert.Equal(HeldFill.Kept, Assert.Single(refused.Failures).Message);
        Assert.Equal(30m, (await database.Load<HeldFill>(fill.Id, Token))!.Litres);
    }

    [Fact]
    public async Task A_held_fill_refuses_a_change_through_its_children_too()
    {
        await using var database = await StartDatabaseAsync();
        var fill = await HeldAsync(30m);
        var stored = (await HeldFill.Find(fill.Id, Token))!;

        stored.Split(10m);
        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => stored.Save(cancellationToken: Token));

        Assert.Equal(HeldFill.Kept, Assert.Single(refused.Failures).Message);
    }

    [Fact]
    public async Task A_held_fill_refuses_a_delete_and_stays()
    {
        await using var database = await StartDatabaseAsync();
        var fill = await HeldAsync(30m);

        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => HeldFill.Delete(fill.Id, cancellationToken: Token));

        Assert.Equal(HeldFill.Stays, Assert.Single(refused.Failures).Message);
        Assert.NotNull(await database.Load<HeldFill>(fill.Id, Token));
    }

    [Fact]
    public async Task Holding_and_releasing_are_the_fills_own_steps_and_pass_its_rules()
    {
        await using var database = await StartDatabaseAsync();
        var filed = LedgerReturn.Named("Q3");
        await filed.Save(cancellationToken: Token);
        var fill = HeldFill.Of(30m);
        await fill.Save(cancellationToken: Token);

        var held = (await HeldFill.Find(fill.Id, Token))!;
        held.HoldFor(filed);
        await held.Save(cancellationToken: Token);
        var released = (await HeldFill.Find(fill.Id, Token))!;
        released.Release();
        await released.Save(cancellationToken: Token);
        var corrected = (await HeldFill.Find(fill.Id, Token))!;
        corrected.Correct(45m);
        await corrected.Save(cancellationToken: Token);

        var stored = (await database.Load<HeldFill>(fill.Id, Token))!;
        Assert.Equal((null, 45m), (stored.HeldBy, stored.Litres));
    }

    [Fact]
    public async Task Updating_is_told_the_members_the_save_changes_a_child_collection_included_and_what_they_were()
    {
        await using var database = await StartDatabaseAsync();
        var fill = HeldFill.Of(30m);
        await fill.Save(cancellationToken: Token);

        var corrected = (await HeldFill.Find(fill.Id, Token))!;
        corrected.Correct(31m);
        await corrected.Save(cancellationToken: Token);
        var afterCorrect = HeldFill.Seen;
        var split = (await HeldFill.Find(fill.Id, Token))!;
        split.Split(5m);
        await split.Save(cancellationToken: Token);
        var afterSplit = HeldFill.Seen;

        Assert.Equal((true, false, true, 30m), afterCorrect);
        Assert.Equal((false, true, true, null), afterSplit);
    }

    [Fact]
    public async Task Each_hook_is_asked_only_on_its_own_path_and_Saving_on_every_save()
    {
        await using var database = await StartDatabaseAsync();
        var fill = HeldFill.Of(30m);
        var corrected = new List<string>();
        var deleted = new List<string>();

        HeldFill.Asked.Clear();
        await fill.Save(cancellationToken: Token);
        var created = HeldFill.Asked.ToList();
        HeldFill.Asked.Clear();
        var stored = (await HeldFill.Find(fill.Id, Token))!;
        stored.Correct(31m);
        await stored.Save(cancellationToken: Token);
        corrected.AddRange(HeldFill.Asked);
        HeldFill.Asked.Clear();
        await HeldFill.Delete(fill.Id, cancellationToken: Token);
        deleted.AddRange(HeldFill.Asked);

        Assert.Equal(["Saving", "Creating"], created);
        Assert.Equal(["Saving", "Updating"], corrected);
        Assert.Equal(["Deleting"], deleted);
    }

    [Fact]
    public async Task Creating_refuses_what_a_new_aggregate_may_not_start_with()
    {
        await using var database = await StartDatabaseAsync();
        var filed = LedgerReturn.Named("Q3");
        await filed.Save(cancellationToken: Token);

        var refused = await Assert.ThrowsAsync<RaskValidationException>(
            () => HeldFill.HeldFrom(30m, filed).Save(cancellationToken: Token));

        Assert.Equal(HeldFill.NewHeld, Assert.Single(refused.Failures).Message);
        Assert.Equal(0, await database.Context.Set<HeldFill>().CountAsync(Token));
    }

    [Fact]
    public async Task DeleteWhere_refuses_an_aggregate_whose_ValidateDelete_holds_it_and_deletes_nothing()
    {
        await using var database = await StartDatabaseAsync();
        await HeldAsync(30m);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => HeldFill.DeleteWhere(f => f.Litres > 0, Token));

        Assert.Contains("HeldFill.Delete(id)", refused.Message, StringComparison.Ordinal);
        Assert.Equal(1, await database.Context.Set<HeldFill>().CountAsync(Token));
    }

    [Fact]
    public async Task UpdateWhere_refuses_an_aggregate_whose_Validate_holds_it_and_changes_nothing()
    {
        await using var database = await StartDatabaseAsync();
        var fill = await HeldAsync(30m);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            HeldFill.UpdateWhere(f => f.Id == fill.Id, s => s.SetProperty(f => f.Litres, 45m), Token));

        Assert.Contains("HeldFill.UpdateEach", refused.Message, StringComparison.Ordinal);
        Assert.Equal(30m, (await database.Load<HeldFill>(fill.Id, Token))!.Litres);
    }

    // A fill of a filed return, held through its own step as the return's ReturnFiled handler would.
    private static async Task<HeldFill> HeldAsync(decimal litres)
    {
        var filed = LedgerReturn.Named("Q3");
        await filed.Save(cancellationToken: Token);
        var fill = HeldFill.Of(litres);
        await fill.Save(cancellationToken: Token);
        var held = (await HeldFill.Find(fill.Id, Token))!;
        held.HoldFor(filed);
        await held.Save(cancellationToken: Token);
        return held;
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Token);
}
