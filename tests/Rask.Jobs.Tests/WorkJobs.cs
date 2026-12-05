using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;
using Rask.Data;

namespace Rask.Jobs.Tests;

// ── The jobs the work-notice tests drive (#1293): each reports how far along it is, parks until the test lets it go, then
//    ends done — or, BurstFailJob, failed. ─────────────────────────────────────────────────────────────────────────────────

/// <summary>Reports <c>1..Burst</c> of <c>Of</c> back to back, then parks until released.</summary>
public sealed record BurstJob(string Tag, int Burst, int Of) : IJob;

public sealed class BurstJobHandler(LaneGate lanes) : ICommandHandler<BurstJob>
{
    public async Task Handle(BurstJob command)
    {
        for (var done = 1; done <= command.Burst; done++)
        {
            Jobs.Report(done, command.Of, $"{done} of {command.Of} rows");
        }

        lanes.Enter(command.Tag);
        await lanes.Released(command.Tag).WaitAsync(Current.Cancellation).ConfigureAwait(false);
    }
}

/// <summary>Reports once, then throws — on its last attempt, a failure for good.</summary>
public sealed record BurstFailJob(string Tag) : IJob;

public sealed class BurstFailJobHandler : ICommandHandler<BurstFailJob>
{
    public Task Handle(BurstFailJob command)
    {
        Jobs.Report(1, 4);
        throw new InvalidOperationException("secret connection string in the message");
    }
}

/// <summary>
///     Every <see cref="WorkReported" /> a harness published, in order — all of them, or what one user in one tenant may see
///     (<see cref="WorkViewer" />, the rule the bell's board reads by).
/// </summary>
public sealed class HeardWork : IAsyncDisposable
{
    // Keyed by the harness's container: its root scope factory is one instance, whichever scope a publish ran in.
    private static readonly ConcurrentDictionary<IServiceScopeFactory, ConcurrentDictionary<HeardWork, byte>> Open_ = new();

    private readonly IServiceScopeFactory _container;
    private readonly Func<WorkReported, bool> _sees;
    private readonly ConcurrentQueue<WorkReported> _heard = new();

    private HeardWork(IServiceScopeFactory container, Func<WorkReported, bool> sees)
    {
        _container = container;
        _sees = sees;
        Open_.GetOrAdd(container, static _ => new ConcurrentDictionary<HeardWork, byte>(ReferenceEqualityComparer.Instance))[this] = 0;
    }

    public IReadOnlyList<WorkReported> Heard => [.. _heard];

    /// <summary>Every <see cref="WorkReported" /> of every job.</summary>
    public static Task<HeardWork> Everything(JobsHarness h) =>
        Task.FromResult(new HeardWork(h.Get<IServiceScopeFactory>(), static _ => true));

    /// <summary>Every <see cref="WorkReported" /> published through <paramref name="services" />.</summary>
    public static HeardWork Everything(IServiceProvider services) =>
        new(services.GetRequiredService<IServiceScopeFactory>(), static _ => true);

    /// <summary>The work <paramref name="user" /> may see in <paramref name="tenant" />, of one lane or all.</summary>
    public static Task<HeardWork> Own(JobsHarness h, Guid? user, Guid? tenant = null, string? lane = null)
    {
        var viewer = user is { } who ? new WorkViewer(who, tenant, new HashSet<string>(StringComparer.Ordinal)) : null;
        return Task.FromResult(new HeardWork(h.Get<IServiceScopeFactory>(), work =>
            viewer is not null && viewer.May(work) && (lane is null || string.Equals(work.Lane, lane, StringComparison.Ordinal))));
    }

    /// <summary>Waits until something heard matches <paramref name="what" />.</summary>
    public Task Hears(JobsHarness h, Func<WorkReported, bool> what) =>
        h.WaitUntilAsync(() => Task.FromResult(Heard.Any(what)), expression: "heard the work asked for");

    internal static void Published(IServiceScopeFactory container, WorkReported work)
    {
        if (Open_.TryGetValue(container, out var open))
        {
            foreach (var heard in open.Keys.Where(heard => heard._sees(work)))
            {
                heard._heard.Enqueue(work);
            }
        }
    }

    public ValueTask DisposeAsync()
    {
        if (Open_.TryGetValue(_container, out var open))
        {
            open.TryRemove(this, out _);
        }

        return ValueTask.CompletedTask;
    }
}

/// <summary>Hands every published <see cref="WorkReported" /> to the <see cref="HeardWork" />s open on its container.</summary>
public sealed class HeardWorkHandler(IServiceScopeFactory container) : IEventHandler<WorkReported>
{
    public Task Handle(WorkReported e)
    {
        HeardWork.Published(container, e);
        return Task.CompletedTask;
    }
}
