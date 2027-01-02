using Microsoft.Extensions.DependencyInjection;
using Rask.Dashboard.Pages;
using Rask.Jobs;
using Rask.Testing;

namespace Rask.Dashboard.Tests;

/// <summary>
/// A row's details are a dialog, and so is the question before what cannot be undone: one takes the other's place,
/// never stands over it. A question under the details that raised it is a Delete that does nothing to see.
/// </summary>
public sealed class QueueDetailSheetTests
{
    private const string Details = "[data-slot=\"dialog-content\"]";

    [Fact]
    public async Task Deleting_from_the_detail_sheet_closes_it_so_the_confirmation_is_visible()
    {
        await using var h = new DashboardHarness(
            Batteries.Jobs,
            // Delete is the Destructive tier, and it is the only row action that asks first.
            configure: o => o.Actions = RaskDashboardActions.Safe | RaskDashboardActions.Destructive);

        var now = h.Clock.GetUtcNow().UtcDateTime;
        var max = h.Get<JobsOptions>().MaxAttempts;
        await SeedDeadLetterAsync(h, now, max);

        var page = RenderQueue(h);

        await page.On(QueueRow.Actions).Click();
        await page.Click("Details");

        Assert.True(page.Exists(Details), "the detail sheet did not open");

        // Ask to delete. This raises a confirmation rather than acting.
        await page.Click("Delete");

        // The sheet must be gone, or the prompt below is rendered underneath a full-viewport overlay.
        Assert.False(page.Exists(Details),
            "the sheet stayed open over its own confirmation — Delete looks like a button that does nothing");
        Assert.Contains("cannot be recovered", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Opening_a_row_does_not_by_itself_confirm_anything()
    {
        // The negative half: opening the sheet must not raise a prompt, or the assertion above would pass
        // for the wrong reason.
        await using var h = new DashboardHarness(
            Batteries.Jobs,
            configure: o => o.Actions = RaskDashboardActions.Safe | RaskDashboardActions.Destructive);

        var now = h.Clock.GetUtcNow().UtcDateTime;
        var max = h.Get<JobsOptions>().MaxAttempts;
        await SeedDeadLetterAsync(h, now, max);

        var page = RenderQueue(h);
        await page.On(QueueRow.Actions).Click();
        await page.Click("Details");

        Assert.True(page.Exists(Details));
        Assert.DoesNotContain("cannot be recovered", page.Html, StringComparison.Ordinal);
    }

    private static Task SeedDeadLetterAsync(DashboardHarness harness, DateTime now, int maxAttempts)
    {
        return SaveAsync(harness, QueueRowBuilder.DeadLetter(now.AddHours(-1), maxAttempts));
    }

    private static async Task SaveAsync(DashboardHarness harness, Job job)
    {
        await using var db = harness.NewContext();
        db.Set<Job>().Add(job);
        await db.SaveChangesAsync();
    }

    private static Rendered<QueuePage> RenderQueue(DashboardHarness harness)
    {
        var component = ActivatorUtilities.CreateInstance<QueuePage>(harness.Services);

        // Set by hand what PageBinder would bind from the URL: this renders the page directly rather than
        // through the router, so there is no route to bind from.
        component.Queue = "jobs";
        component.Show = "failed";

        var page = Rendered.Render(component, harness.Services);

        // PollingPanel loads on an asynchronous mount, so the first render is the placeholder.
        page.Shows("dead letter");
        return page;
    }
}
