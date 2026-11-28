using Microsoft.EntityFrameworkCore;
using Rask.Values;

namespace Rask.Background;

/// <summary>
///     Reads the uninterruptible work at run from the jobs table, so it answers for every host at once — the old colour and
///     the new one of a deploy alike: a row marked <see cref="Job.Uninterruptible" />, not yet ended, whose claim is still
///     held (a host that died lets its lease run out, and its row stops counting then).
/// </summary>
/// <typeparam name="TContext">The application <see cref="DbContext" /> that owns the jobs table.</typeparam>
internal sealed class UninterruptibleWork<TContext>(IDbContextFactory<TContext> contextFactory, TimeProvider timeProvider)
    : IUninterruptibleWork
    where TContext : DbContext
{
    public async Task<IReadOnlyList<UninterruptibleRun>> Running(CancellationToken cancellationToken)
    {
        var now = Timestamp.At(timeProvider.GetUtcNow());
        var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);
        return await db.Set<Job>()
            .AsNoTracking()
            .Where(j => j.Uninterruptible && j.ProcessedAt == null && j.ClaimedUntil > now)
            .OrderBy(j => j.StartedAt)
            .ThenBy(j => j.Id)
            .Select(j => new UninterruptibleRun(j.Id, j.Type, j.Lane, j.StartedAt))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
