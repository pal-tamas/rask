using System.Data.Common;
using System.Globalization;
using System.Text;
using Microsoft.Data.SqlClient;

namespace Rask.SqlServer;

/// <summary>
/// Builds and applies the per-session <c>SET</c> script described by a <see cref="SqlServerOptions"/>.
/// </summary>
/// <remarks>
/// <para>
/// Unlike PostgreSQL, SQL Server takes no session settings in the connection string, so these must be sent after
/// the connection opens — and on <b>every</b> open, because SqlClient resets a pooled connection's state
/// (<c>sp_reset_connection</c>) when it is handed out again. That costs one round trip per open; the script is a
/// single batch so it is never more than one.
/// </para>
/// <para>
/// The interceptor that sends it only runs on an open EF performs. Rask's own code opens through EF; code that
/// opens the <c>DbConnection</c> directly should do the same (<c>context.Database.OpenConnectionAsync()</c>).
/// </para>
/// </remarks>
internal static class SqlServerSessionSettings
{
    /// <summary>
    /// Renders the <c>SET</c> statements for <paramref name="options"/>, or an empty string when there is nothing
    /// to set.
    /// </summary>
    /// <remarks>
    /// <c>LOCK_TIMEOUT</c> takes integer milliseconds, formatted invariantly so the script is identical under every
    /// culture, and every value in it is a literal this code produced — <c>SET</c> takes no parameters.
    /// <para>
    /// A script that sends anything also puts the session back to <c>READ COMMITTED</c>, in the same batch: a
    /// transaction begun at another level by whoever used the pooled connection before — a hand-written
    /// <c>BeginTransaction(IsolationLevel.Serializable)</c> — leaves that level on the session, and
    /// <c>sp_reset_connection</c> does not clear it. With every setting turned off nothing is sent, as before.
    /// </para>
    /// </remarks>
    internal static string BuildScript(SqlServerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var script = new StringBuilder("SET TRANSACTION ISOLATION LEVEL READ COMMITTED;");
        var reset = script.Length;

        if (options.AbortOnError)
        {
            script.Append("SET XACT_ABORT ON;");
        }

        if (options.LockTimeout > TimeSpan.Zero)
        {
            script.Append(CultureInfo.InvariantCulture, $"SET LOCK_TIMEOUT {Milliseconds(options.LockTimeout)};");
        }

        // Nothing configured, nothing sent: the reset rides on a round trip the settings already make, never adds one.
        return script.Length == reset ? "" : script.ToString();
    }

    /// <summary>The millisecond count SQL Server is sent for a positive <paramref name="value"/>.</summary>
    /// <remarks>
    /// Rounded UP: <c>SET LOCK_TIMEOUT 0</c> means "do not wait at all", so a sub-millisecond timeout must become
    /// 1, not a statement that fails the instant it meets any lock.
    /// </remarks>
    internal static long Milliseconds(TimeSpan value) => (long)Math.Ceiling(value.TotalMilliseconds);

    /// <summary>The whole-second command timeout SqlClient is sent for a positive <paramref name="value"/>.</summary>
    /// <remarks>Rounded UP: SqlClient reads <c>0</c> as "wait forever".</remarks>
    internal static long Seconds(TimeSpan value) => (long)Math.Ceiling(value.TotalSeconds);

    /// <summary>Applies <paramref name="options"/> to an open connection.</summary>
    internal static void Apply(SqlConnection connection, SqlServerOptions options)
    {
        var script = BuildScript(options);
        if (script.Length == 0)
        {
            return;
        }

        using var command = connection.CreateCommand();
        command.CommandText = script;
        command.ExecuteNonQuery();
    }

    /// <summary>Applies <paramref name="options"/> to an open connection.</summary>
    internal static Task ApplyAsync(SqlConnection connection, SqlServerOptions options, CancellationToken cancellationToken)
    {
        var script = BuildScript(options);
        return script.Length == 0 ? Task.CompletedTask : SendAsync(connection, script, cancellationToken);
    }

    /// <summary>Sends <paramref name="script"/>; a caller who no longer waits for it gets a cancellation.</summary>
    /// <remarks>
    /// SqlClient says a cancelled command as a <c>SqlException</c> ("Operation cancelled by user."), which EF Core, opening
    /// the connection, logs as an error of it and every caller takes for a fault: a reader who closed a page mid-read.
    /// </remarks>
    internal static async Task SendAsync(DbConnection connection, string script, CancellationToken cancellationToken)
    {
        var command = connection.CreateCommand();
        await using var _ = command.ConfigureAwait(false);
        command.CommandText = script;
        try
        {
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbException cancelled) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancelled.Message, cancelled, cancellationToken);
        }
    }
}
