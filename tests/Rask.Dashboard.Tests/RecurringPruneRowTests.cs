using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Background;
using Rask.Dashboard.Panels;

namespace Rask.Dashboard.Tests;

/// <summary>The recurring list shows a prune as the app runs it: its schedule, and how long it keeps its rows.</summary>
public sealed class RecurringPruneRowTests
{
    [Fact]
    public async Task A_prune_s_row_shows_its_schedule_and_the_keep_it_runs_with()
    {
        await using var harness = new DashboardHarness(extra: s => s.Configure<JobsOptions>(o => o.Prune["Job"].Keep = TimeSpan.FromDays(3)));
        foreach (var service in harness.Services.GetServices<IHostedService>().Where(s => s.GetType().Name.StartsWith("PruneSchedules", StringComparison.Ordinal)))
        {
            await service.StartAsync(TestContext.Current.CancellationToken);
        }

        using var scope = harness.Services.CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<ISystemPanelReader>().RecurringJobs(TestContext.Current.CancellationToken);

        Assert.Equal("daily at 03:00, keeps 3 days", rows.Single(r => r.Name == "Prune:Job").Schedule);
    }
}
