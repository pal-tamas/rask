using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     <c>HasMany&lt;T&gt;</c> of another aggregate — the rows whose <c>BelongsTo</c> names this one, its dependents: asked as a
///     query and never loaded, and deleted with it by the database's cascade, after every rule said yes.
/// </summary>
public sealed class DependentsTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    private readonly CommandLog _commands = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_dependents_are_counted_and_asked_in_SQL_and_never_loaded_into_the_parent()
    {
        await using var database = await StartDatabaseAsync();
        var file = await FileAsync(database, 3, filed: 1);

        var found = (await StatementFile.Find(file.Id, Token))!;
        var all = await found.Lines.Count(Token);
        var filed = await found.Lines.Count(l => l.Filed, Token);
        var any = await found.Lines.Any(l => l.Amount > 100m, Token);
        var amounts = await found.Lines.Where(l => !l.Filed).Select(l => l.Amount);

        Assert.Equal((3, 1, false), (all, filed, any));
        Assert.Equal([1m, 2m], amounts.Order());
        Assert.Throws<InvalidOperationException>(() => found.Lines.Count);
    }

    [Fact]
    public async Task A_parent_never_saved_has_no_dependents()
    {
        await using var database = await StartDatabaseAsync();

        var file = StatementFile.Named("new");

        Assert.Equal(0, await file.Lines.Count(Token));
    }

    [Fact]
    public async Task Deleting_the_parent_deletes_its_dependents_and_theirs_first()
    {
        await using var database = await StartDatabaseAsync();
        var file = await FileAsync(database, 3, filed: 0);
        var line = await database.Context.Set<StatementLine>().FirstAsync(Token);
        database.Context.Add(StatementNote.On(line, "checked"));
        await database.Context.SaveChangesAsync(Token);

        await StatementFile.Delete(file.Id, cancellationToken: Token);

        Assert.Equal(0, await database.Context.Set<StatementFile>().CountAsync(Token));
        Assert.Equal(0, await database.Context.Set<StatementLine>().CountAsync(Token));
        Assert.Equal(0, await database.Context.Set<StatementNote>().CountAsync(Token));
    }

    [Fact]
    public async Task The_parents_own_refusal_deletes_nothing()
    {
        await using var database = await StartDatabaseAsync();
        var file = await FileAsync(database, 3, filed: 1);

        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => StatementFile.Delete(file.Id, cancellationToken: Token));

        Assert.Equal(StatementFile.HoldsFiled, Assert.Single(refused.Failures).Message);
        Assert.Equal(3, await database.Context.Set<StatementLine>().CountAsync(Token));
        Assert.Equal(1, await database.Context.Set<StatementFile>().CountAsync(Token));
    }

    [Fact]
    public async Task A_dependents_own_refusal_deletes_nothing_and_is_told_in_its_words()
    {
        await using var database = await StartDatabaseAsync();
        var file = await FileAsync(database, 3, filed: 0);
        var last = await database.Context.Set<StatementLine>().OrderByDescending(l => l.Id).FirstAsync(Token);
        last.Lock();
        await database.Context.SaveChangesAsync(Token);

        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => StatementFile.Delete(file.Id, cancellationToken: Token));

        Assert.Equal(StatementLine.Stays, Assert.Single(refused.Failures).Message);
        Assert.Equal(3, await database.Context.Set<StatementLine>().CountAsync(Token));
    }

    [Fact]
    public async Task A_dependents_own_dependent_refusing_deletes_nothing_either()
    {
        await using var database = await StartDatabaseAsync();
        var file = await FileAsync(database, 2, filed: 0);
        var line = await database.Context.Set<StatementLine>().FirstAsync(Token);
        database.Context.Add(StatementNote.On(line, "keep", pinned: true));
        await database.Context.SaveChangesAsync(Token);

        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => StatementFile.Delete(file.Id, cancellationToken: Token));

        Assert.Equal(StatementNote.Kept, Assert.Single(refused.Failures).Message);
        Assert.Equal(2, await database.Context.Set<StatementLine>().CountAsync(Token));
    }

    [Fact]
    public async Task A_tried_delete_tells_a_dependents_refusal_and_deletes_nothing()
    {
        await using var database = await StartDatabaseAsync();
        var file = await FileAsync(database, 2, filed: 0);
        var line = await database.Context.Set<StatementLine>().FirstAsync(Token);
        line.Lock();
        await database.Context.SaveChangesAsync(Token);

        var refused = await GeneratedOperations.TryRemove<StatementFile>(file.Id, version: null, Token);

        Assert.Equal(StatementLine.Stays, Assert.Single(refused).Message);
        Assert.Equal(2, await database.Context.Set<StatementLine>().CountAsync(Token));
    }

    [Fact]
    public async Task Deleting_the_parent_in_hand_deletes_its_dependents_too()
    {
        await using var database = await StartDatabaseAsync();
        var file = await FileAsync(database, 2, filed: 0);

        var found = (await StatementFile.Find(file.Id, Token))!;
        found.Delete();
        await found.Save(cancellationToken: Token);

        Assert.Equal(0, await database.Context.Set<StatementLine>().CountAsync(Token));
        Assert.Equal(0, await database.Context.Set<StatementFile>().CountAsync(Token));
    }

    [Fact]
    public async Task On_a_context_of_the_callers_the_dependents_are_asked_first_and_go_in_its_save()
    {
        await using var database = await StartDatabaseAsync();
        var file = await FileAsync(database, 2, filed: 0);

        await StatementFile.Delete(file.Id, db: database.Context, cancellationToken: Token);
        var staged = database.Context.ChangeTracker.Entries<StatementLine>().Count();
        await database.Context.SaveChangesAsync(Token);

        Assert.Equal(0, staged);
        Assert.Equal(0, await database.Context.Set<StatementLine>().CountAsync(Token));
    }

    [Fact]
    public async Task A_set_delete_of_a_parent_with_dependents_is_refused_and_names_the_delete_that_asks()
    {
        await using var database = await StartDatabaseAsync();
        var file = LedgerFile.Open();
        database.Context.AddRange(file, LedgerEntry.In(file));
        await database.Context.SaveChangesAsync(Token);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => LedgerFile.DeleteWhere(f => f.Id != Guid.Empty, Token));

        Assert.Contains("holds its LedgerEntry rows as dependents (Entries)", refused.Message, StringComparison.Ordinal);
        Assert.Contains("LedgerFile.Delete(id)", refused.Message, StringComparison.Ordinal);
        Assert.Equal(1, await database.Context.Set<LedgerEntry>().CountAsync(Token));
    }

    [Fact]
    public async Task The_fallback_asks_each_dependent_and_still_deletes_with_one_DELETE()
    {
        await using var database = await StartDatabaseAsync();
        var file = await FileAsync(database, 3, filed: 0);
        var line = await database.Context.Set<StatementLine>().FirstAsync(Token);
        database.Context.Add(StatementNote.On(line, "checked"));
        await database.Context.SaveChangesAsync(Token);
        _commands.Clear();

        await StatementFile.Delete(file.Id, cancellationToken: Token);

        Assert.Equal([TableOf<StatementFile>(database)], _commands.Deletes);
        Assert.Equal(0, await database.Context.Set<StatementLine>().CountAsync(Token));
        Assert.Equal(0, await database.Context.Set<StatementNote>().CountAsync(Token));
    }

    [Fact]
    public async Task Query_shaped_dependents_are_counted_once_and_the_parent_goes_with_one_DELETE_that_cascades()
    {
        await using var database = await StartDatabaseAsync();
        var file = await LedgerAsync(database, entries: 3, linesEach: 2);
        _commands.Clear();

        await LedgerFile.Delete(file.Id, cancellationToken: Token);

        Assert.Equal([TableOf<LedgerFile>(database)], _commands.Deletes);
        Assert.Single(_commands.Counts, table => string.Equals(table, TableOf<LedgerEntry>(database), StringComparison.Ordinal));
        Assert.Equal(0, await database.Context.Set<LedgerEntry>().CountAsync(Token));
        Assert.Equal(0, await database.Context.Set<LedgerLine>().CountAsync(Token));
        Assert.Equal(0, await database.Context.Set<LedgerMark>().CountAsync(Token));
        Assert.Equal(0, await database.Context.Set<LedgerFile>().CountAsync(Token));
    }

    [Fact]
    public async Task Query_shaped_dependents_that_refuse_are_counted_and_nothing_is_deleted()
    {
        await using var database = await StartDatabaseAsync();
        var file = await LedgerAsync(database, entries: 3, linesEach: 1);
        var claim = LedgerClaim.Open();
        database.Context.Add(claim);
        foreach (var entry in await database.Context.Set<LedgerEntry>().Take(2).ToListAsync(Token))
        {
            entry.HoldFor(claim);
        }

        await database.Context.SaveChangesAsync(Token);
        _commands.Clear();

        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => LedgerFile.Delete(file.Id, cancellationToken: Token));

        Assert.Equal($"{LedgerEntry.Held} (2)", Assert.Single(refused.Failures).Message);
        Assert.Empty(_commands.Deletes);
        Assert.Equal(3, await database.Context.Set<LedgerEntry>().CountAsync(Token));
        Assert.Equal(3, await database.Context.Set<LedgerLine>().CountAsync(Token));
        Assert.Equal(1, await database.Context.Set<LedgerFile>().CountAsync(Token));
    }

    [Fact]
    public async Task A_query_shaped_dependents_own_dependent_refusing_deletes_nothing()
    {
        await using var database = await StartDatabaseAsync();
        var file = await LedgerAsync(database, entries: 2, linesEach: 0);
        var entry = await database.Context.Set<LedgerEntry>().FirstAsync(Token);
        database.Context.Add(LedgerMark.On(entry, pinned: true));
        await database.Context.SaveChangesAsync(Token);

        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => LedgerFile.Delete(file.Id, cancellationToken: Token));

        Assert.Equal($"{LedgerMark.Kept} (1)", Assert.Single(refused.Failures).Message);
        Assert.Equal(2, await database.Context.Set<LedgerEntry>().CountAsync(Token));
        Assert.Equal(3, await database.Context.Set<LedgerMark>().CountAsync(Token));
    }

    [Fact]
    public async Task Each_query_shaped_rule_that_refuses_is_told_with_its_own_count()
    {
        await using var database = await StartDatabaseAsync();
        var file = await LedgerAsync(database, entries: 1, linesEach: 0);
        var entry = await database.Context.Set<LedgerEntry>().FirstAsync(Token);
        database.Context.AddRange(LedgerMark.On(entry, pinned: true), LedgerMark.On(entry, flags: 1), LedgerMark.On(entry, flags: 2));
        await database.Context.SaveChangesAsync(Token);

        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => LedgerFile.Delete(file.Id, cancellationToken: Token));

        Assert.Equal([$"{LedgerMark.Kept} (1)", $"{LedgerMark.Flagged} (2)"], refused.Failures.Select(f => f.Message));
        Assert.Equal(4, await database.Context.Set<LedgerMark>().CountAsync(Token));
    }

    [Fact]
    public async Task A_tried_delete_counts_the_refusing_dependents_and_deletes_nothing()
    {
        await using var database = await StartDatabaseAsync();
        var file = await LedgerAsync(database, entries: 2, linesEach: 0);
        var claim = LedgerClaim.Open();
        database.Context.Add(claim);
        (await database.Context.Set<LedgerEntry>().FirstAsync(Token)).HoldFor(claim);
        await database.Context.SaveChangesAsync(Token);

        var refused = await GeneratedOperations.TryRemove<LedgerFile>(file.Id, version: null, Token);

        Assert.Equal($"{LedgerEntry.Held} (1)", Assert.Single(refused).Message);
        Assert.Equal(2, await database.Context.Set<LedgerEntry>().CountAsync(Token));
    }

    [Fact]
    public async Task A_lone_delete_asks_its_condition_of_its_own_row_and_says_its_words()
    {
        await using var database = await StartDatabaseAsync();
        await LedgerAsync(database, entries: 2, linesEach: 0);
        var claim = LedgerClaim.Open();
        database.Context.Add(claim);
        var held = await database.Context.Set<LedgerEntry>().OrderBy(e => e.Id).FirstAsync(Token);
        var free = await database.Context.Set<LedgerEntry>().OrderBy(e => e.Id).LastAsync(Token);
        held.HoldFor(claim);
        await database.Context.SaveChangesAsync(Token);
        database.Context.ChangeTracker.Clear();

        var refused = await Assert.ThrowsAsync<RaskValidationException>(() => LedgerEntry.Delete(held.Id, cancellationToken: Token));
        var tried = await GeneratedOperations.TryRemove<LedgerEntry>(held.Id, version: null, Token);
        await LedgerEntry.Delete(free.Id, cancellationToken: Token);

        Assert.Equal(LedgerEntry.Held, Assert.Single(refused.Failures).Message);
        Assert.Equal(LedgerEntry.Held, Assert.Single(tried).Message);
        Assert.Equal([held.Id], await database.Context.Set<LedgerEntry>().Select(e => e.Id).ToListAsync(Token));
    }

    [Fact]
    public async Task The_parents_delete_leaves_another_tenants_rows_alone()
    {
        await using var database = await StartDatabaseAsync();
        ShopBatch own, other;
        using (Tenant.Use(7))
        {
            own = ShopBatch.Open();
            await own.Save(cancellationToken: Token);
            await ShopBatchItem.In(own).Save(cancellationToken: Token);
        }

        using (Tenant.Use(8))
        {
            other = ShopBatch.Open();
            await other.Save(cancellationToken: Token);
            await ShopBatchItem.In(other).Save(cancellationToken: Token);
            await ShopBatchItem.In(other).Save(cancellationToken: Token);
        }

        using (Tenant.Use(7))
        {
            await ShopBatch.Delete(own.Id, cancellationToken: Token);
        }

        int left;
        using (Tenant.Use(8))
        {
            left = await other.Items.Count(Token);
        }

        Assert.Equal(2, left);
        Assert.Equal(2, await database.Context.Set<ShopBatchItem>().IgnoreQueryFilters().CountAsync(Token));
    }

    [Fact]
    public async Task The_dependents_query_reads_the_tenant_in_flight()
    {
        await using var database = await StartDatabaseAsync();
        ShopBatch batch;
        using (Tenant.Use(7))
        {
            batch = ShopBatch.Open();
            await batch.Save(cancellationToken: Token);
            await ShopBatchItem.In(batch).Save(cancellationToken: Token);
            await ShopBatchItem.In(batch).Save(cancellationToken: Token);
        }

        int own, other;
        using (Tenant.Use(7))
        {
            own = await batch.Items.Count(Token);
        }

        using (Tenant.Use(8))
        {
            other = await batch.Items.Count(Token);
        }

        Assert.Equal((2, 0), (own, other));
    }

    // A file of `count` lines, the first `filed` of them filed, saved through the context.
    private static async Task<StatementFile> FileAsync(TestDatabase database, int count, int filed)
    {
        var file = StatementFile.Named("May");
        database.Context.Add(file);
        for (var i = 0; i < count; i++)
        {
            var line = StatementLine.Of(file, i + 1);
            if (i >= count - filed)
            {
                line.MarkFiled();
            }

            database.Context.Add(line);
        }

        await database.Context.SaveChangesAsync(Token);
        database.Context.ChangeTracker.Clear();
        return file;
    }

    private static string TableOf<T>(TestDatabase database) => database.Context.Model.FindEntityType(typeof(T))!.GetTableName()!;

    // A file of `entries` entries with `linesEach` lines each, every entry with one mark, saved through the context.
    private static async Task<LedgerFile> LedgerAsync(TestDatabase database, int entries, int linesEach)
    {
        var file = LedgerFile.Open();
        database.Context.Add(file);
        for (var i = 0; i < entries; i++)
        {
            var entry = LedgerEntry.In(file, linesEach);
            database.Context.AddRange(entry, LedgerMark.On(entry));
        }

        await database.Context.SaveChangesAsync(Token);
        database.Context.ChangeTracker.Clear();
        return file;
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString).AddInterceptors(_commands), cancellationToken: Token);
}
