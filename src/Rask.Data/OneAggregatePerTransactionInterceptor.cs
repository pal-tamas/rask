using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Rask.Data;

/// <summary>
///     Counts the aggregates each save writes — inside a <c>Db.Transaction</c>, every save of it together; outside one,
///     the save alone, which is a transaction of its own — and meets a second one written without
///     <c>manyAggregates:</c> as <see cref="RaskDataOptions.OneAggregatePerTransaction" /> says: a warning, a
///     <see cref="ManyAggregatesException" />, or nothing.
/// </summary>
/// <remarks>
///     Inside a <c>Db.Transaction</c>, what a save writes is noted before it and counted after it, so a save refused for
///     another reason (a rule, a referenced delete) counts nothing; a refusal comes after the save, still inside the
///     transaction it rolls back. A save on its own is counted before it writes, and refused before it writes anything.
///     Tooling that is no write of the domain (<see cref="AcrossAggregates" />) is let through. At
///     <see cref="AggregatePolicy.Off" /> with no <see cref="Db.Record" /> open, it reads one <see cref="AsyncLocal{T}" /> and returns.
/// </remarks>
internal sealed partial class OneAggregatePerTransactionInterceptor(
    IOptions<RaskDataOptions> options, IServiceProvider? services = null, ILoggerFactory? loggers = null)
    : SaveChangesInterceptor
{
    private readonly AggregatePolicy _policy = options.Value.OneAggregatePerTransaction ?? ByHost(services);

    // Optional: a hand-wired container without AddLogging still saves, and only loses the warning.
    private readonly ILogger _logger =
        loggers?.CreateLogger<OneAggregatePerTransactionInterceptor>() ?? NullLogger<OneAggregatePerTransactionInterceptor>.Instance;

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (Counting(eventData.Context) is { } transaction)
        {
            transaction.Written.Stage(eventData.Context!);
        }
        else if (_policy != AggregatePolicy.Off && eventData.Context is { } context && AmbientTransaction.Of(context) is null &&
                 AcrossAggregates.Of(context) is null)
        {
            MeetAlone(context);
        }

        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
        new(SavingChanges(eventData, result));

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (Counting(eventData.Context) is { } transaction && transaction.Written.Settle(eventData.Context!))
        {
            Meet(transaction);
        }

        return result;
    }

    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default) =>
        new(SavedChanges(eventData, result));

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        if (Counting(eventData.Context) is { } transaction)
        {
            transaction.Written.Abandon(eventData.Context!);
        }
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        SaveChangesFailed(eventData);
        return Task.CompletedTask;
    }

    /// <summary>Counts a set write of <paramref name="type" /> on <paramref name="context" />, and meets the policy as a save would.</summary>
    internal void CountSet(DbContext context, IEntityType type)
    {
        if (Counting(context) is { } transaction && transaction.Written.NoteSet(type))
        {
            Meet(transaction);
        }
    }

    // The transaction the save is part of, while what it writes is asked about: by the policy, or by a Db.Record().
    private AmbientTransaction? Counting(DbContext? context) =>
        AmbientTransaction.Of(context) is { } transaction && (transaction.Recorded || _policy != AggregatePolicy.Off)
            ? transaction
            : null;

    /// <summary>
    ///     What a context opened by Rask.Data with no setting of the app's own meets: the host's mode decides —
    ///     <see cref="AggregatePolicy.Throw" /> on a Development host, <see cref="AggregatePolicy.Off" /> on any other, and
    ///     <see cref="AggregatePolicy.Warn" /> where no host says (a container of its own, a tool).
    /// </summary>
    internal static AggregatePolicy ByHost(IServiceProvider? services) => Rask.Core.Live.HostMode.Of(services) switch
    {
        true => AggregatePolicy.Throw,
        false => AggregatePolicy.Off,
        null => AggregatePolicy.Warn,
    };

    // A save outside any Db.Transaction is one transaction: the aggregates it is about to write, met before it writes.
    private void MeetAlone(DbContext context)
    {
        var written = WrittenAggregates.InOneSave(context);
        if (written.Count < 2)
        {
            return;
        }

        if (_policy == AggregatePolicy.Throw)
        {
            throw new ManyAggregatesException(written, alone: true);
        }

        LogManyAggregates(ManyAggregatesException.MessageFor(written, alone: true));
    }

    // A second aggregate meets the policy only while no reason was stated; a recording counts it either way.
    private void Meet(AmbientTransaction transaction)
    {
        var written = transaction.Written;
        if (written.All.Count < 2 || transaction.ManyAggregates is not null || _policy == AggregatePolicy.Off ||
            AcrossAggregates.Of(null) is not null)
        {
            return;
        }

        if (_policy == AggregatePolicy.Throw)
        {
            throw new ManyAggregatesException([.. written.All]);
        }

        if (!written.Warned)
        {
            written.Warned = true;
            LogManyAggregates(ManyAggregatesException.MessageFor(written.All));
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "{Refusal}")]
    private partial void LogManyAggregates(string refusal);
}
