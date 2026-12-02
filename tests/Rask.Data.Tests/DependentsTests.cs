using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     <c>HasMany&lt;T&gt;</c> of another aggregate — the rows whose <c>BelongsTo</c> names this one, its dependents: asked as a
///     query and never loaded, and deleted with it, each as itself, after every rule said yes.
/// </summary>
public sealed class DependentsTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose()
    {
        BookEntry.Deleting.Clear();
        BookEntry.Asked.Clear();
        BookEntry.RefuseAfter = null;
        _sqlite.Dispose();
    }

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
    public async Task On_a_context_of_the_callers_the_dependents_are_staged_and_go_in_its_save()
    {
        await using var database = await StartDatabaseAsync();
        var file = await FileAsync(database, 2, filed: 0);

        await StatementFile.Delete(file.Id, db: database.Context, cancellationToken: Token);
        var staged = database.Context.ChangeTracker.Entries<StatementLine>().Count(e => e.State == EntityState.Deleted);
        await database.Context.SaveChangesAsync(Token);

        Assert.Equal(2, staged);
        Assert.Equal(0, await database.Context.Set<StatementLine>().CountAsync(Token));
    }

    [Fact]
    public async Task A_set_delete_of_a_parent_with_dependents_is_refused_and_names_the_delete_that_asks()
    {
        await using var database = await StartDatabaseAsync();
        var ledger = EntryBook.Open();
        database.Context.AddRange(ledger, BookEntry.In(ledger));
        await database.Context.SaveChangesAsync(Token);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => EntryBook.DeleteWhere(l => l.Id != Guid.Empty, Token));

        Assert.Contains("holds its BookEntry rows as dependents (Entries)", refused.Message, StringComparison.Ordinal);
        Assert.Contains("EntryBook.Delete(id)", refused.Message, StringComparison.Ordinal);
        Assert.Equal(1, await database.Context.Set<BookEntry>().CountAsync(Token));
    }

    [Fact]
    public async Task Dependents_go_500_to_a_transaction_and_a_delete_interrupted_between_them_continues_when_run_again()
    {
        await using var database = await StartDatabaseAsync();
        var ledger = EntryBook.Open();
        database.Context.Add(ledger);
        database.Context.AddRange(Enumerable.Range(0, 501).Select(_ => BookEntry.In(ledger)));
        await database.Context.SaveChangesAsync(Token);
        database.Context.ChangeTracker.Clear();

        // The read pass is a dry run; the first batch's 500 go, the second batch's one is refused.
        BookEntry.RefuseAfter = 500;
        var interrupted = await Assert.ThrowsAsync<RaskValidationException>(() => EntryBook.Delete(ledger.Id, cancellationToken: Token));
        var left = await database.Context.Set<BookEntry>().CountAsync(Token);
        BookEntry.RefuseAfter = null;
        await EntryBook.Delete(ledger.Id, cancellationToken: Token);

        Assert.Equal(BookEntry.Interrupted, Assert.Single(interrupted.Failures).Message);
        Assert.True(left == 1, $"{left} left; asked {BookEntry.Asked.Count(static d => d)} times tried, {BookEntry.Asked.Count(static d => !d)} times deleting");
        Assert.Equal(0, await database.Context.Set<BookEntry>().CountAsync(Token));
        Assert.Equal(0, await database.Context.Set<EntryBook>().CountAsync(Token));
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

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Token);
}
