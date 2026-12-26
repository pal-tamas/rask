using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace Rask.Data;

/// <summary>
///     One of the app's own rows the work in flight is for — its tenant or its user — and the cache it is read from,
///     kept per database and keyed there by the <see cref="Guid" /> the framework carries that key in.
/// </summary>
/// <remarks>
///     <para>
///         Filled as work starts (<see cref="Prime" />), so the synchronous read <c>Tenant.Current</c> is a
///         dictionary lookup. A miss — a key nothing primed, a row a save has just dropped — is answered by ONE
///         synchronous query on the spot (<see cref="Read" />), counted, and kept.
///     </para>
///     <para>
///         The floor every answer stands on: a row is only ever looked up by the key in flight NOW, so a nested
///         <c>Tenant.Use</c> never sees the outer tenant's row; a key with no row throws rather than reading as
///         nobody, and nothing is cached for it; a row whose own key is not the one asked for throws and is not
///         kept. A save of the aggregate drops everything held (<see cref="Forget" />), and an entry lives
///         <see cref="Lifetime" /> at most, for the saves another node made.
///     </para>
///     <para>
///         A key names a row in ONE database, so the rows are held per database (<see cref="ReadDb.IdentityFor" />):
///         two apps in one process — two tests side by side, each on its own <c>TestDatabase</c>, both with a tenant
///         2 — never read each other's row. The databases are held weakly, so one let go of takes its rows with it.
///     </para>
///     <para>
///         So is what a save drops: each database's rows carry a generation of their own, and a save moves only the
///         saving work's — one app's save of its tenant leaves the rows every other app in the process holds.
///     </para>
/// </remarks>
internal abstract class CurrentRow(CurrentRowKind kind, Type aggregate)
{
    /// <summary>How long a row is trusted for: the bound on a save another process made going unseen.</summary>
    internal static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    // Past this many entries, an insert first drops the ones whose time is up: a process that has served many users
    // keeps the ones it is serving, not every one it ever saw.
    private const int SweepAbove = 4096;

    private readonly ConditionalWeakTable<object, Rows> _held = new();

    /// <summary>Which row this is.</summary>
    internal CurrentRowKind Kind => kind;

    /// <summary>The aggregate whose save drops what is held.</summary>
    internal Type Aggregate => aggregate;

    /// <summary>Whether the aggregate is keyed by a number, carried inside the <see cref="Guid" /> (<see cref="TenantNumber" />).</summary>
    internal virtual bool IsNumbered => false;

    /// <summary>The row keyed <paramref name="key" />: held, or read by a synchronous query and kept.</summary>
    /// <exception cref="MissingTenantException">The tenant has no row: it was deleted, or never existed.</exception>
    /// <exception cref="InvalidOperationException">
    ///     The user has no row, or the row the query found is keyed by another key than the one asked for.
    /// </exception>
    internal object Read(Guid key)
    {
        var rows = RowsOf(ReadDb.IdentityFor(null));
        if (rows.TryHeld(key, out var held))
        {
            return held;
        }

        var generation = rows.Generation;
        CurrentRows.CountQuery(kind);

        return Keep(rows, key, Load(key), generation)
               ?? throw Missing(key);
    }

    /// <summary>The row keyed <paramref name="key" />: held, or read by a synchronous query and kept; null when there is none.</summary>
    internal object? Find(Guid key)
    {
        var database = ReadDb.IdentityFor(null);
        if (TryHeld(database, key, out var held))
        {
            return held;
        }

        if (!Names(key))
        {
            return null;
        }

        var generation = Volatile.Read(ref _generation);
        CurrentRows.CountQuery(kind);
        return Keep(database, key, Load(key), generation);
    }

    /// <summary>The row keyed <paramref name="key" />: held, or read now and kept; null when there is none.</summary>
    internal async ValueTask<object?> FindAsync(Guid key, CancellationToken cancellationToken)
    {
        var database = ReadDb.IdentityFor(null);
        if (TryHeld(database, key, out var held))
        {
            return held;
        }

        if (!Names(key))
        {
            return null;
        }

        var generation = Volatile.Read(ref _generation);
        return Keep(database, key, await LoadAsync(key, cancellationToken).ConfigureAwait(false), generation);
    }

    /// <summary>
    ///     Whether a row keyed <paramref name="key" /> is held, and still trusted, for the database the work of
    ///     <paramref name="scope" /> reads — or the ambient work's, when null.
    /// </summary>
    internal bool Holds(IServiceProvider? scope, Guid key) =>
        _held.TryGetValue(ReadDb.IdentityFor(scope), out var rows) && rows.TryHeld(key, out _);

    /// <summary>Reads the row keyed <paramref name="key" /> ahead of the work that may ask for it, and keeps it.</summary>
    /// <remarks>
    ///     Says nothing of a key with no row: the read that asks for it is the one that is told. A failure is the
    ///     caller's to decide about.
    /// </remarks>
    internal async ValueTask Prime(Guid key, CancellationToken cancellationToken) =>
        _ = await Exists(key, cancellationToken).ConfigureAwait(false);

