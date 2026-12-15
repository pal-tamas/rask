using System.ComponentModel;
using Microsoft.EntityFrameworkCore;
using Rask.Data;
using Rask.Values;

namespace Rask.Jobs;

/// <summary>
/// The default <see cref="IJobs"/>: writes one <see cref="Job"/> row through the app's
/// <see cref="IDbContextFactory{TContext}"/>. The write is its own transaction — a job is explicitly
/// enqueued, not derived from a business change — so if you need a job to commit atomically with that
/// change, raise a domain event and deliver it with <c>Rask.Outbox</c> instead. Every job is checked before its row is
/// written — its <c>DataAnnotations</c> and any <c>AbstractValidator&lt;TJob&gt;</c> — and an invalid one throws
/// <see cref="UnprocessableContent"/>, with nothing written.
/// </summary>
/// <typeparam name="TContext">The application <see cref="DbContext"/> that owns the jobs table.</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class JobBacklog<TContext>(
    IDbContextFactory<TContext> contextFactory, TimeProvider timeProvider, JobsOptions options, IServiceProvider services)
    : IJobs, IJobBatches
    where TContext : DbContext
{
    /// <summary>
    ///     Writes every row of a <c>Jobs.Enqueue(jobs)</c> in one <c>SaveChanges</c> — one transaction, so all or none, enlisted
    ///     in <c>Db.Transaction</c> when one is open — each stamped with the same new <see cref="Job.Batch" />.
    /// </summary>
    async Task<int> IJobBatches.AddAll(
        IReadOnlyList<(IJob Job, string? Notice)> jobs, DateTimeOffset? at, TimeSpan? after, string? lane, bool shared,
        CancellationToken cancellationToken)
    {
        await JobPayloads.Check(jobs.Select(static j => j.Job), services, cancellationToken).ConfigureAwait(false);
        var due = Due(at, after);
        var batch = Uuid.Create(timeProvider);
        var rows = new List<Job>(jobs.Count);
        foreach (var (job, notice) in jobs)
        {
            var (type, payload) = JobSerializerRegistry.Serialize(job);
            using var noticing = JobNotice.Use(notice, shared, batch);
            rows.Add(Job.For(type, payload, due, lane));
        }

        var db = await Open(cancellationToken).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);
        db.Set<Job>().AddRange(rows);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return rows.Count;
    }

    /// <inheritdoc/>
    public async Task Enqueue(IJob job, DateTimeOffset? at, TimeSpan? after, string? lane, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        await JobPayloads.Check(job, services, cancellationToken).ConfigureAwait(false);
        var (type, payload) = JobSerializerRegistry.Serialize(job);
        var db = await Open(cancellationToken).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);
        db.Set<Job>().Add(Job.For(type, payload, Due(at, after), lane));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    /// <remarks>
    ///     A look first, so the everyday skip costs one indexed read and no failed write; then the insert, which the
    ///     unique index on <see cref="Job.WaitingKey"/> refuses when another host wrote the same work in between.
    /// </remarks>
    public async Task<bool> EnqueueUnlessWaiting(
        IJob job, DateTimeOffset? at, TimeSpan? after, string? lane, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        await JobPayloads.Check(job, services, cancellationToken).ConfigureAwait(false);
        var (type, payload) = JobSerializerRegistry.Serialize(job);
        var row = Job.Waiting(type, payload, Due(at, after), lane);

        var db = await Open(cancellationToken).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);
        if (!OnSqlServer(db))
        {
            return await AddChecked(db, row, cancellationToken).ConfigureAwait(false);
        }

        // Inside a transaction already (Db.Transaction): the key lock lasts until that transaction ends.
        if (db.Database.CurrentTransaction is not null)
        {
            return await AddUnderKeyLock(db, row, cancellationToken).ConfigureAwait(false);
        }

        return await db.Database.CreateExecutionStrategy().ExecuteAsync(
            (db, row),
            static async (_, state, token) =>
            {
                state.db.ChangeTracker.Clear();
                var transaction = await state.db.Database.BeginTransactionAsync(token).ConfigureAwait(false);
                await using var transactionScope = transaction.ConfigureAwait(false);
                var added = await AddUnderKeyLock(state.db, state.row, token).ConfigureAwait(false);
                await transaction.CommitAsync(token).ConfigureAwait(false);
                return added;
            },
            verifySucceeded: null,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<TResult> Run<TResult>(IJob<TResult> job, string? lane, TimeSpan? within, CancellationToken cancellationToken = default)
    {
        // A null answer is "nothing kept", never a null result (that is the JSON "null"): the job ran on a host whose
        // Rask.Jobs predates Jobs.Run, as a blue/green switch can arrange.
        var answer = await RunAndWait(job, lane, within, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                $"{JobSerializerRegistry.TypeName(job.GetType())} ran, but on a host that keeps no answer: update every host to the "
                + "same Rask.Jobs.");
        return JobSerializerRegistry.DeserializeResult<TResult>(answer);
    }

    /// <inheritdoc/>
    public Task Run(IJob job, string? lane, TimeSpan? within, CancellationToken cancellationToken = default) =>
        RunAndWait(job, lane, within, cancellationToken);

    /// <inheritdoc/>
    public Task<bool> Stop(Guid id, CancellationToken cancellationToken = default) =>
        new JobStops<TContext>(contextFactory, timeProvider, options).Stop(id, cancellationToken);

    /// <inheritdoc/>
    public Task<IReadOnlyDictionary<string, JobLane>> Lanes(IEnumerable<string> lanes, CancellationToken cancellationToken = default) =>
        new JobLaneView<TContext>(contextFactory, timeProvider, options).Read(lanes, cancellationToken);

    // Its own write, never the ambient transaction's: inside Db.Transaction the row would be invisible to the processor
    // until a commit that waits for this very await. So that case is refused, naming what to write instead.
    private async Task<string?> RunAndWait(IJob job, string? lane, TimeSpan? within, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (AmbientTransaction.Current is not null)
        {
            throw new InvalidOperationException(
                "Jobs.Run cannot be awaited inside Db.Transaction: the job's row commits with the transaction, which would "
                + "wait for the job it has not let anyone see. Await it after the transaction, or Jobs.Enqueue(job) inside it.");
        }

        await JobPayloads.Check(job, services, cancellationToken).ConfigureAwait(false);
        var (type, payload) = JobSerializerRegistry.Serialize(job);
        var row = Job.ForAwaiting(type, payload, Timestamp.At(timeProvider.GetUtcNow()), lane);
        var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            db.Set<Job>().Add(row);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        options.Signals.Wake();
        return await new JobWait<TContext>(contextFactory, options, timeProvider)
            .For(row.Id, type, within, cancellationToken)
            .ConfigureAwait(false);
    }

    // The look, then the insert — refused by the unique index when another host wrote the same work in between.
    private static async Task<bool> AddChecked(TContext db, Job row, CancellationToken cancellationToken)
    {
        switch (await Holder(db, row.WaitingKey!, cancellationToken).ConfigureAwait(false))
        {
            case KeyHolder.Waiting:
                return false;
            case KeyHolder.Stale:
                await ClearStale(db, row.WaitingKey!, cancellationToken).ConfigureAwait(false);
                break;
        }

        return await Insert(db, row, cancellationToken).ConfigureAwait(false);
    }

    // SQL Server under XACT_ABORT dooms a whole transaction on a refused insert, savepoint or not, so there a collision
    // must never reach the index: the key is locked for the transaction, and the look under it is the answer.
    private static async Task<bool> AddUnderKeyLock(TContext db, Job row, CancellationToken cancellationToken)
    {
        var resource = $"rask-job:{row.WaitingKey}";
        await db.Database.ExecuteSqlRawAsync(
            SqlServerAppLock.TakeForTransaction,
            [resource],
            cancellationToken).ConfigureAwait(false);
        return await AddChecked(db, row, cancellationToken).ConfigureAwait(false);
    }

    private static bool OnSqlServer(TContext db) =>
        string.Equals(db.Database.ProviderName, "Microsoft.EntityFrameworkCore.SqlServer", StringComparison.Ordinal);

    /// <summary>The insert alone, as a host that lost the race between its look and its write makes it.</summary>
    internal async Task<bool> Insert(IJob job, Timestamp due, string? lane, CancellationToken cancellationToken)
    {
        var (type, payload) = JobSerializerRegistry.Serialize(job);
        var db = await Open(cancellationToken).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);
        return await Insert(db, Job.Waiting(type, payload, due, lane), cancellationToken).ConfigureAwait(false);
    }

    // Writes the waiting row, or answers false when the unique index refused it because the same work waits already.
    // Inside a transaction, EF's own savepoint undoes the refused insert alone. A stale key in the way is cleared and the
    // insert tried again; another host clearing it at the same moment loses to the index, then finds our row waiting.
    private static async Task<bool> Insert(TContext db, Job row, CancellationToken cancellationToken)
    {
        const int attempts = 3;
        var key = row.WaitingKey!;
        var attempt = 0;
        while (true)
        {
            attempt++;
            db.Set<Job>().Add(row);
            try
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return true;
            }
            catch (DbUpdateException) when (attempt < attempts)
            {
                // Read back rather than parsed: a provider's error says "unique", and only the table says it was this key.
                db.ChangeTracker.Clear();
                switch (await Holder(db, key, cancellationToken).ConfigureAwait(false))
                {
                    case KeyHolder.Waiting:
                        return false;
                    case KeyHolder.None:
                        throw;
                    default:
                        await ClearStale(db, key, cancellationToken).ConfigureAwait(false);
                        break;
                }
            }
        }
    }

    // A key on a row that was claimed or finished is stale. The claim clears it, but a host on a Rask.Jobs from
    // before WaitingKey claims without knowing the column (a blue/green switch runs both), and its key would
    // otherwise read as "waiting" forever. Conditional, so of two hosts clearing it at once one changes the row.
    private static Task<int> ClearStale(TContext db, string key, CancellationToken cancellationToken) =>
        db.Set<Job>()
            .Where(j => j.WaitingKey == key
                && (j.ProcessedAt != null || j.ClaimToken != null || j.ClaimedUntil != null || j.Attempts > 0))
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.WaitingKey, (string?)null), cancellationToken);

    // The one place an enqueue opens its context — enlisted in Db.Transaction when one is open, so the row commits with
    // the work and a rollback leaves no job to run.
    private async Task<TContext> Open(CancellationToken cancellationToken) =>
        AmbientTransaction.Join(await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false));

    // Who holds the key: nobody, a row still waiting unclaimed, or a stale row an older host claimed or finished.
    private static async Task<KeyHolder> Holder(TContext db, string key, CancellationToken cancellationToken)
    {
        var held = await db.Set<Job>()
            .AsNoTracking()
            .Where(j => j.WaitingKey == key)
            .Select(j => (bool?)(j.ProcessedAt == null && j.ClaimToken == null && j.ClaimedUntil == null && j.Attempts == 0))
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        return held switch
        {
            null => KeyHolder.None,
            true => KeyHolder.Waiting,
            false => KeyHolder.Stale,
        };
    }

    private enum KeyHolder
    {
        None,
        Waiting,
        Stale,
    }

    private Timestamp Due(DateTimeOffset? at, TimeSpan? after) =>
        Timestamp.At(at ?? timeProvider.GetUtcNow() + (after ?? TimeSpan.Zero));
}
