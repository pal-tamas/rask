using System.Collections.Concurrent;
using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Rask.Data.Tests;

/// <summary>The SQL every context sends, kept to read which tables it deleted from and counted in.</summary>
public sealed partial class CommandLog : DbCommandInterceptor
{
    private readonly ConcurrentQueue<string> _sent = new();

    /// <summary>The table of each <c>DELETE</c> statement sent, in order — several statements of one command each count.</summary>
    public IReadOnlyList<string> Deletes => [.. _sent.SelectMany(static sql => DeleteFrom().Matches(sql)).Select(static m => m.Groups[1].Value)];

    /// <summary>The table of each <c>SELECT COUNT(*)</c> sent, in order.</summary>
    public IReadOnlyList<string> Counts => [.. _sent.SelectMany(static sql => CountFrom().Matches(sql)).Select(static m => m.Groups[1].Value)];

    /// <summary>Forgets what was sent so far.</summary>
    public void Clear() => _sent.Clear();

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        _sent.Enqueue(command.CommandText);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        _sent.Enqueue(command.CommandText);
        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        _sent.Enqueue(command.CommandText);
        return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
    }

    [GeneratedRegex("""DELETE\s+FROM\s+["\[`]?(\w+)""", RegexOptions.IgnoreCase)]
    private static partial Regex DeleteFrom();

    [GeneratedRegex("""COUNT\(\*\)\s+FROM\s+["\[`]?(\w+)""", RegexOptions.IgnoreCase)]
    private static partial Regex CountFrom();
}
