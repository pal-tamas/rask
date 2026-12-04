using System.Diagnostics.CodeAnalysis;
using Rask.Cqrs;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     <c>X.Import</c>: a large load, every row made by the aggregate's own factory and saved through its rules, a batch
///     to a transaction.
/// </summary>
/// <remarks>
///     <para>
///         A batch is built, staged on one context and saved in one go, in a <c>Db.Transaction</c> that says why it
///         writes many aggregates — each row is its own, batched only for speed. Its guards (<c>LockedBy</c>, the unique checks, <c>Validate()</c>) and
///         events run as for any save.
///     </para>
///     <para>
///         A batch one row of which is refused rolls back whole. Under <see cref="ImportFailure.Collect" /> it is then
///         run again row by row, each in a transaction of its own, so the refused rows are set aside with their
///         position and the rest are saved — on every database alike: a refusal a database raises (a unique index)
///         ends PostgreSQL's transaction, which is why no batch goes on past one. A factory is therefore called again
///         for a batch that is retried: it builds, it does not write.
///     </para>
/// </remarks>
internal static class BulkImport
{
    internal static async Task<ImportResult<TRow>> Run<[DynamicallyAccessedMembers(DataTrimming.Entity)] T, TRow>(
        IEnumerable<TRow> rows, Func<TRow, T> make, Action<ImportOptions>? configure, CancellationToken cancellationToken)
        where T : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(make);
        cancellationToken = Ambient.Or(cancellationToken);

        var options = new ImportOptions();
        configure?.Invoke(options);
        BulkEach.CheckBatchSize(options.BatchSize, nameof(configure));
        if (options.OnInvalid == ImportFailure.Collect && AmbientTransaction.Current is not null)
        {
            throw new InvalidOperationException(
                $"{typeof(T).Name}.Import(…) with OnInvalid = ImportFailure.Collect commits a batch at a time, which it cannot " +
                "inside a Db.Transaction: call it outside one, or leave OnInvalid at ImportFailure.Stop to make the import " +
                "part of the transaction.");
        }

        TenantInFlight.DemandForWrite(typeof(T));
        var reason = $"{typeof(T).Name}.Import: each row is a {typeof(T).Name} of its own, saved {options.BatchSize} to a transaction";
        var failures = new List<RefusedRow<TRow>>();
        var inserted = 0;
        var at = 0;
        foreach (var chunk in rows.Chunk(options.BatchSize))
        {
            var batch = chunk.Select((row, i) => (Index: at + i, Row: row)).ToArray();
            at += chunk.Length;

            Saved<TRow> saved;
            try
            {
                saved = await Db.Transaction(() => Batch(batch, make, options, cancellationToken), reason, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (RaskValidationException) when (options.OnInvalid == ImportFailure.Collect)
            {
                saved = await RowByRow(batch, make, options, reason, cancellationToken).ConfigureAwait(false);
            }

            inserted += saved.Inserted;
            failures.AddRange(saved.Refused);
        }

        return new ImportResult<TRow>(inserted, failures);
    }

    private static async Task<Saved<TRow>> RowByRow<[DynamicallyAccessedMembers(DataTrimming.Entity)] T, TRow>(
        (int Index, TRow Row)[] batch, Func<TRow, T> make, ImportOptions options, string reason,
        CancellationToken cancellationToken)
        where T : class, IAggregate
    {
        var all = new Saved<TRow>(0, []);
        foreach (var item in batch)
        {
            try
            {
                var one = await Db.Transaction(() => Batch([item], make, options, cancellationToken), reason, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                all = all.And(one);
            }
            catch (RaskValidationException refused)
            {
                all = all.And(new Saved<TRow>(0, [new RefusedRow<TRow>(item.Index, item.Row, refused)]));
            }
        }

        return all;
    }

    // One context for the batch: each row built, staged, and the lot saved once.
    private static async Task<Saved<TRow>> Batch<[DynamicallyAccessedMembers(DataTrimming.Entity)] T, TRow>(
        (int Index, TRow Row)[] batch, Func<TRow, T> make, ImportOptions options, CancellationToken cancellationToken)
        where T : class, IAggregate
    {
        var refused = new List<RefusedRow<TRow>>();
        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);

        var inserted = 0;
        foreach (var (index, row) in batch)
        {
            T aggregate;
            try
            {
                aggregate = make(row);
            }
            catch (RaskValidationException refusal) when (options.OnInvalid == ImportFailure.Collect)
            {
                refused.Add(new RefusedRow<TRow>(index, row, refusal));
                continue;
            }

            await GeneratedModelWrites.Save(aggregate, context, cancellationToken).ConfigureAwait(false);
            inserted++;
        }

        await StaleWrite.SaveAsync(context, cancellationToken).ConfigureAwait(false);
        return new Saved<TRow>(inserted, refused);
    }

    /// <summary>What a batch saved, and the rows its factory refused.</summary>
    private sealed record Saved<TRowOf>(int Inserted, IReadOnlyList<RefusedRow<TRowOf>> Refused)
    {
        internal Saved<TRowOf> And(Saved<TRowOf> other) => new(Inserted + other.Inserted, [.. Refused, .. other.Refused]);
    }
}
