using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Dashboard.Pages;
using Rask.Data;
using Rask.Jobs;
using Rask.Outbox;
using Rask.Testing;
using Rask.Values;

namespace Rask.Dashboard.Tests;

/// <summary>
///     A job's and an event's row say who they run as: <c>system</c> for one nobody enqueued — a recurring job, a data
///     step's, work at startup — and the user's id for one a user did. Mail says nothing of it.
/// </summary>
public sealed class QueueActorTests
{
    private static readonly Guid Ada = new("0c7d2e5f-4a1b-4c3d-9e8f-0000000000ad");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_job_nobody_enqueued_is_the_systems_and_a_users_job_is_theirs()
    {
        await using var h = new DashboardHarness(Batteries.Jobs);
        var now = h.Clock.GetUtcNow().UtcDateTime;
        var nobodys = QueueRowBuilder.Job(runAt: now.AddMinutes(-2));
        Job adas;
        using (Current.UseUser(Ada))
        {
            adas = QueueRowBuilder.Job(runAt: now.AddMinutes(-1));
        }

        await using (var db = h.NewContext())
        {
            db.Set<Job>().AddRange(nobodys, adas);
            await db.SaveChangesAsync(Ct);
        }

        var (rows, _) = await h.Queue("jobs").Page(QueueFilter.Outstanding, 0, 25, Ct);

        Assert.Equal("system", rows.Single(r => r.Id == nobodys.Id).Actor);
        Assert.Equal(Ada.ToString("D"), rows.Single(r => r.Id == adas.Id).Actor);
        var page = Render(h, "jobs");
        Assert.Contains("By", page.FindAll("th").Select(static th => th.TextContent.Trim()));
        Assert.Contains("title=\"system\"", page.Html, StringComparison.Ordinal);
        Assert.Contains($"title=\"{Ada:D}\"", page.Html, StringComparison.Ordinal);
        Assert.Contains(DashboardParts.ShortId(Ada), page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_event_nobody_raised_is_the_systems_and_a_users_event_is_theirs()
    {
        await using var h = new DashboardHarness(Batteries.Outbox);
        var occurred = Timestamp.Create(h.Clock.GetUtcNow().UtcDateTime.AddMinutes(-3));
        var nobodys = OutboxMessage.For("Some.Event", "{}", "Some.Handler:Some.Event", occurred);
        OutboxMessage adas;
        using (Current.UseUser(Ada))
        {
            adas = OutboxMessage.For("Some.Event", "{}", "Some.Handler:Some.Event", occurred);
        }

        await using (var db = h.NewContext())
        {
            db.Set<OutboxMessage>().AddRange(nobodys, adas);
            await db.SaveChangesAsync(Ct);
        }

        var (rows, _) = await h.Queue("outbox").Page(QueueFilter.Outstanding, 0, 25, Ct);

        Assert.Equal("system", rows.Single(r => r.Id == nobodys.Id).Actor);
        Assert.Equal(Ada.ToString("D"), rows.Single(r => r.Id == adas.Id).Actor);
        Assert.Contains("title=\"system\"", Render(h, "outbox").Html, StringComparison.Ordinal);
    }

    private static Page<QueuePage> Render(DashboardHarness h, string queue)
    {
        var component = ActivatorUtilities.CreateInstance<QueuePage>(h.Services);
        component.Queue = queue;
        component.Show = "outstanding";
        return Page.Render(component, h.Services);
    }
}
