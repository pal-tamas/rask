using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data.Tests;

/// <summary>
///     F-25, F-24, F-69: the writes over many rows of one aggregate type — <c>Where(…).ExecuteUpdate(…)</c>/<c>.ExecuteDelete()</c> as one
///     statement that still keeps the stamps, the locks and the one-aggregate rule; <c>FindOrCreate</c> and
///     <c>Import</c> through the aggregate itself, its rules asked.
/// </summary>
public sealed class BulkWritesTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task ExecuteDelete_deletes_the_rows_it_matches_and_counts_them()
    {
        await using var database = await StartAsync();
        await FirkinsAsync(("A", "a1", 1), ("A", "a2", 2), ("B", "b1", 3));

        var deleted = await Firkin.Where(c => c.Shelf == "A").ExecuteDelete(Token);

        Assert.Equal(2, deleted);
        Assert.Equal(["b1"], await LabelsAsync(database));
    }

    [Fact]
    public async Task Every_row_is_written_only_where_every_row_is_said()
    {
        await using var database = await StartAsync();
        await FirkinsAsync(("A", "a1", 1), ("B", "b1", 3));
        string? shelf = null;

        var typed = await Record.ExceptionAsync(() => Firkin.Where(shelf, (c, s) => c.Shelf == s).ExecuteDelete(Token));
        var given = await Record.ExceptionAsync(() => Firkin.Where("A", (c, s) => c.Shelf == s).Where(c => c.Units > 0).ExecuteDelete(Token));
        var changed = await Record.ExceptionAsync(() => Firkin.All.Where(shelf, (c, s) => c.Shelf == s).ExecuteUpdate(s => s.SetProperty(c => c.Units, 0), Token));

        Assert.Contains("Firkin.All", Assert.IsType<InvalidOperationException>(typed).Message, StringComparison.Ordinal);
        Assert.IsType<InvalidOperationException>(given); // refused where it is written, not once a value is missing
        Assert.IsType<InvalidOperationException>(changed);
        Assert.Equal(["a1", "b1"], await LabelsAsync(database));

        Assert.Equal(2, await Firkin.All.ExecuteDelete(Token));
        Assert.Empty(await LabelsAsync(database));
    }

    [Fact]
    public async Task ExecuteDelete_refuses_an_aggregate_whose_ValidateDelete_asks_each_row()
    {
        await using var database = await StartAsync();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Voyage.Where(v => v.Seats > 0).ExecuteDelete(Token));

        Assert.Contains("Deleting()", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Voyage.Delete(id)", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecuteDelete_refuses_rows_of_a_locked_parent_and_deletes_nothing()
    {
        await using var database = await StartAsync();
        var closed = await PeriodAsync(database, "March", close: false);
        var open = await PeriodAsync(database, "April", close: false);
        await GeneratedModelWrites.Create(FirkinSlip.Into(closed.Id, "package"), cancellationToken: Token);
        await GeneratedModelWrites.Create(FirkinSlip.Into(open.Id, "oil"), cancellationToken: Token);
        closed.Close();
        await database.Context.SaveChangesAsync(Token);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => FirkinSlip.Where(s => s.Text != "").ExecuteDelete(Token));

        Assert.Equal(TallyNote.PeriodClosed, Assert.Single(refused.Failures).Message);
        Assert.Equal(2, await database.Context.Set<FirkinSlip>().CountAsync(Token));
    }

    [Fact]
    public async Task ExecuteUpdate_sets_the_columns_and_stamps_UpdatedAt_and_Version_as_a_save_would()
    {
        await using var database = await StartAsync();
        var tun = await GeneratedModelWrites.Create(Tun.On("A", 1), cancellationToken: Token);
        var before = (await database.Load<Tun>(tun.Id, Token))!;

        var changed = await Tun.Where(c => c.Shelf == "A").ExecuteUpdate(s => s.SetProperty(c => c.Units, 9), Token);

        var after = (await database.Load<Tun>(tun.Id, Token))!;
        Assert.Equal(1, changed);
        Assert.Equal((9, new RowVersion(before.Version.Value + 1)), (after.Units, after.Version));
        Assert.True(after.UpdatedAt >= before.UpdatedAt);
    }

    [Fact]
    public async Task ExecuteUpdate_refuses_an_aggregate_whose_Saving_asks_each_row_and_changes_nothing()
    {
        await using var database = await StartAsync();
        await FirkinsAsync(("A", "a1", 1));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Firkin.Where(c => c.Shelf == "A").ExecuteUpdate(s => s.SetProperty(c => c.Units, -5), Token));

        Assert.Contains("overrides Saving()", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Firkin.Where(where).ForEach", refused.Message, StringComparison.Ordinal);
        Assert.Equal(1, (await database.Context.Set<Firkin>().AsNoTracking().SingleAsync(Token)).Units);
    }

    [Fact]
    public async Task ExecuteUpdate_refuses_an_aggregate_whose_only_rule_is_Updating_and_changes_nothing()
    {
        await using var database = await StartAsync();
        await GeneratedModelWrites.Create(Pin.On("A", tapped: true), cancellationToken: Token);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Pin.Where(k => k.Shelf == "A").ExecuteUpdate(s => s.SetProperty(k => k.Shelf, "B"), Token));

        Assert.Contains("Pin overrides Updating(changed)", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Pin.Where(where).ForEach", refused.Message, StringComparison.Ordinal);
        Assert.Equal("A", (await database.Context.Set<Pin>().AsNoTracking().SingleAsync(Token)).Shelf);
    }

    [Fact]
    public async Task ExecuteUpdate_refuses_a_row_moved_into_a_locked_parent_and_rolls_the_statement_back()
    {
        await using var database = await StartAsync();
        var closed = await PeriodAsync(database, "March", close: true);
        var open = await PeriodAsync(database, "April", close: false);
        var note = TallyNote.Into(open.Id, "Package");
        database.Context.Add(note);
        await database.Context.SaveChangesAsync(Token);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() =>
            TallyNote.Where(n => n.Id == note.Id).ExecuteUpdate(s => s.SetProperty(n => n.Period, closed.Id), Token));

        Assert.Equal(["Period"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(open.Id, (await database.Load<TallyNote>(note.Id, Token))!.Period);
    }

    [Fact]
    public async Task ExecuteUpdate_of_only_the_excepted_columns_passes_under_a_locked_parent_and_any_other_is_refused()
    {
        await using var database = await StartAsync();
        var refund = TallyRefund.Named("Spring 2026");
        var transaction = TallyTransaction.Of(30);
        transaction.ClaimFor(refund.Id);
        database.Context.AddRange(refund, transaction);
        await database.Context.SaveChangesAsync(Token);
        refund.FileAt("Budapest");
        await database.Context.SaveChangesAsync(Token);
        var foreign = Guid.CreateVersion7();

        await TallyTransaction.Where(t => t.Id == transaction.Id).ExecuteUpdate(s => s.SetProperty(t => t.OtherRefundId, foreign), Token);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() =>
            TallyTransaction.Where(t => t.Id == transaction.Id).ExecuteUpdate(s => s.SetProperty(t => t.Litres, 40m), Token));

        var stored = (await database.Load<TallyTransaction>(transaction.Id, Token))!;
        Assert.Equal((foreign, 30m), (stored.OtherRefundId, stored.Litres));
        Assert.Contains("holds these", Assert.Single(refused.Failures).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_set_write_counts_as_one_aggregate_so_a_second_one_beside_it_is_refused()
    {
        await using var database = await StartAsync(AggregatePolicy.Throw);
        await GeneratedModelWrites.Create(Tun.On("A", 1), cancellationToken: Token);

        var refused = await Assert.ThrowsAsync<ManyAggregatesException>(() => Db.Transaction(async () =>
        {
            await Tun.Where(c => c.Shelf == "A").ExecuteUpdate(s => s.SetProperty(c => c.Units, 2), Token);
            await GeneratedModelWrites.Create(Widget.Create("anvil"), cancellationToken: Token);
        }, cancellationToken: Token));

        Assert.Contains("Tun (set)", refused.Aggregates);
        Assert.Equal(1, (await database.Context.Set<Tun>().AsNoTracking().SingleAsync(Token)).Units);
    }

    [Fact]
    public async Task FindOrCreate_hands_back_the_stored_one_unchanged_and_writes_nothing()
    {
        await using var database = await StartAsync();
        await FirkinsAsync(("A", "a1", 4));
        using var saves = Db.Record();
        var built = false;

        var (found, foundNow) = await Firkin.FindOrCreate(c => c.Label == "a1", () =>
        {
            built = true;
            return Firkin.On("A", "a1", 9);
        }, Token);

        Assert.Equal((4, 1, false, false), (found.Units, found.Version.Value, built, foundNow));
        Assert.Empty(saves.Transactions);
        Assert.Equal(1, await database.Context.Set<Firkin>().CountAsync(Token));
    }

    [Fact]
    public async Task FindOrCreate_saves_what_the_factory_builds_when_none_matches()
    {
        await using var database = await StartAsync();

        var (made, madeNow) = await Firkin.FindOrCreate(c => c.Label == "a1", () => Firkin.On("A", "a1", 1), Token);

        Assert.True(madeNow);
        Assert.NotEqual(0, made.Id);
        Assert.Equal(["a1"], await LabelsAsync(database));
    }

    [Fact]
    public async Task FindOrCreate_refuses_a_match_of_more_than_one()
    {
        await using var database = await StartAsync();
        await FirkinsAsync(("A", "a1", 1), ("A", "a2", 2));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Firkin.FindOrCreate(c => c.Shelf == "A", () => Firkin.On("A", "a3", 1), Token));

        Assert.Contains("matched more than one Firkin", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Import_saves_every_row_through_the_factory_in_batches()
    {
        await using var database = await StartAsync();
        var lines = Enumerable.Range(1, 7).Select(static i => new FirkinLine("A", $"a{i}", i)).ToList();

        var result = await Firkin.Import(lines, static l => Firkin.On(l.Shelf, l.Label, l.Count), static o => o.BatchSize = 3, Token);

        Assert.Equal(7, result.Inserted);
        Assert.Equal(7, await database.Context.Set<Firkin>().CountAsync(Token));
    }

    [Fact]
    public async Task Import_collects_the_rows_its_rules_refuse_with_their_position_and_saves_the_rest()
    {
        await using var database = await StartAsync();
        FirkinLine[] lines = [new("A", "a1", 1), new("A", "a2", -1), new("A", "a3", 3)];

        var result = await Firkin.Import(lines, static l => Firkin.On(l.Shelf, l.Label, l.Count), static o => o.OnInvalid = ImportFailure.Collect, Token);

        var failure = Assert.Single(result.Failures);
        Assert.Equal((1, "a2"), (failure.Index, failure.Row.Label));
        Assert.Equal(Firkin.Negative, Assert.Single(failure.Refusal.Failures).Message);
        Assert.Equal(["a1", "a3"], await LabelsAsync(database));
    }

    [Fact]
    public async Task Import_that_collects_its_refusals_is_refused_inside_a_transaction()
    {
        await using var database = await StartAsync();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Db.Transaction(() =>
            Firkin.Import([new FirkinLine("A", "a1", 1)], static l => Firkin.On(l.Shelf, l.Label, l.Count),
                static o => o.OnInvalid = ImportFailure.Collect, Token), cancellationToken: Token));

        Assert.Contains("ImportFailure.Collect", refused.Message, StringComparison.Ordinal);
    }

    private static async Task FirkinsAsync(params (string Shelf, string Label, int Units)[] firkins)
    {
        foreach (var (shelf, label, units) in firkins)
        {
            await GeneratedModelWrites.Create(Firkin.On(shelf, label, units), cancellationToken: Token);
        }
    }

    private static Task<List<string>> LabelsAsync(TestDatabase database) =>
        database.Context.Set<Firkin>().AsNoTracking().OrderBy(c => c.Label).Select(c => c.Label).ToListAsync(Token);

    private static async Task<TallyPeriod> PeriodAsync(TestDatabase database, string name, bool close)
    {
        var period = TallyPeriod.Open(name);
        if (close)
        {
            period.Close();
        }

        database.Context.Add(period);
        await database.Context.SaveChangesAsync(Token);
        return period;
    }

    // The batch write (Import) is going — one save is one aggregate — so their tests run with the check off.
    private Task<TestDatabase> StartAsync(AggregatePolicy policy = AggregatePolicy.Off) =>
        TestDatabase.Start(
            o => o.UseSqlite(_sqlite.ConnectionString),
            services: s => s.Configure<RaskDataOptions>(o => o.OneAggregatePerTransaction = policy),
            cancellationToken: Token);
}