    /// <summary>
    ///     Whether a row keyed <paramref name="key" /> exists: held, or read now and kept. False for a key that cannot be
    ///     one of this aggregate's — a <see cref="Guid" /> carrying no number, for a numbered aggregate.
    /// </summary>
    /// <remarks>A failure to read is the caller's to decide about, as <see cref="Prime" />'s is.</remarks>
    internal async ValueTask<bool> Exists(Guid key, CancellationToken cancellationToken)
    {
        var rows = RowsOf(ReadDb.IdentityFor(null));
        if (rows.TryHeld(key, out _))
        {
            return true;
        }

        if (!Names(key))
        {
            return false;
        }

        var generation = rows.Generation;
        var loaded = await LoadAsync(key, cancellationToken).ConfigureAwait(false);
        if (loaded is null || !Owns(loaded, key))
        {
            return false;
        }

        rows.Store(key, loaded, generation);
        return true;
    }

    /// <summary>
    ///     Whether <paramref name="row" />, one this row read, is archived: its <c>ArchivedAt</c> is set. False for a row
    ///     that has none.
    /// </summary>
    internal virtual bool IsArchived(object row) => false;

    /// <summary>
    ///     The key of every row the aggregate has — every tenant, for the tenant's aggregate — as the <see cref="Guid" /> the
    ///     framework carries, read now through the read face (an archived row is one too).
    /// </summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="NotSupportedException">This row cannot list its keys.</exception>
    internal virtual Task<IReadOnlyList<Guid>> Keys(CancellationToken cancellationToken) =>
        throw new NotSupportedException($"The {Name} rows cannot be listed here.");

    /// <summary>
    ///     Drops the rows held for <paramref name="database" />: one of them was just saved by work reading it. Null —
    ///     a save no app's work can be told from — drops every database's.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The generation moves first, so a read that started before the save and lands after it is not kept
    ///         either: it may hold the row as it was — and an entry is trusted only under the generation it was kept
    ///         in, so one a racing read stored after the clear is not served.
    ///     </para>
    ///     <para>
    ///         The database is the saving work's read identity (<see cref="ReadDb.SavedIdentity" />): an app's write
    ///         and read contexts come from its one container, so its save drops what its reads keep — and another
    ///         app's rows, in another database, stay.
    ///     </para>
    /// </remarks>
    internal void Forget(object? database)
    {
        if (database is null)
        {
            foreach (var (_, rows) in _held)
            {
                rows.Forget();
            }

            return;
        }

        if (_held.TryGetValue(database, out var held))
        {
            held.Forget();
        }
    }

    /// <summary>The row keyed <paramref name="key" />, read now by a synchronous query, or null when there is none.</summary>
    protected abstract object? Load(Guid key);

    /// <summary>The row keyed <paramref name="key" />, or null when there is none.</summary>
    protected abstract Task<object?> LoadAsync(Guid key, CancellationToken cancellationToken);

    /// <summary>Whether <paramref name="row" />'s own key is <paramref name="key" />.</summary>
    protected abstract bool Owns(object row, Guid key);

    /// <summary>Whether <paramref name="key" /> can name a row of this aggregate at all, read as the key it is keyed by.</summary>
    protected virtual bool Names(Guid key) => true;

    private Rows RowsOf(object database) => _held.GetValue(database, static _ => new Rows());

    private object? Keep(Rows rows, Guid key, object? loaded, long generation)
    {
        if (loaded is null)
        {
            return null;
        }

        if (!Owns(loaded, key))
        {
            throw new InvalidOperationException(
                $"The {Name} row read for {key} carries another key, so it is not this work's {Name} and is not " +
                "kept. The key column and the key the work is for disagree — a value converter on the key, or a " +
                "text key in another form than the Guid it carries.");
        }

        rows.Store(key, loaded, generation);
        return loaded;
    }

    private string Name => kind is CurrentRowKind.Tenant ? "tenant" : "user";

    private Exception Missing(Guid key) =>
        kind is CurrentRowKind.Tenant
            ? new MissingTenantException(
                $"The work in flight belongs to the tenant {key}, and its {aggregate.Name} row is gone — deleted, " +
                $"or never written — so there is no {aggregate.Name}.Current to read. A tenant whose row is deleted has no data " +
                "to work in: end its users' sign-ins, or stop resolving it.")
            : new InvalidOperationException(
                $"The work in flight is for the user {key}, and their {aggregate.Name} row is gone — deleted, or " +
                $"never written — so there is no {aggregate.Name}.Current to read. A deleted user's sign-in should end " +
                "with them.");

    private sealed record Held(object Row, long Until, long Generation);

    // One database's rows, and the generation its saves move.
    private sealed class Rows
    {
        private readonly ConcurrentDictionary<Guid, Held> _entries = new();
        private long _generation;

        internal long Generation => Volatile.Read(ref _generation);

        internal bool TryHeld(Guid key, out object row)
        {
            if (_entries.TryGetValue(key, out var held) &&
                held.Generation == Generation &&
                Environment.TickCount64 < held.Until)
            {
                row = held.Row;
                return true;
            }

            row = null!;
            return false;
        }

        internal void Store(Guid key, object row, long generation)
        {
            // Read inside a Db.Transaction, the row may be one that transaction wrote and has not committed — or will
            // roll back. It answers this work, and is not kept for anybody else's.
            if (AmbientTransaction.Current is not null || generation != Generation)
            {
                return;
            }

            if (_entries.Count > SweepAbove)
            {
                var now = Environment.TickCount64;
                foreach (var entry in _entries)
                {
                    if (entry.Value.Until <= now)
                    {
                        _entries.TryRemove(entry);
                    }
                }
            }

            _entries[key] = new Held(row, Environment.TickCount64 + (long)Lifetime.TotalMilliseconds, generation);
        }

        internal void Forget()
        {
            Interlocked.Increment(ref _generation);
            _entries.Clear();
        }
    }
}
