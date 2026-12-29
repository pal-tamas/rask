using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Rask.Data.Tests;

// X.Create(rows): the opener run for each row in order, all of them saved by one save in one transaction, handed back in
// the order of the rows — and a refused row named, with nothing saved.
public sealed class CreateManyTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly SaveCount _saves = new();
    private readonly CoracleLog _log = CoracleLog.Start();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Many_requests_are_saved_in_one_save_and_come_back_in_order_with_their_ids()
    {
        await using var database = await StartDatabaseAsync();

        var made = await Coracle.Create(Requests("C", "A", "B"), Token);

        Assert.Equal(["C", "A", "B"], made.Select(static p => p.Number.Value));
        Assert.All(made, static p => Assert.True(p.Id > 0));
        Assert.Equal(1, _saves.Count);
        Assert.Equal([("C", "request"), ("A", "request"), ("B", "request")], await StoredAsync(made));
    }

    [Fact]
    public async Task Each_opener_runs_its_awaited_before_in_the_order_of_the_rows_and_never_beside_another()
    {
        await using var database = await StartDatabaseAsync();

        var made = await Coracle.Create([new CoracleLine("1", 2), new CoracleLine("2", 2), new CoracleLine("3", 2)], Token);

        Assert.Equal(["in 1", "out 1", "in 2", "out 2", "in 3", "out 3"], _log.Said);
        Assert.All(made, static p => Assert.Equal("line", p.Painted));
    }

    [Fact]
    public async Task What_an_opener_does_after_its_base_Create_finds_the_aggregate_saved()
    {
        await using var database = await StartDatabaseAsync();

        await Coracle.Draw([new CoracleSketch("1", 2), new CoracleSketch("2", 2)], Token);

        Assert.Equal(["1 is saved", "2 is saved"], _log.Said);
        Assert.Equal(1, _saves.Count);
    }

    [Fact]
    public async Task A_request_entry_over_a_hand_built_opener_takes_many_too()
    {
        await using var database = await StartDatabaseAsync();

        var names = await CoracleName.Create([new CoracleName.CreateRequest { Said = "Swift" }, new CoracleName.CreateRequest { Said = "Heron" }], Token);

        Assert.Equal(["Swift", "Heron"], names.Select(static n => n.Said));
        Assert.Equal(1, _saves.Count);
    }

    [Fact]
    public async Task Rows_with_children_are_stored_with_them()
    {
        await using var database = await StartDatabaseAsync();

        var made = await Coracle.Create([new CoracleLine("1", 2, [new CushionRow { Colour = "red" }, new CushionRow { Colour = "blue" }]), new CoracleLine("2", 2)], Token);

        var stored = await database.Load<Coracle>(made[0].Id, Token);
        Assert.Equal(["blue", "red"], stored!.Cushions.Select(static c => c.Colour).Order(StringComparer.Ordinal));
        Assert.Empty((await database.Load<Coracle>(made[1].Id, Token))!.Cushions);
    }

    [Fact]
    public async Task No_rows_save_nothing_open_nothing_and_give_an_empty_list()
    {
        await using var database = await StartDatabaseAsync();
        using var recorded = Db.Record();

        var made = await Coracle.Create(Array.Empty<CoracleLine>(), Token);

        Assert.Empty(made);
        Assert.Equal(0, _saves.Count);
        Assert.Empty(recorded.Transactions);
    }

    [Fact]
    public async Task Null_is_refused_by_name()
    {
        await using var database = await StartDatabaseAsync();
        IEnumerable<CoracleLine> rows = null!;

        var refused = await Assert.ThrowsAsync<ArgumentNullException>(() => Coracle.Create(rows, Token));

        Assert.Equal("rows", refused.ParamName);
    }

    [Fact]
    public async Task An_array_a_list_a_query_and_a_collection_expression_all_bind_and_one_row_binds_the_single_form()
    {
        await using var database = await StartDatabaseAsync();
        CoracleLine[] array = [new("1", 2)];
        List<CoracleLine> list = [new("2", 2)];

        IReadOnlyList<Coracle>[] many =
        [
            await Coracle.Create(array, Token),
            await Coracle.Create(list, Token),
            await Coracle.Create(list.Select(static l => l with { Number = "3" }), Token),
            await Coracle.Create([new CoracleLine("4", 2)], Token),
        ];
        Coracle one = await Coracle.Create(new CoracleLine("5", 2));

        Assert.Equal(["1", "2", "3", "4"], many.SelectMany(static m => m).Select(static p => p.Number.Value));
        Assert.Equal("5", one.Number.Value);
    }

    [Fact]
    public async Task An_opener_with_a_parameter_it_may_be_called_without_takes_many()
    {
        await using var database = await StartDatabaseAsync();

        var made = await Coracle.Moor([new CoracleLine("1", 2), new CoracleLine("2", 2)], Token);

        Assert.All(made, static p => Assert.Equal("green", p.Painted));
    }

    // Held at its save with the lock taken, the first row's opener would keep the second's waiting for it for ever.
    [Fact]
    public async Task An_opener_that_takes_a_lock_saves_its_row_on_its_own_in_the_same_transaction()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAsync<RowsRefused<CoracleLine>>(
            () => Coracle.Moor([new CoracleLine("1", 2), new CoracleLine("2", 2), new CoracleLine("3", 9)], Token));

        Assert.Equal(2, Assert.Single(refused.Rows).Index);
        Assert.Equal(0, await Coracle.Count(Token));
    }

    [Fact]
    public async Task An_opener_that_finds_its_row_stored_hands_that_back_among_the_new_ones()
    {
        await using var database = await StartDatabaseAsync();
        var stored = await Coracle.Create(new CoracleLine("2", 2));

        var made = await Coracle.Fetch([new CoracleLine("1", 2), new CoracleLine("2", 2), new CoracleLine("3", 2)], Token);

        Assert.Equal(["1", "2", "3"], made.Select(static p => p.Number.Value));
        Assert.Equal(stored.Id, made[1].Id);
        Assert.Equal(3, await Coracle.Count(Token));
    }

    [Fact]
    public async Task A_list_the_aggregate_takes_itself_keeps_its_own_meaning()
    {
        await using var database = await StartDatabaseAsync();
        using var acme = TenantInFlight.Use(Guid.NewGuid());

        Hangar one = await Hangar.Join([new HangarLine("North", 2), new HangarLine("South", 3)]);

        Assert.Equal(("North+South", 5), (one.Name, one.Depth));
    }

    [Fact]
    public async Task What_many_hand_back_is_saved_again_as_what_one_hands_back_is()
    {
        await using var database = await StartDatabaseAsync();
        var made = await Coracle.Create([new CoracleLine("1", 2), new CoracleLine("2", 2)], Token);

        made[1].Paint("blue");
        await made[1].Save(cancellationToken: Token);

        Assert.Equal(("blue", 2), (((await database.Load<Coracle>(made[1].Id, Token))!.Painted, made[1].Version.Value)));
    }

    // ---- refused ------------------------------------------------------------------------------------

    [Fact]
    public async Task Every_row_the_rules_refuse_is_named_by_its_place_and_none_is_saved()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAsync<RowsRefused<CoracleLine>>(() => Coracle.Create(
            [new CoracleLine("1", 2), new CoracleLine("far-too-long", 2), new CoracleLine("3", 9), new CoracleLine("4", 2, [new CushionRow { Colour = "magenta" }])], Token));

        Assert.Equal([1, 2, 3], refused.Rows.Select(static r => r.Index));
        Assert.Equal(["far-too-long", "3", "4"], refused.Rows.Select(static r => r.Row.Number));
        Assert.Equal([["Number"], ["Seats"], ["Cushions[0].Colour"]], refused.Rows.Select(static r => Assert.Single(r.Refusal.Failures).Fields));
        Assert.Equal(["[1].Number", "[2].Seats", "[3].Cushions[0].Colour"], refused.Failures.SelectMany(static f => f.Fields));
        Assert.Contains("Row 2: " + Coracle.TooManySeats, refused.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Row", refused.Sentence, StringComparison.Ordinal);
        Assert.Equal((0, 0), (_saves.Count, await Coracle.Count(Token)));
    }

    [Fact]
    public async Task Rows_only_Saving_refuses_are_all_named_by_the_one_save()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAsync<RowsRefused<CoracleLine>>(
            () => Coracle.Create([new CoracleLine("1", 7), new CoracleLine("2", 2), new CoracleLine("3", 8)], Token));

        Assert.Equal([0, 2], refused.Rows.Select(static r => r.Index));
        Assert.Equal([Coracle.TooManySeats, Coracle.TooManySeats], refused.Rows.Select(static r => r.Refusal.Sentence));
        Assert.Equal(0, await Coracle.Count(Token));
    }

    [Fact]
    public async Task Every_row_a_stored_one_holds_the_number_of_is_named_and_so_is_the_later_of_two_alike()
    {
        await using var database = await StartDatabaseAsync();
        await Coracle.Create([new CoracleLine("1", 2), new CoracleLine("2", 2)], Token);

        var refused = await Assert.ThrowsAsync<RowsRefused<CoracleLine>>(() => Coracle.Create(
            [new CoracleLine("3", 2), new CoracleLine("2", 2), new CoracleLine("3", 2), new CoracleLine("1", 2)], Token));

        Assert.Equal([1, 2, 3], refused.Rows.Select(static r => r.Index));
        Assert.All(refused.Rows, static r => Assert.Equal(["Number"], Assert.Single(r.Refusal.Failures).Fields));
        Assert.Equal(2, await Coracle.Count(Token));
    }

    [Fact]
    public async Task A_row_an_opener_says_no_to_is_named_whichever_refusal_it_is()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAsync<RowsRefused<CoracleLine>>(
            () => Coracle.Commission([new CoracleLine("1", 2), new CoracleLine("2", 0), new CoracleLine("3", 2)], Token));

        var row = Assert.Single(refused.Rows);
        Assert.Equal((1, "Nobody can sit in it."), (row.Index, row.Refusal.Sentence));
        Assert.IsAssignableFrom<Conflict>(row.Refusal);
        Assert.Equal(0, await Coracle.Count(Token));
    }

    private static Wherry.CreateRequest Taken(string name, bool leaking) => new() { Name = name, Hours = 1, IsSunk = false, IsLeaking = leaking };

    // The save asks every row's rules at once: a Conflict names no field, so the rows are asked again, each alone.
    [Fact]
    public async Task Rows_a_Conflict_of_Saving_refuses_are_all_named()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAsync<RowsRefused<Wherry.CreateRequest>>(() => Wherry.Create(
            [Taken("Clare", leaking: false), Taken("Sieve", leaking: true), Taken("Colander", leaking: true)], Token));

        Assert.Equal([1, 2], refused.Rows.Select(static row => row.Index));
        Assert.All(refused.Rows, static row => Assert.Equal(Wherry.Leaks, row.Refusal.Sentence));
        Assert.Equal(0, await Wherry.Count(Token));
    }

    [Fact]
    public async Task A_member_left_out_of_a_draft_is_refused_under_its_row()
    {
        await using var database = await StartDatabaseAsync();
        using var acme = TenantInFlight.Use(Guid.NewGuid());
        using var signedIn = Current.UsePrincipal(Signed("Harbourmaster"));

        var refused = await Assert.ThrowsAsync<RowsRefused<HangarLine>>(
            () => Hangar.Create([new HangarLine("North", 2), new HangarLine("South", null)], Token));

        Assert.Equal(["[1].Depth"], Assert.Single(refused.Failures).Fields);
    }

    // ---- the transaction and what waits for it --------------------------------------------------------

    [Fact]
    public async Task Each_rows_events_go_out_once_after_the_commit_and_none_after_a_refusal()
    {
        await using var database = await StartDatabaseAsync();
        using var events = Events.Fake();
        var beforeTheCommit = -1;

        await Db.Transaction(async () =>
        {
            await Coracle.Create([new CoracleLine("1", 2), new CoracleLine("2", 2)], Token);
            beforeTheCommit = events.Count;
        }, cancellationToken: Token);
        await Assert.ThrowsAsync<RowsRefused<CoracleLine>>(() => Coracle.Create([new CoracleLine("3", 2), new CoracleLine("4", 9)], Token));

        Assert.Equal(0, beforeTheCommit);
        Assert.Equal(["1", "2"], events.Published<CoracleLaunched>().All.Select(static e => e.Number));
    }

    [Fact]
    public async Task Inside_a_transaction_it_joins_it_and_rolls_back_with_it()
    {
        await using var database = await StartDatabaseAsync();

        await Assert.ThrowsAsync<TimeoutException>(() => Db.Transaction(async () =>
        {
            var made = await Coracle.Create([new CoracleLine("1", 2), new CoracleLine("2", 2)], Token);
            Assert.Equal(made.Count, await Coracle.Count(Token));
            throw new TimeoutException();
        }, cancellationToken: Token));

        Assert.Equal(0, await Coracle.Count(Token));
    }

    [Fact]
    public async Task It_is_one_write_of_the_set_so_a_transaction_needs_no_reason_for_it()
    {
        await using var database = await StartDatabaseAsync();
        using var recorded = Db.Record();

        await Coracle.Create([new CoracleLine("1", 2, [new CushionRow { Colour = "red" }]), new CoracleLine("2", 2)], Token);

        var transaction = Assert.Single(recorded.Transactions);
        Assert.Equal(["Coracle (set)"], transaction.Aggregates);
        Assert.Null(transaction.ManyAggregates);
    }

    [Fact]
    public async Task Another_aggregate_beside_it_still_needs_one()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAsync<ManyAggregatesException>(() => Db.Transaction(async () =>
        {
            await CoracleName.Create("Swift");
            await Coracle.Create([new CoracleLine("1", 2), new CoracleLine("2", 2)], Token);
        }, cancellationToken: Token));

        Assert.Equal("Coracle (set)", refused.Aggregates[1]);
        Assert.Equal((0, 0), (await Coracle.Count(Token), await CoracleName.Count(Token)));
    }

    [Fact]
    public async Task Each_row_is_asked_the_openers_role_and_stamped_with_the_tenant()
    {
        await using var database = await StartDatabaseAsync();
        var acme = Guid.NewGuid();
        using var tenant = TenantInFlight.Use(acme);

        using (Current.UsePrincipal(Signed("Deckhand")))
        {
            await Assert.ThrowsAnyAsync<Forbidden>(() => Hangar.Create([new HangarLine("North", 2)], Token));
        }

        using var signedIn = Current.UsePrincipal(Signed("Harbourmaster"));
        var made = await Hangar.Create([new HangarLine("North", 2), new HangarLine("South", 3)], Token);

        Assert.All(made, b => Assert.Equal(acme, b.TenantId));
        Assert.Equal(2, await Hangar.Count(Token));
    }

    [Fact]
    public async Task With_no_tenant_resolved_it_is_refused_as_one_is()
    {
        await using var database = await StartDatabaseAsync();
        using var signedIn = Current.UsePrincipal(Signed("Harbourmaster"));

        var many = await Assert.ThrowsAsync<InvalidOperationException>(() => Hangar.Create([new HangarLine("North", 2)], Token));
        var one = await Assert.ThrowsAsync<InvalidOperationException>(() => Hangar.Create(new HangarLine("North", 2)));

        Assert.Equal(one.Message, many.Message);
    }

    [Fact]
    public async Task A_cancelled_call_saves_nothing()
    {
        await using var database = await StartDatabaseAsync();
        using var cancelled = new CancellationTokenSource();
        IEnumerable<CoracleLine> Rows()
        {
            yield return new CoracleLine("1", 2);
            cancelled.Cancel();
            yield return new CoracleLine("2", 2);
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Coracle.Create(Rows(), cancelled.Token));

        Assert.Equal(0, await Coracle.Count(Token));
    }

    [Fact]
    public async Task A_thousand_rows_with_children_are_one_save()
    {
        await using var database = await StartDatabaseAsync();
        var rows = Enumerable.Range(0, 1000).Select(static i => new CoracleLine($"P{i}", 2, [new CushionRow { Colour = "red" }, new CushionRow { Colour = "blue" }]));

        var made = await Coracle.Create(rows, Token);

        Assert.Equal((1000, 1), (made.Count, _saves.Count));
        Assert.Equal(Enumerable.Range(0, 1000).Select(static i => $"P{i}"), made.Select(static p => p.Number.Value));
        Assert.Equal(1000, await Coracle.Count(Token));
    }

    [Fact]
    public async Task FindOrCreate_takes_the_opener_and_a_race_it_loses_hands_back_the_row_that_won()
    {
        await using var database = await StartDatabaseAsync();
        var number = CoracleNumber.Create("1", "Number");

        var (row, created) = await Coracle.FindOrCreate(p => p.Number == number, async () =>
        {
            await Coracle.Create(new CoracleLine("1", 3));
            return await Coracle.Create(new CoracleLine("1", 2));
        }, Token);

        Assert.Equal((3, false), (row.Seats, created));
        Assert.Equal(1, await Coracle.Count(Token));
    }

    private static IEnumerable<Coracle.CreateRequest> Requests(params string[] numbers) =>
        numbers.Select(static n => new Coracle.CreateRequest { Number = n, Seats = 2 });

    private static async Task<(string, string?)[]> StoredAsync(IReadOnlyList<Coracle> made)
    {
        var stored = new List<(string, string?)>();
        foreach (var coracle in made)
        {
            var found = await Coracle.Find(coracle.Id, Token);
            stored.Add((found.Number.Value, found.Painted));
        }

        return [.. stored];
    }

    private static ClaimsPrincipal Signed(string role) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Role, role)], "Test"));

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString).AddInterceptors(_saves));

    // How often SaveChanges ran to its end.
    private sealed class SaveCount : SaveChangesInterceptor
    {
        public int Count { get; private set; }

        public override ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
        {
            Count++;
            return base.SavedChangesAsync(eventData, result, cancellationToken);
        }
    }
}
