using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using ShownPage = Rask.Data.Tests.ShownWritesTests.ShownPage;

namespace Rask.Data.Tests;

/// <summary>
///     <c>X.Step(ids, …)</c>: the step on each aggregate in one transaction, every one of them or none — and each that was
///     refused named by its place, whichever refusal it is.
/// </summary>
public sealed class StepManyTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task Every_wherry_is_taken_in_one_write_of_the_set()
    {
        await using var database = await StartDatabaseAsync();
        WherryId[] ids = [await Built("Trinity"), await Built("Clare")];
        using var recorded = Db.Record();

        await Wherry.Take(ids, 3, Token);

        var transaction = Assert.Single(recorded.Transactions);
        Assert.Equal(["Wherry (set)"], transaction.Aggregates);
        Assert.Null(transaction.ManyAggregates);
        Assert.Equal([3, 3], await HoursOf(ids));
    }

    [Fact]
    public async Task Each_wherry_refused_is_named_by_its_place_whichever_refusal_it_is_and_none_is_saved()
    {
        await using var database = await StartDatabaseAsync();
        var (clare, worn) = (await Built("Clare"), await Built("Worn"));
        await Wherry.Take(worn, 7, Token);
        WherryId[] ids = [clare, await Built("Old", sunk: true), WherryId.Create(), await Built("Queens"), worn, await Built("Sieve", leaking: true)];

        var refused = await Assert.ThrowsAsync<RowsRefused<WherryId>>(() => Wherry.Take(ids, 3, Token));

        Assert.Equal([1, 2, 3, 4, 5], refused.Rows.Select(static row => row.Index));
        Assert.Equal(ids[1..], refused.Rows.Select(static row => row.Row));
        Assert.IsAssignableFrom<Conflict>(refused.Rows[0].Refusal);
        Assert.IsAssignableFrom<NotFound>(refused.Rows[1].Refusal);
        Assert.IsType<NotYourWherry>(refused.Rows[2].Refusal);
        Assert.IsAssignableFrom<UnprocessableContent>(refused.Rows[3].Refusal);
        Assert.Equal((Wherry.Sunk, Wherry.TooLong, Wherry.Leaks), (refused.Rows[0].Refusal.Sentence, refused.Rows[3].Refusal.Sentence, refused.Rows[4].Refusal.Sentence));
        Assert.Equal(["[4].Hours"], refused.Failures.Single(static failure => string.Equals(failure.Message, Wherry.TooLong, StringComparison.Ordinal)).Fields);
        Assert.Equal([0, 7], await HoursOf([clare, worn]));
    }

    [Fact]
    public async Task What_only_the_database_refuses_is_named_by_its_row_and_the_rows_after_it_are_tried()
    {
        await using var database = await StartDatabaseAsync();
        WherryId[] ids = [await Built("Trinity"), await Built("Clare"), WherryId.Create()];

        var refused = await Assert.ThrowsAsync<RowsRefused<WherryId>>(() => Wherry.Rename(ids, WherryName.Create("Kings"), Token));

        Assert.Equal([1, 2], refused.Rows.Select(static row => row.Index));
        Assert.Equal(["Name"], Assert.Single(refused.Rows[0].Refusal.Failures).Fields);
        Assert.Equal(["Trinity", "Clare"], await NamesOf(ids[..2]));
    }

    [Fact]
    public async Task An_id_given_twice_is_run_once_and_named_where_it_was_given_first()
    {
        await using var database = await StartDatabaseAsync();
        var (clare, old) = (await Built("Clare"), await Built("Old", sunk: true));

        await Wherry.Take([clare, clare], 3, Token);
        var refused = await Assert.ThrowsAsync<RowsRefused<WherryId>>(() => Wherry.Take([clare, old, clare, old], 3, Token));

        Assert.Equal(1, Assert.Single(refused.Rows).Index);
        Assert.Equal([3], await HoursOf([clare]));
    }

    [Fact]
    public async Task What_a_step_hands_back_comes_back_in_the_order_of_the_ids_and_no_ids_run_nothing()
    {
        await using var database = await StartDatabaseAsync();
        WherryId[] ids = [await Built("Trinity"), await Built("Clare")];
        using var recorded = Db.Record();

        var none = await Wherry.Bail(Array.Empty<WherryId>(), Token);
        var opened = recorded.Transactions.Count;
        IReadOnlyList<Wherry> bailed = await Wherry.Bail(ids.Reverse(), Token);

        Assert.Empty(none);
        Assert.Equal(0, opened);
        Assert.Equal(["Clare", "Trinity"], bailed.Select(static wherry => wherry.Name.Value));
    }

    [Fact]
    public async Task A_row_of_many_costs_the_commands_it_costs_in_a_loop_in_a_transaction()
    {
        var sent = new CommandCount();
        await using var database = await StartDatabaseAsync(sent);
        WherryId[] ids = [await Built("Trinity"), await Built("Clare"), await Built("Girton")];
        WherryId[] others = [await Built("Newnham"), await Built("Darwin"), await Built("Jesus")];

        var stepped = (InALoop: await SentBy(() => InALoop(ids, id => Wherry.Take(id, 1, Token))), AsMany: await SentBy(() => Wherry.Take(others, 1, Token)));
        var deleted = (InALoop: await SentBy(() => InALoop(ids, id => Wherry.Delete(id, Token))), AsMany: await SentBy(() => Wherry.Delete(others, Token)));

        Assert.InRange(stepped.AsMany, ids.Length, stepped.InALoop);
        Assert.InRange(deleted.AsMany, ids.Length, deleted.InALoop);

        async Task<int> SentBy(Func<Task> work)
        {
            var before = sent.Sent;
            await work();
            return sent.Sent - before;
        }
    }

    // What is wrong with the call is no row's: it ends as one row's does.
    [Fact]
    public async Task Roles_the_caller_does_not_hold_and_a_fault_end_the_call_as_they_are()
    {
        await using var database = await StartDatabaseAsync();
        WherryId[] ids = [await Built("Trinity"), await Built("Clare")];
        using var deckhand = Current.UsePrincipal(Signed("Deckhand"));

        var forbidden = await Assert.ThrowsAnyAsync<Forbidden>(() => Wherry.Scuttle(ids, Token));
        var broken = await Assert.ThrowsAsync<InvalidOperationException>(() => Wherry.Break(ids, Token));

        Assert.IsNotType<NotYourWherry>(forbidden);
        Assert.Equal("The oar broke.", broken.Message);
        using var boatman = Current.UsePrincipal(Signed("Boatman"));
        await Wherry.Scuttle(ids, Token);
    }

    [Fact]
    public async Task Inside_a_transaction_it_joins_it_and_beside_another_aggregate_it_still_needs_a_reason()
    {
        await using var database = await StartDatabaseAsync();
        WherryId[] ids = [await Built("Trinity"), await Built("Clare")];

        await Assert.ThrowsAsync<ManyAggregatesException>(() => Db.Transaction(async () =>
        {
            await Wherry.Take(ids, 3, Token);
            await CoracleName.Create("Swift");
        }, cancellationToken: Token));

        Assert.Equal([0, 0], await HoursOf(ids));
    }

    [Fact]
    public async Task Pressed_on_a_page_what_changed_and_what_is_gone_is_told_once_and_the_next_press_goes_through()
    {
        await using var database = await StartDatabaseAsync();
        var (changed, still, gone) = (await Armed("Revenge"), await Armed("Triumph"), await Armed("Vanguard"));
        var page = ShownPage.Showing(changed, new RowVersion(1));
        await Galleon.Arm(changed, 9, Token);
        await Galleon.Delete(gone, Token);

        var refused = await Assert.ThrowsAsync<RowsRefused<Guid>>(() => OnPage(page, () => Galleon.Arm([changed, still, gone], 30, Token)));
        var reread = ShownPage.Showing(changed, new RowVersion(2));
        await OnPage(reread, () => Galleon.Arm([changed, still], 30, Token));

        Assert.Equal([ShownWrites.Message, ShownWrites.DeletedMeanwhileMessage], refused.Rows.Select(static row => row.Refusal.Sentence));
        Assert.Equal([0, 2], refused.Rows.Select(static row => row.Index));
        Assert.Equal([(changed, (RowVersion?)new RowVersion(2)), (gone, null)], page.Refusals);
        Assert.Empty(page.Saves);
        Assert.Equal([(changed, new RowVersion(3)), (still, new RowVersion(2))], reread.Saves);
        Assert.Equal(30, (await database.Load<Galleon>(still, Token))!.Guns);
    }

    [Fact]
    public async Task Many_are_deleted_in_one_write_or_none_with_each_that_may_not_go_named()
    {
        await using var database = await StartDatabaseAsync();
        var (clare, sieve, trinity) = (await Built("Clare"), await Built("Sieve", leaking: true), await Built("Trinity"));

        var refused = await Assert.ThrowsAsync<RowsRefused<WherryId>>(() => Wherry.Delete([clare, sieve, WherryId.Create(), trinity], Token));
        var left = await Wherry.Count(Token);
        using var recorded = Db.Record();
        await Wherry.Delete([clare, trinity, clare], Token);

        Assert.Equal([1, 2], refused.Rows.Select(static row => row.Index));
        Assert.Equal(Wherry.Kept, refused.Rows[0].Refusal.Sentence);
        Assert.IsAssignableFrom<NotFound>(refused.Rows[1].Refusal);
        Assert.Equal(3, left);
        Assert.Equal(["Wherry (set)"], Assert.Single(recorded.Transactions).Aggregates);
        Assert.Equal([sieve], await Wherry.Select(static wherry => wherry.Id));
    }

    // Each kept a copy of its row, and the context it was saved through, until the last was deleted.
    [Fact]
    public async Task What_was_deleted_is_not_remembered_for_a_next_save()
    {
        await using var database = await StartDatabaseAsync();
        WherryId[] ids = [await Built("Clare"), await Built("Trinity")];
        var deleted = new List<Wherry>();

        await GeneratedOperations.RemoveMany<Wherry, WherryId>("Delete", rule: null, ids, wherry =>
        {
            wherry.Delete();
            deleted.Add(wherry);
        }, Token);

        Assert.Equal(2, deleted.Count);
        Assert.All(deleted, static wherry => Assert.Null(AggregateSave.ReadOf(wherry)));
    }

    // Judged as one row's delete is: by what the page shows of it.
    [Fact]
    public async Task A_press_that_deletes_many_tells_the_reader_once_of_what_they_see_changed_and_the_next_one_deletes()
    {
        await using var database = await StartDatabaseAsync();
        var (changed, still, gone) = (await Armed("Revenge"), await Armed("Triumph"), await Armed("Vanguard"));
        await Galleon.Arm(changed, 9, Token);
        await Galleon.Delete(gone, Token);
        var page = ShownPage.Showing(changed, new RowVersion(1));

        var refused = await Assert.ThrowsAsync<RowsRefused<Guid>>(() => OnPage(page, () => Galleon.Delete([changed, still, gone], Token)));
        var left = await Galleon.Count(Token);
        await OnPage(page, () => Galleon.Delete([changed, still], Token));

        Assert.Equal([ShownWrites.Message, ShownWrites.DeletedAlreadyMessage], refused.Rows.Select(static row => row.Refusal.Sentence));
        Assert.Equal((2, 1, 0), (left, page.Tellings, await Galleon.Count(Token)));
        Assert.Equal([(gone, null)], page.Refusals);
    }

    [Fact]
    public async Task A_press_that_deletes_many_goes_through_at_once_when_nothing_shown_changed()
    {
        await using var database = await StartDatabaseAsync();
        var changed = await Armed("Revenge");
        await Galleon.Arm(changed, 9, Token);
        var page = ShownPage.Showing(changed, new RowVersion(1), stillShows: static _ => true);

        await OnPage(page, () => Galleon.Delete([changed], Token));

        Assert.Equal((0, 0), (page.Tellings, await Galleon.Count(Token)));
    }

    private static Task InALoop(WherryId[] ids, Func<WherryId, Task> step) => Db.Transaction(async () =>
    {
        foreach (var id in ids)
        {
            await step(id);
        }
    }, "one after another, to measure against", cancellationToken: Token);

    private static async Task OnPage(ShownPage page, Func<Task> write)
    {
        using (ShownPage.Use(page))
        {
            await write();
        }
    }

    private static async Task<Guid> Armed(string name)
    {
        var galleon = Galleon.Built(name, 12);
        await galleon.Save(cancellationToken: Token);
        return galleon.Id;
    }

    private static async Task<WherryId> Built(string name, bool sunk = false, bool leaking = false)
    {
        var wherry = Wherry.Built(name, sunk, leaking);
        await wherry.Save(cancellationToken: Token);
        return wherry.Id;
    }

    private static async Task<List<int>> HoursOf(IEnumerable<WherryId> ids)
    {
        var hours = new List<int>();
        foreach (var id in ids)
        {
            hours.Add((await Wherry.Find(id, Token)).Hours);
        }

        return hours;
    }

    private static async Task<List<string>> NamesOf(IEnumerable<WherryId> ids)
    {
        var names = new List<string>();
        foreach (var id in ids)
        {
            names.Add((await Wherry.Find(id, Token)).Name.Value);
        }

        return names;
    }

    private static ClaimsPrincipal Signed(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    private Task<TestDatabase> StartDatabaseAsync(params IInterceptor[] interceptors) =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString).AddInterceptors(interceptors));
}
