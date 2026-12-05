using System.Runtime.CompilerServices;
using Rask.Core.Authentication;
using Rask.Core.Live;
using Rask.Core.Querying;
using Rask.Jobs;

namespace Rask;

/// <summary>
///     The work a <see cref="UiWorkNotices" /> and a <see cref="UiWorkList" /> show: the rows the signed-in user may see — their
///     own, and their tenant's shared work — read again whenever a job reports (<see cref="WorkReported" />), and on every
///     poll of the job processor (<see cref="IWorkBoard.Every" />).
/// </summary>
/// <remarks>
///     The rows are the truth, read for whoever is signed in; an event only says when to read them again, so nothing a
///     report carries reaches a screen that may not see it. With no rows to read (no Rask.Jobs in this app) it is nothing:
///     the bell stands quiet rather than failing the page.
/// </remarks>
internal static class UiWorkFeed
{
    /// <summary>How many ended pieces of work are shown at most, newest first: a batch counts once.</summary>
    internal const int EndedShown = WorkShown.EndedShown;

    /// <summary>The clock the bell counts news by. Moved in tests.</summary>
    internal static TimeProvider Clock { get; set; } = Rask.Clock.TimeProvider;

    /// <summary>
    ///     What runs or waits — newest first — then what ended lately, newest first. Called in <c>Render</c>: the rows are
    ///     <paramref name="shower" />'s own query, read again whenever a job it may see reports.
    /// </summary>
    /// <param name="shower">The bell or the list showing them.</param>
    internal static IReadOnlyList<WorkReported> Read(IWorkShower shower)
    {
        var services = LiveRenderContext.Current?.Services;
        if (services?.GetService(typeof(IWorkBoard)) is not IWorkBoard board)
        {
            return [];
        }

        var viewer = (services.GetService(typeof(IUserProvider)) as IUserProvider)?.Current.UserId();
        var rows = shower.Self.Query(Site, ct => board.Mine(shower.Lane, ct))
            .On<WorkReported>(e => e.Owner == viewer || e.Shared);
        _ = Polls.GetValue(rows, query => new Polling(Poll(query, board.Every, shower.Lifetime)));
        return Merge(rows.Data ?? [], [], viewer);
    }

    // One poll per query, for as long as its component is on the page.
    private static readonly ConditionalWeakTable<Query<IReadOnlyList<WorkReported>>, Polling> Polls = new();

    // The running poll, held beside its query; it ends on its own when the component goes.
    private sealed record Polling(Task Running);

    // A report is one process's: work on another host, or a board with no events (a demo's), moves on the board's own poll.
    private static async Task Poll(Query<IReadOnlyList<WorkReported>> rows, TimeSpan every, CancellationToken lifetime)
    {
        if (every <= TimeSpan.Zero || every == Timeout.InfiniteTimeSpan)
        {
            return;
        }

        using var timer = new PeriodicTimer(every, Clock);
        try
        {
            while (await timer.WaitForNextTickAsync(lifetime).ConfigureAwait(false))
            {
                await rows.Reload().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
        {
            // The component went: nothing reads the rows any more.
        }
    }

    // The rows are read through the board, not a model: no save reaches them, and the lane is all they are read under.
    private static readonly QuerySite Site = new([], static component => [((IWorkShower)component).Lane]);

    /// <summary>
    ///     The latest word on each job — an end beats a run, and a later word beats an earlier one — each saying whether
    ///     <paramref name="viewer" /> started it, in the order <see cref="WorkShown" /> shows.
    /// </summary>
    internal static IReadOnlyList<WorkReported> Merge(IEnumerable<WorkReported> rows, IEnumerable<WorkReported> live, Guid? viewer = null)
    {
        var latest = new Dictionary<Guid, WorkReported>();
        foreach (var work in rows.Concat(live))
        {
            latest[work.Id] = latest.TryGetValue(work.Id, out var had) ? Later(had, work) : work;
        }

        return WorkShown.Of(latest.Values.Select(w => w.Mine is null ? w with { Mine = w.IsMineTo(viewer) } : w));
    }

    // Whose it is, once known, is kept: a shared job heard live says nothing of it, and the board's read did.
    private static WorkReported Later(WorkReported had, WorkReported heard)
    {
        var later = Newer(had, heard);
        var other = ReferenceEquals(later, heard) ? had : heard;
        return later.Mine is null && other.Mine is { } mine ? later with { Mine = mine } : later;
    }

    private static WorkReported Newer(WorkReported had, WorkReported heard)
    {
        if (had.HasEnded != heard.HasEnded)
        {
            return had.HasEnded ? had : heard;
        }

        return heard.At >= had.At ? heard : had;
    }
}
