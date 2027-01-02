using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     Holds two saves at the moment each is about to write <paramref name="table" />, and lets both go once both are there: each has looked, and each
///     has found nothing in its way. What is left to say no is the database.
/// </summary>
internal sealed class SavesTogether(string table) : DbCommandInterceptor
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private readonly TaskCompletionSource _both = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _there;

    /// <summary>How many saves came to the table.</summary>
    internal int There => Volatile.Read(ref _there);

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await Meet(command, eventData, cancellationToken);
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await Meet(command, eventData, cancellationToken);
        return result;
    }

    private async Task Meet(DbCommand command, CommandEventData eventData, CancellationToken cancellationToken)
    {
        if (eventData.CommandSource != CommandSource.SaveChanges || !command.CommandText.Contains(table, StringComparison.Ordinal))
        {
            return;
        }

        if (Interlocked.Increment(ref _there) >= 2)
        {
            _both.TrySetResult();
        }

        await _both.Task.WaitAsync(Patience, cancellationToken);
    }
}
