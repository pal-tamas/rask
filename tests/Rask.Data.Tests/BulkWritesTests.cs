using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data.Tests;

/// <summary>
///     F-25, F-24, F-69: the writes over many rows of one aggregate type — <c>UpdateWhere</c>/<c>DeleteWhere</c> as one
///     statement that still keeps the stamps, the locks and the one-aggregate rule; <c>UpdateEach</c>, <c>FindOrCreate</c> and
///     <c>Import</c> through the aggregate itself, its rules asked.
/// </summary>
public sealed class BulkWritesTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task DeleteWhere_deletes_the_rows_it_matches_and_counts_them()
    {
        await using var database = await StartAsync();
        await FirkinsAsync(("A", "a1", 1), ("A", "a2", 2), ("B", "b1", 3));

        var deleted = await Firkin.DeleteWhere(c => c.Shelf == "A", Token);

        Assert.Equal(2, deleted);
        Assert.Equal(["b1"], await LabelsAsync(database));
    }

    [Fact]
    public async Task DeleteWhere_on_a_soft_deleted_aggregate_stamps_the_rows_and_keeps_them()
    {
        await using var database = await StartAsync();
        await GeneratedModelWrites.Create(Widget.Create("anvil"), cancellationToken: Token);
        await GeneratedModelWrites.Create(Widget.Create("hammer"), cancellationToken: Token);

        await Widget.DeleteWhere(w => w.Name == "anvil", Token);

        Assert.Equal(1, await Widget.Count(Token));
        Assert.Equal(2, await database.Context.Set<Widget>().IgnoreQueryFilters().CountAsync(Token));
    }

    [Fact]
    public async Task DeleteWhere_refuses_an_aggregate_whose_ValidateDelete_asks_each_row()
    {
        await using var database = await StartAsync();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Voyage.DeleteWhere(v => v.Seats > 0, Token));

        Assert.Contains("DeletionRules()", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Voyage.Delete(id)", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeleteWhere_refuses_rows_of_a_locked_parent_and_deletes_nothing()
    {
        await using var database = await StartAsync();
        var closed = await PeriodAsync(database, "March", close: false);
        var open = await PeriodAsync(database, "April", close: false);
        await GeneratedModelWrites.Create(FirkinSlip.Into(closed.Id, "fuel"), cancellationToken: Token);
        await GeneratedModelWrites.Create(FirkinSlip.Into(open.Id, "oil"), cancellationToken: Token);
        closed.Close();
        await database.Context.SaveChangesAsync(Token);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => FirkinSlip.DeleteWhere(s => s.Text != "", Token));

        Assert.Equal(TallyNote.PeriodClosed, Assert.Single(refused.Failures).Message);
        Assert.Equal(2, await database.Context.Set<FirkinSlip>().CountAsync(Token));
    }

    [Fact]
    public async Task UpdateWhere_sets_the_columns_and_stamps_UpdatedAt_and_Version_as_a_save_would()
    {
        await using var database = await StartAsync();
        var tun = await GeneratedModelWrites.Create(Tun.On("A", 1), cancellationToken: Token);
        var before = (await database.Load<Tun>(tun.Id, Token))!;

        var changed = await Tun.UpdateWhere(c => c.Shelf == "A", s => s.SetProperty(c => c.Units, 9), Token);

        var after = (await database.Load<Tun>(tun.Id, Token))!;
        Assert.Equal(1, changed);
        Assert.Equal((9, before.Version + 1), (after.Units, after.Version));
        Assert.True(after.UpdatedAt >= before.UpdatedAt);
    }

    [Fact]
    public async Task UpdateWhere_refuses_an_aggregate_whose_Validate_asks_each_row_and_changes_nothing()
    {
        await using var database = await StartAsync();
        await FirkinsAsync(("A", "a1", 1));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Firkin.UpdateWhere(c => c.Shelf == "A", s => s.SetProperty(c => c.Units, -5), Token));

        Assert.Contains("overrides Rules()", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Firkin.UpdateEach", refused.Message, StringComparison.Ordinal);
        Assert.Equal(1, (await database.Context.Set<Firkin>().AsNoTracking().SingleAsync(Token)).Units);
    }

    [Fact]
    public async Task UpdateWhere_refuses_a_row_moved_into_a_locked_parent_and_rolls_the_statement_back()
    {
        await using var database = await StartAsync();
        var closed = await PeriodAsync(database, "March", close: true);
        var open = await PeriodAsync(database, "April", close: false);
        var note = TallyNote.Into(open.Id, "Fuel");
        database.Context.Add(note);
        await database.Context.SaveChangesAsync(Token);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() =>
            TallyNote.UpdateWhere(n => n.Id == note.Id, s => s.SetProperty(n => n.Period, closed.Id), Token));

        Assert.Equal(["Period"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(open.Id, (await database.Load<TallyNote>(note.Id, Token))!.Period);
    }

    [Fact]
    public async Task UpdateWhere_of_only_the_excepted_columns_passes_under_a_locked_parent_and_any_other_is_refused()
    {
        await using var database = await StartAsync();
        var refund = TallyRefund.Named("Gas 2026");
        var transaction = TallyTransaction.Of(30);
        transaction.ClaimFor(refund.Id);
        database.Context.AddRange(refund, transaction);
        await database.Context.SaveChangesAsync(Token);
        refund.FileAt("Budapest");
        await database.Context.SaveChangesAsync(Token);
        var foreign = Guid.CreateVersion7();

        await TallyTransaction.UpdateWhere(t => t.Id == transaction.Id, s => s.SetProperty(t => t.ForeignRefundId, foreign), Token);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() =>
            TallyTransaction.UpdateWhere(t => t.Id == transaction.Id, s => s.SetProperty(t => t.Litres, 40m), Token));

        var stored = (await database.Load<TallyTransaction>(transaction.Id, Token))!;
        Assert.Equal((foreign, 30m), (stored.ForeignRefundId, stored.Litres));
        Assert.Contains("holds these", Assert.Single(refused.Failures).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_set_write_counts_as_one_aggregate_so_a_second_one_beside_it_is_refused()
    {
        await using var database = await StartAsync();
        await GeneratedModelWrites.Create(Tun.On("A", 1), cancellationToken: Token);

        var refused = await Assert.ThrowsAsync<ManyAggregatesException>(() => Db.Transaction(async () =>
        {
            await Tun.UpdateWhere(c => c.Shelf == "A", s => s.SetProperty(c => c.Units, 2), Token);
            await GeneratedModelWrites.Create(Widget.Create("anvil"), cancellationToken: Token);
        }, cancellationToken: Token));

        Assert.Contains("Tun (set)", refused.Aggregates);
        Assert.Equal(1, (await database.Context.Set<Tun>().AsNoTracking().SingleAsync(Token)).Units);
    }

    [Fact]
    public async Task UpdateEach_runs_the_method_on_each_aggregate_and_writes_it_through_its_rules()
    {
        await using var database = await StartAsync();
        await FirkinsAsync(("A", "a1", 1), ("A", "a2", 2), ("B", "b1", 3));

        var updated = await Firkin.UpdateEach(c => c.Shelf == "A", c => c.Restock(c.Units * 10), batchSize: 1, Token);

        Assert.Equal(2, updated);
        Assert.Equal([10, 20, 3], await database.Context.Set<Firkin>().AsNoTracking().OrderBy(c => c.Id).Select(c => c.Units).ToListAsync(Token));
    }

    [Fact]
    public async Task UpdateEach_rolls_back_only_the_refused_batch_and_keeps_the_ones_before_it()
    {
        await using var database = await StartAsync();
        await FirkinsAsync(("A", "a1", 1), ("A", "a2", 2), ("A", "a3", 3));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() =>
            Firkin.UpdateEach(c => c.Shelf == "A", c => c.Restock(c.Label == "a2" ? -1 : c.Units + 1), batchSize: 1, Token));

        Assert.Equal(Firkin.Negative, Assert.Single(refused.Failures).Message);
        Assert.Equal([2, 2, 3], await database.Context.Set<Firkin>().AsNoTracking().OrderBy(c => c.Id).Select(c => c.Units).ToListAsync(Token));
    }

    [Fact]
    public async Task UpdateEach_is_one_batch_of_its_own_aggregates_which_the_one_aggregate_rule_lets_through()
    {
        await using var database = await StartAsync();
        await FirkinsAsync(("A", "a1", 1), ("A", "a2", 2));
        using var saves = Db.Record();

        await Firkin.UpdateEach(c => c.Shelf == "A", c => c.MoveTo("B"), cancellationToken: Token);

        var batch = Assert.Single(saves.Transactions);
        Assert.Equal(2, batch.Aggregates.Count);
        Assert.StartsWith("Firkin.UpdateEach", batch.ManyAggregates, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FindOrCreate_hands_back_the_stored_one_unchanged_and_writes_nothing()
    {
        await using var database = await StartAsync();
        await FirkinsAsync(("A", "a1", 4));
        using var saves = Db.Record();
        var built = false;

        var found = await Firkin.FindOrCreate(c => c.Label == "a1", () =>
        {
            built = true;
            return Firkin.On("A", "a1", 9);
        }, Token);

        Assert.Equal((4, 0, false), (found.Units, found.Version, built));
        Assert.Empty(saves.Transactions);
        Assert.Equal(1, await database.Context.Set<Firkin>().CountAsync(Token));
    }

    [Fact]
    public async Task FindOrCreate_saves_what_the_factory_builds_when_none_matches()
    {
        await using var database = await StartAsync();

        var made = await Firkin.FindOrCreate(c => c.Label == "a1", () => Firkin.On("A", "a1", 1), Token);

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

    // The batch writes (UpdateEach, Import) are going — one save is one aggregate — so their tests run with the check off.
    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(
            o => o.UseSqlite(_sqlite.ConnectionString),
            services: static s => s.Configure<RaskDataOptions>(static o => o.OneAggregatePerTransaction = AggregatePolicy.Off),
            cancellationToken: Token);
}
