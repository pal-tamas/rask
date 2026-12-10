using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.Extensions.DependencyInjection;
using Rask.Jobs;
using Rask.Values;

namespace Rask.Dashboard.Panels;

/// <summary>Background jobs — <see cref="Job"/>.</summary>
internal sealed class JobsQueuePanel<TContext>(
    IDbContextFactory<TContext> contextFactory,
    TimeProvider timeProvider,
    IServiceProvider services)
    : QueuePanelBase<TContext, Job>(contextFactory, timeProvider), IJobsQueuePanel
    where TContext : DbContext
{
    private readonly JobsOptions? _options = services.GetService<JobsOptions>();

    public override string Slug => "jobs";

    public override string Title => "Jobs";

    public override Ui.IconName Icon => Ui.IconName.Cog6Tooth;

    public override int MaxAttempts => _options?.MaxAttempts ?? 0;

    protected override bool IsRegistered => _options is not null;

    protected override Expression<Func<Job, bool>> Processed => j => j.ProcessedAt != null;

    protected override bool ShowsRunning => true;

    protected override Expression<Func<Job, QueueRow>> Projection => j => new QueueRow(
        j.Id, j.Type, j.Payload, j.CreatedAt.Utc.UtcDateTime, j.RunAt.Utc.UtcDateTime,
        j.ProcessedAt == null ? null : j.ProcessedAt.Utc.UtcDateTime, j.Attempts, j.Error, j.Payload)
    {
        Lane = j.Lane,
        StartedAt = j.StartedAt == null ? null : j.StartedAt.Utc.UtcDateTime,
        ClaimedUntil = j.ClaimedUntil == null ? null : j.ClaimedUntil.Utc.UtcDateTime,
        Stopped = j.Stopped,
        Attributed = true,
        UserId = j.UserId,
    };

    protected override Expression<Func<Job, bool>> ProcessedBefore(DateTime cutoff)
    {
        var before = Timestamp.Create(cutoff);
        return j => j.ProcessedAt != null && j.ProcessedAt < before;
    }

    protected override Expression<Func<Job, bool>> RunsBy(DateTime now)
    {
        var at = Timestamp.Create(now);
        return j => j.RunAt <= at;
    }

    protected override IOrderedQueryable<Job> InRunOrder(IQueryable<Job> rows) =>
        rows.OrderBy(j => j.RunAt).ThenBy(j => j.Id);

    protected override void Reschedule(UpdateSettersBuilder<Job> setters, DateTime now) =>
        setters.SetProperty(j => j.RunAt, Timestamp.Create(now));

    // Running is what the processor's own lane check calls busy: claimed, unexpired, unprocessed.
    protected override IQueryable<Job> OnlyRunning(IQueryable<Job> rows, DateTime now)
    {
        var at = Timestamp.Create(now);
        return rows.Where(j => j.ProcessedAt == null && j.ClaimedUntil != null && j.ClaimedUntil > at);
    }

    protected override IQueryable<Job> WithoutRunning(IQueryable<Job> rows, DateTime now)
    {
        var at = Timestamp.Create(now);
        return rows.Where(j => j.ProcessedAt != null || j.ClaimedUntil == null || j.ClaimedUntil <= at);
    }

    // Through the queue itself, so the host running the job cancels it at once when it is this one.
    public Task<bool> Stop(Guid id, CancellationToken cancellationToken) =>
        services.GetRequiredService<IJobs>().Stop(id, cancellationToken);
}
