using System.Globalization;
using Rask.Core.Routing;
using Rask.Dashboard.Panels;

namespace Rask.Dashboard.Pages;

/// <summary>
/// The landing panel: one card per queue. Deliberately counters-only — the question it
/// answers is "is anything wrong?", and the answer should be readable without reading.
/// </summary>
[Route("")]
[ParentRoute(typeof(DashboardLayout))]
public sealed partial class OverviewPage(IEnumerable<IQueuePanel> queues, OpsOptions options) : PollingPanel
{
    private List<(IQueuePanel Panel, QueueCounts Counts)> _queues = [];

    /// <inheritdoc />
    protected override OpsOptions Options => options;

    /// <inheritdoc />
    protected override async Task<object?> Load(CancellationToken cancellationToken)
    {
        var read = new List<(IQueuePanel Panel, QueueCounts Counts)>();
        foreach (var queue in queues.Where(q => q.IsAvailable).OrderBy(q => q.Title, StringComparer.Ordinal))
        {
            read.Add((queue, await queue.Counts(cancellationToken)));
        }

        // Shown whole: a page drawn meanwhile had none of the queues, or some.
        _queues = read;

        // The comparison key is every number on screen, flattened — a value tuple of a list would compare
        // by reference, so the counts are folded into a string instead.
        return string.Join('|', _queues.Select(q =>
            $"{q.Panel.Slug}:{q.Counts.Due}:{q.Counts.Delayed}:{q.Counts.Failed}:{q.Counts.Processed}"));
    }

    /// <inheritdoc />
    protected override Component? Render()
    {
        if (IsLoading)
        {
            return DashboardLoading;
        }

        if (_queues.Count == 0)
        {
            return DashboardEmpty
                .Title("No batteries registered")
                .Detail("Add Rask.Jobs, Rask.Outbox, Rask.Mail or Rask.Cache and map their tables to see them here.");
        }

        return [
            DashboardHeading.Title("Overview").Caption(StateLine()),
            DashboardError.Message(LoadError),
            FailureBanner(),
            Div.Class("grid gap-4 sm:grid-cols-2 xl:grid-cols-3")[_queues.Select(q => QueueCard(q.Panel, q.Counts))],
            DashboardParked.Parked(IsParked).Resume(Resume),
        ];
    }

    // The one number worth interrupting for. Processed climbing looks healthy while a queue retries itself
    // to death, so the dead-letter total gets its own banner rather than only a tile among tiles.
    private Component? FailureBanner()
    {
        var failed = _queues.Sum(q => q.Counts.Failed);
        if (failed == 0)
        {
            return null;
        }

        var worst = _queues.Where(q => q.Counts.Failed > 0).OrderByDescending(q => q.Counts.Failed).ToList();
        return Ui.Alert.Destructive[
            Lucide.TriangleAlert,
            Ui.AlertTitle[
                $"{failed} dead letter{(failed == 1 ? "" : "s")} — ",
                string.Join(", ", worst.Select(q => $"{q.Counts.Failed} in {q.Panel.Title.ToLowerInvariant()}")),
                "."
            ],
            Ui.AlertDescription["These have run out of attempts and will not be retried."]
        ];
    }

    // The one-line state of the whole console, beside the heading — so the first thing on screen says
    // whether anything needs attention before any tile is read.
    private string StateLine()
    {
        var outstanding = _queues.Sum(q => q.Counts.Outstanding);
        var failed = _queues.Sum(q => q.Counts.Failed);
        var queueCount = _queues.Count == 1 ? "1 queue" : $"{_queues.Count} queues";

        return failed > 0
            ? $"{queueCount} · {outstanding} outstanding · {failed} failed"
            : $"{queueCount} · {outstanding} outstanding · nothing failed";
    }

    /// <summary>
    /// One card per queue: what it is, whether it is healthy, and the two numbers worth knowing.
    /// </summary>
    /// <remarks>
    /// This was two tiles per queue, so a deployment running three of them opened on six tiles that were
    /// mostly the word "outstanding" repeated — and, at four to a row, a second row holding two. A queue is
    /// one thing, so it gets one card, and the grid divides evenly by the number of queues rather than by
    /// twice it. The whole card sits in one link, which is why it holds a status and never a button.
    /// </remarks>
    private static Component QueueCard(IQueuePanel panel, QueueCounts counts)
    {
        var failing = counts.Failed > 0;

        // The link is around the card.
        return NavLink.Key(panel.Slug).Href(Routes.QueuePage(panel.Slug)).Class("block rounded-xl transition-colors hover:bg-muted/50")[Ui.Card.Class("bg-transparent")[
            // The state at the header's end: a status, never a button, since the card is one link.
            Ui.CardHeader[
                Ui.CardTitle[H2.Class("flex items-center gap-2 [&_svg]:size-4")[panel.Icon, panel.Title]],
                Ui.CardAction[Ui.Badge.Variant(failing ? Ui.BadgeVariant.Destructive : Ui.BadgeVariant.Secondary)[failing ? $"{counts.Failed} failed" : "healthy"]]
            ],
            Ui.CardContent[Div.Class("grid grid-cols-2 gap-4")[
                DashboardMetric
                    .Key($"{panel.Slug}-outstanding")
                    .Label("Outstanding")
                    .Value(counts.Outstanding.ToString(CultureInfo.CurrentCulture))
                    .Caption(counts.Delayed > 0 ? $"{counts.Delayed} waiting on a retry" : "nothing waiting")
                    .Bare(true),
                DashboardMetric
                    .Key($"{panel.Slug}-failed")
                    .Label("Failed")
                    .Value(counts.Failed.ToString(CultureInfo.CurrentCulture))
                    .Danger(failing)
                    .Caption($"dead after {panel.MaxAttempts} attempts")
                    .Bare(true)
            ]]
        ]];
    }
}
