using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     Whether a database has its schema yet (any table at all), for the work that reads it from the moment the host
///     starts: the job queue, the mail queue and the outbox poll it, and the first-run check reads it.
/// </summary>
/// <remarks>
///     <para>
///         A host can start before its tables exist: an E2E host answers its health check and the test makes the schema
///         after that, and an app with <c>MigrateOnStart</c> off migrates in a release step. Every poll before then read
///         a table that was not there, and the database and the battery each reported it as an error, every poll, until
///         the schema came (E2E hosts, 2026-12-22: <c>no such table: outbox_messages</c>). Nobody had done anything
///         wrong. A database with no table has no row to work on, so there is nothing to read until it has one.
///     </para>
///     <para>
///         Asked once a poll until the answer is yes, and never again after that. A table missing from a database that
///         has others is a migration not applied, and the poll still reports it. A database that cannot be reached is
///         no "not yet": the check throws, and the poll reports that as it always did.
///     </para>
/// </remarks>
internal sealed class StoreSchema
{
    private volatile bool _made;
    private int _waited;

    /// <summary>
    ///     Whether the database <paramref name="contexts" /> open has its schema. <paramref name="waiting" /> runs the
    ///     first time the answer is no, so the caller says once that it waits.
    /// </summary>
    internal async ValueTask<bool> Made<TContext>(
        IDbContextFactory<TContext> contexts, Action waiting, CancellationToken cancellationToken)
        where TContext : DbContext
    {
        if (_made)
        {
            return true;
        }

        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            _made = await IsMade(db, cancellationToken).ConfigureAwait(false);
        }

        if (!_made && Interlocked.Exchange(ref _waited, 1) == 0)
        {
            waiting();
        }

        return _made;
    }

    /// <summary>
    ///     Whether <paramref name="db" />'s database exists and has a table. A store that is not relational has no
    ///     schema to wait for.
    /// </summary>
    internal static async Task<bool> IsMade(DbContext db, CancellationToken cancellationToken)
    {
        if (!db.Database.IsRelational())
        {
            return true;
        }

        // Exists first: asked of a database that is not there, HasTables fails on a server, and opening a SQLite file
        // that is not there makes it.
        var creator = db.GetService<IRelationalDatabaseCreator>();
        return await creator.ExistsAsync(cancellationToken).ConfigureAwait(false)
               && await creator.HasTablesAsync(cancellationToken).ConfigureAwait(false);
    }
}
