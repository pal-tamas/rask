using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// An aggregate shaped the way the guide shows one — no constructor, no factory, private setters, a column its
// Configure limits, a value object, an optional note, a counter the application owns — so these drive the Create and Update
// the source generator really emitted for it in this compilation, not the hook underneath them.
public sealed partial class Invoice : Aggregate<Guid>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    public string Title { get; private set; } = "";

    public decimal Balance { get; private set; }

    public InvoiceTotal Total { get; private set; } = new(0m, "EUR");

    public int Views { get; private set; }

    public string? Note { get; private set; }

    public static Task<Invoice> Create(CreateRequest r) => Create<Invoice>(r);
    public void Update(UpdateRequest r) => base.Update(r);

    public void Viewed() => Views++;

    public new void Delete() => base.Delete();

    public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Invoice> builder) =>
        builder.Property(i => i.Title).HasMaxLength(40);
}

public sealed record InvoiceTotal(decimal Amount, string Currency);

public sealed class GeneratedInputModelTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 4, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly InMemorySqlite _sqlite = new();
    private readonly ManualClock _clock = new(Start);

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), _clock);

    private static Task<Invoice> CreateMarch(string? note = null) =>
        Invoice.Create(title: "March", balance: 120.5m, total: new InvoiceTotal(99m, "HUF"), views: 0, note: note, cancellationToken: Ct);

    // ---- create -------------------------------------------------------------------------------------

    [Fact]
    public async Task Create_builds_the_entity_through_its_private_members_and_generates_the_key()
    {
        await using var database = await StartDatabaseAsync();

        var created = await CreateMarch();

        Assert.NotEqual(Guid.Empty, created.Id);
        var stored = await database.Load<Invoice>(created.Id, Ct);
        Assert.NotNull(stored);
        Assert.Equal("March", stored.Title);
        Assert.Equal(120.5m, stored.Balance);
        Assert.Equal(new InvoiceTotal(99m, "HUF"), stored.Total);
        Assert.Equal(Start.UtcDateTime, stored.CreatedAt.Utc.UtcDateTime);
        Assert.Equal(0, stored.Views);
    }

    [Fact]
    public async Task Create_without_an_id_assigns_a_distinct_version_7_key_to_every_insert()
    {
        await using var database = await StartDatabaseAsync();

        var first = await CreateMarch();
        var second = await CreateMarch();

        Assert.NotEqual(Guid.Empty, second.Id);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(7, first.Id.Version);
        Assert.Equal(7, second.Id.Version);
    }

    [Fact]
    public async Task A_column_the_entity_limits_is_checked_by_the_create_under_the_parameters_field()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Invoice.Create(
            title: new string('x', 41), balance: 1m, total: new InvoiceTotal(1m, "EUR"), views: 0, cancellationToken: Ct));

        Assert.Equal(["Title"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(0, await Invoice.Count(Ct));
    }

    [Fact]
    public async Task A_new_aggregate_saved_is_inserted_as_it_was_made()
    {
        await using var database = await StartDatabaseAsync();
        var draft = await GeneratedDrafts.Unsaved(() => Invoice.Create(title: "Built", balance: 1m, total: new InvoiceTotal(1m, "EUR"), views: 0));

        await draft.Save(cancellationToken: Ct);

        Assert.Equal("Built", (await database.Load<Invoice>(draft.Id, Ct))!.Title);
        Assert.Equal(Start.UtcDateTime, draft.CreatedAt.Utc.UtcDateTime);
    }

    // ---- update -------------------------------------------------------------------------------------

    [Fact]
    public async Task Update_writes_the_edit_and_bumps_the_version()
    {
        await using var database = await StartDatabaseAsync();
        var created = await CreateMarch();

        await Invoice.Update(
            created.Id, created.Version, title: "April", balance: 120.5m, total: new InvoiceTotal(150m, "HUF"), views: 0, cancellationToken: Ct);

        var stored = await database.Load<Invoice>(created.Id, Ct);
        Assert.Equal("April", stored!.Title);
        Assert.Equal(new InvoiceTotal(150m, "HUF"), stored.Total);
        Assert.Equal(2, stored.Version.Value);
    }

    [Fact]
    public async Task A_null_clears_a_nullable_property()
    {
        await using var database = await StartDatabaseAsync();
        var created = await CreateMarch(note: "net 30");

        await Invoice.Update(
            created.Id, created.Version, title: "March", balance: 120.5m, total: new InvoiceTotal(99m, "HUF"), views: 0, note: null, cancellationToken: Ct);

        var stored = (await database.Load<Invoice>(created.Id, Ct))!;
        Assert.Null(stored.Note);
        Assert.Equal(120.5m, stored.Balance);
    }

    [Fact]
    public async Task Update_with_a_stale_version_throws_and_leaves_the_row_alone()
    {
        await using var database = await StartDatabaseAsync();
        var created = await CreateMarch();
        await Invoice.Update(created.Id, new RowVersion(1), title: "First", balance: 120.5m, total: new InvoiceTotal(99m, "HUF"), views: 0, cancellationToken: Ct);

        var stale = Invoice.Update(created.Id, new RowVersion(1), title: "Second", balance: 120.5m, total: new InvoiceTotal(99m, "HUF"), views: 0, cancellationToken: Ct);

        await Assert.ThrowsAsync<Stale>(() => stale);
        Assert.Equal("First", (await database.Load<Invoice>(created.Id, Ct))!.Title);
    }

    [Fact]
    public async Task Update_without_a_form_applies_the_change_and_checks_a_version_only_when_given_one()
    {
        await using var database = await StartDatabaseAsync();
        var created = await CreateMarch();

        var updated = await Invoice.Update(created.Id, invoice => invoice.Viewed(), cancellationToken: Ct);        // version 0 -> 1
        Assert.Equal(1, updated.Views);
        Assert.Equal(2, updated.Version.Value);

        await Assert.ThrowsAsync<Stale>(() =>
            Invoice.Update(created.Id, invoice => invoice.Viewed(), version: new RowVersion(1), cancellationToken: Ct));
        Assert.Equal(1, (await database.Load<Invoice>(created.Id, Ct))!.Views);
    }

    [Fact]
    public async Task Update_for_a_missing_row_is_refused_by_the_entry_and_KeyNotFound_by_the_lambda()
    {
        await using var database = await StartDatabaseAsync();

        await Assert.ThrowsAnyAsync<NotFound>(() => Invoice.Update(
            Guid.NewGuid(), new RowVersion(1), title: "March", balance: 1m, total: new InvoiceTotal(1m, "EUR"), views: 0, cancellationToken: Ct));
        await Assert.ThrowsAnyAsync<NotFound>(() => Invoice.Update(Guid.NewGuid(), i => i.Viewed(), cancellationToken: Ct));
    }

    // ---- delete -------------------------------------------------------------------------------------

    [Fact]
    public async Task Delete_checks_the_version_when_given_one_and_deletes_by_id_when_not()
    {
        await using var database = await StartDatabaseAsync();
        var created = await CreateMarch();
        // A real edit: an update that changes nothing writes nothing, and would leave the version at 0.
        await Invoice.Update(created.Id, invoice => invoice.Viewed(), cancellationToken: Ct);         // version 0 -> 1

        await Assert.ThrowsAsync<Stale>(() => Invoice.Delete(created.Id, version: new RowVersion(1), cancellationToken: Ct));
        Assert.NotNull(await database.Load<Invoice>(created.Id, Ct));

        await Invoice.Delete(created.Id, cancellationToken: Ct);
        Assert.Null(await database.Load<Invoice>(created.Id, Ct));
    }

    // ---- named sets ---------------------------------------------------------------------------------

    [Fact]
    public async Task An_entity_is_reachable_by_name_on_the_context()
    {
        await using var database = await StartDatabaseAsync();
        var created = await CreateMarch();

        // db.Invoices is an extension member on DbContext itself — so a context Rask never declared has it,
        // and it is the very set Set<T>() returns rather than a second one built beside it.
        var db = database.Context;
        Assert.Same(db.Set<Invoice>(), db.Invoices);
        Assert.Equal(created.Id, (await db.Invoices.SingleAsync(cancellationToken: Ct)).Id);
    }

    // ---- a caller's context -------------------------------------------------------------------------

    [Fact]
    public async Task A_write_given_a_context_stages_and_leaves_the_save_to_the_caller()
    {
        await using var database = await StartDatabaseAsync();
        var db = database.Context;
        var created = await GeneratedDrafts.Unsaved(() => Invoice.Create(title: "March", balance: 1m, total: new InvoiceTotal(1m, "EUR"), views: 0));
        db.Add(created);
        await db.SaveChangesAsync(Ct);

        // A row that context already tracks is the one updated, not a second copy — and it is staged, not saved.
        var updated = await Invoice.Update(created.Id, invoice => invoice.Viewed(), db: db, cancellationToken: Ct);
        Assert.Same(created, updated);
        Assert.Equal(0, (await database.Load<Invoice>(created.Id, Ct))!.Views);

        await db.SaveChangesAsync(Ct);
        Assert.Equal(1, (await database.Load<Invoice>(created.Id, Ct))!.Views);

        // And the delete is no different: staged in the tracker, written on save.
        await Invoice.Delete(created.Id, db: db, cancellationToken: Ct);
        Assert.NotNull(await database.Load<Invoice>(created.Id, Ct));

        await db.SaveChangesAsync(Ct);
        Assert.Null(await database.Load<Invoice>(created.Id, Ct));
    }

    [Fact]
    public async Task Two_writes_staged_on_one_context_commit_under_one_save()
    {
        await using var database = await StartDatabaseAsync();
        var db = database.Context;
        var kept = await CreateMarch();

        // Two aggregates changed together, with no BeginTransactionAsync anywhere: one SaveChangesAsync
        // already IS one transaction, which is the whole point of `db:` not saving on its own.
        var placed = await GeneratedDrafts.Unsaved(() => Invoice.Create(title: "Placed", balance: 1m, total: new InvoiceTotal(1m, "EUR"), views: 0));
        db.Add(placed);
        await Invoice.Update(kept.Id, invoice => invoice.Viewed(), db: db, cancellationToken: Ct);

        Assert.Null(await database.Load<Invoice>(placed.Id, Ct));
        Assert.Equal(0, (await database.Load<Invoice>(kept.Id, Ct))!.Views);

        await db.SaveChangesAsync(Ct);

        Assert.NotNull(await database.Load<Invoice>(placed.Id, Ct));
        Assert.Equal(1, (await database.Load<Invoice>(kept.Id, Ct))!.Views);
    }

    [Fact]
    public async Task A_save_that_fails_takes_every_write_staged_beside_it_with_it()
    {
        await using var database = await StartDatabaseAsync();
        var db = database.Context;
        var taken = await CreateMarch();
        var kept = await CreateMarch();

        // An insert the database will refuse — that key is already a row — staged beside an update that
        // would have succeeded on its own.
        db.Add((await database.Load<Invoice>(taken.Id, Ct))!);
        await Invoice.Update(kept.Id, invoice => invoice.Viewed(), db: db, cancellationToken: Ct);

        await Assert.ThrowsAnyAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));

        // Neither landed: the update was staged on the same unit of work as the refused insert.
        db.ChangeTracker.Clear();
        Assert.Equal(0, (await database.Load<Invoice>(kept.Id, Ct))!.Views);
    }
}
