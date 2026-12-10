using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Hosting;
using Rask.Data;

namespace Rask.Site.DataDemo;

/// <summary>
///     Builds the schema and seeds it on the first visit. Registered after <c>AddRaskBrowserSqlite</c>, so a
///     returning visitor's database has been restored from IndexedDB before this looks at it.
/// </summary>
public sealed class NotesDatabase(IDbContextFactory<NotesDb> contexts, NotesReady ready) : IHostedService
{
    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
            await using var dbScope = db.ConfigureAwait(false);

            // The schema the way a migration builds it — the model differ, then the migrations SQL generator — because
            // that is the path that creates the full-text index; EnsureCreated builds the table only.
            var model = db.GetService<IDesignTimeModel>().Model;
            var items = model.FindEntityType(typeof(NoteItem))!.GetTableName()!;
            var operations = db.GetService<IMigrationsModelDiffer>().GetDifferences(null, model.GetRelationalModel());

            // A database restored from IndexedDB already has it all — or, kept from before the checklist, all but its table, or
            // from before its order was kept, all but the items' Position; from before the order, all but its tables.
            if (!await HasTable(db, "Note", cancellationToken).ConfigureAwait(false))
            {
                await Run(db, model, operations, cancellationToken).ConfigureAwait(false);
                foreach (var (title, body) in Seed)
                {
                    await Note.Create(NoteTitle.Create(title), body, cancellationToken: cancellationToken).ConfigureAwait(false);
                }

                await SeedOrder(cancellationToken).ConfigureAwait(false);
                ready.Set();
                return;
            }

            if (!await HasTable(db, items, cancellationToken).ConfigureAwait(false))
            {
                var checklist = operations
                    .Where(o => o is CreateTableOperation { Name: var table } && string.Equals(table, items, StringComparison.Ordinal) ||
                                o is CreateIndexOperation { Table: var indexed } && string.Equals(indexed, items, StringComparison.Ordinal))
                    .ToList();
                await Run(db, model, checklist, cancellationToken).ConfigureAwait(false);
            }
            else if (!await HasColumn(db, items, Columns.Position, cancellationToken).ConfigureAwait(false))
            {
                // Kept from before the checklist kept its order: the items' places, each item where it is until saved again.
                AddColumnOperation position = new()
                {
                    Table = items,
                    Name = Columns.Position,
                    ClrType = typeof(int),
                    ColumnType = "INTEGER",
                    IsNullable = false,
                    DefaultValue = 0,
                };
                await Run(db, model, [position], cancellationToken).ConfigureAwait(false);
            }

            await AddOrders(db, model, operations, cancellationToken).ConfigureAwait(false);

            ready.Set();
        }
        catch (Exception error)
        {
            ready.Fail(error);
        }
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    // Kept from before the order: its two tables, and the order the demo edits.
    private static async Task AddOrders(
        NotesDb db, IModel model, IReadOnlyList<MigrationOperation> operations, CancellationToken cancellationToken)
    {
        string[] orders = [model.FindEntityType(typeof(Order))!.GetTableName()!, model.FindEntityType(typeof(OrderLine))!.GetTableName()!];
        if (await HasTable(db, orders[0], cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        var order = operations
            .Where(o => o is CreateTableOperation { Name: var table } && orders.Contains(table, StringComparer.Ordinal) ||
                        o is CreateIndexOperation { Table: var indexed } && orders.Contains(indexed, StringComparer.Ordinal))
            .ToList();
        await Run(db, model, order, cancellationToken).ConfigureAwait(false);
        await SeedOrder(cancellationToken).ConfigureAwait(false);
    }

    // The order the demo edits: made in memory, given two lines through its own verbs, and inserted in one save.
    private static async Task SeedOrder(CancellationToken cancellationToken)
    {
        var order = Order.New("Ada Lovelace");
        order.AddLine("Tea", 2);
        order.AddLine("Scones", 6);
        await order.Save(cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    private static async Task<bool> HasTable(NotesDb db, string table, CancellationToken cancellationToken) =>
        await db.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM sqlite_master WHERE type = 'table' AND name = {table}")
            .SingleAsync(cancellationToken)
            .ConfigureAwait(false) > 0;

    private static async Task<bool> HasColumn(NotesDb db, string table, string column, CancellationToken cancellationToken) =>
        await db.Database
            .SqlQuery<int>($"SELECT COUNT(*) AS Value FROM pragma_table_info({table}) WHERE name = {column}")
            .SingleAsync(cancellationToken)
            .ConfigureAwait(false) > 0;

    private static async Task Run(
        NotesDb db, IModel model, IReadOnlyList<MigrationOperation> operations, CancellationToken cancellationToken)
    {
        foreach (var command in db.GetService<IMigrationsSqlGenerator>().Generate(operations, model))
        {
            await db.Database.ExecuteSqlRawAsync(command.CommandText, cancellationToken).ConfigureAwait(false);
        }
    }

    private static readonly (string Title, string Body)[] Seed =
    [
        ("Welcome to Rask", "Every note here lives in a SQLite database inside this browser tab, written through EF Core."),
        ("Offline first", "Close the tab and come back: the database is kept in IndexedDB and restored before the page reads it."),
        ("Full-text search", "Type a word above. Matches are ranked best first, and the matched words are highlighted."),
    ];
}
