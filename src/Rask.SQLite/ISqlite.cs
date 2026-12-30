using Microsoft.Data.Sqlite;

namespace Rask.SQLite;

/// <summary>
///     Connections to the app's SQLite file for code that does not use EF Core: every one has the production settings applied,
///     and a write waits for the lock without holding a thread.
/// </summary>
/// <remarks>
///     <para>
///         <c>services.AddRaskSqlite()</c> registers it. It opens the file named by <c>Rask:ConnectionStrings:App</c> and reads
///         <c>Rask:Sqlite</c> as <see href="https://rask.sh/docs/guides/sqlite/">UseRaskSqlite</see> does. <c>CreateOpenAsync</c>
///         hands over an open connection with the settings applied, and so does <c>Create</c> once you open it.
///     </para>
///     <para>
///         <c>InImmediateTransaction</c> takes the write lock first, runs your work, commits when it returns and rolls back when
///         it throws. When another writer holds the lock it asks again every <c>Retry.PollInterval</c> up to
///         <c>Retry.Timeout</c>, and a thread is free meanwhile. Your work may run more than once, so keep a mail or a call
///         outside it. <c>SqlitePragmas.Optimize(connection)</c> refreshes the planner's statistics: call it before you close a
///         long-lived connection.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Opening a connection of your own with <c>new SqliteConnection(...)</c> beside the factory. It has the driver's
///         defaults: foreign keys off and no wait for a lock. Take every connection from <c>ISqlite</c>.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Rask.SQLite;
///
/// public sealed class NoteWriter(ISqlite sqlite)
/// {
///     public Task Add(string note) => sqlite.InImmediateTransaction(async (connection, ct) =>
///     {
///         await using var command = connection.CreateCommand();
///         command.CommandText = "INSERT INTO Notes (Text) VALUES ($text);";
///         command.Parameters.AddWithValue("$text", note);
///         await command.ExecuteNonQueryAsync(ct);
///     });
/// }
///     ]]></code>
/// </example>
/// <page address="sqlite-raw" title="SQLite without EF Core" group="Data" order="26" steps="none" members="ISqlite" search="SQLite with ADO.NET and a waiting write lock" description="Open SQLite from plain ADO.NET with the production settings on every connection, and write inside a transaction that waits for the lock without a thread." />
public interface ISqlite
{
    /// <summary>
    /// Creates a <b>closed</b> connection with the pragmas pre-wired to apply as soon as it opens (via
    /// its <see cref="System.Data.Common.DbConnection.StateChange"/> event, so pooled reopens re-apply
    /// the per-connection pragmas). Open it yourself with <c>Open()</c>/<c>OpenAsync()</c>.
    /// </summary>
    SqliteConnection Create();

    /// <summary>Asynchronously creates and opens a connection (pragmas applied) and returns it.</summary>
    Task<SqliteConnection> CreateOpenAsync(CancellationToken cancellationToken = default);

    /// <summary>
    ///     Opens a connection and runs <paramref name="work"/> in a transaction that took the write lock first. It commits when
    ///     <paramref name="work"/> returns, rolls back when it throws, and closes the connection either way.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         When another writer holds the lock the call asks again every <c>Retry.PollInterval</c> up to <c>Retry.Timeout</c> and
    ///         frees its thread meanwhile. Issue statements with <c>connection.CreateCommand()</c> inside <paramref name="work"/>.
    ///     </para>
    ///     <para>
    ///         <paramref name="work"/> runs at least once, not exactly once: SQLite can roll a transaction back when a commit meets a
    ///         busy file, and the whole transaction then starts again from its first statement, until the timeout, after which a
    ///         <c>SqliteException</c> is thrown. Build the commands from what <paramref name="work"/> is handed, keep a mail, a call
    ///         or a counter outside, and never issue <c>COMMIT</c>, <c>ROLLBACK</c> or <c>END</c> inside.
    ///     </para>
    /// </remarks>
    /// <param name="work">What to write, given the open connection.</param>
    /// <param name="cancellationToken">Cancels the wait for the lock.</param>
    Task<T> InImmediateTransaction<T>(
        Func<SqliteConnection, CancellationToken, Task<T>> work,
        CancellationToken cancellationToken = default);

    /// <summary>The result-less overload of <see cref="InImmediateTransaction{T}"/>.</summary>
    Task InImmediateTransaction(
        Func<SqliteConnection, CancellationToken, Task> work,
        CancellationToken cancellationToken = default);
}
