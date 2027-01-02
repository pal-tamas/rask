using Microsoft.Extensions.DependencyInjection;
using Rask.Dashboard.Pages;
using Rask.Dashboard.Panels;
using Rask.Testing;

namespace Rask.Dashboard.Tests;

/// <summary>
/// The Batteries card: a battery that is always on but waits on a setting — an SMTP server, a VAPID pair — is listed as
/// not configured, naming the setting, so a fresh clone that starts is not mistaken for one that is set up.
/// </summary>
public sealed class SystemPageBatteriesTests
{
    [Fact]
    public async Task A_battery_waiting_on_a_setting_is_listed_as_not_configured_naming_it()
    {
        await using var harness = Harness(
            new BatteryStatus("Push", "no VAPID key pair; set Rask:Push:VapidKeys"),
            new BatteryStatus("Mail", null));

        var page = Shown(harness);
        var values = page.FindAll("dd").Select(d => d.TextContent.Trim()).ToList();

        Assert.Equal(["configured", "not configured — no VAPID key pair; set Rask:Push:VapidKeys"], values[^2..]);
    }

    [Fact]
    public async Task A_host_whose_batteries_report_nothing_shows_no_batteries_card()
    {
        await using var harness = Harness();

        var page = Rendered.Render(ActivatorUtilities.CreateInstance<SystemPage>(harness.Services), harness.Services);
        page.Shows("Database");

        Assert.DoesNotContain(page.FindAll("h2"), h => h.TextContent.Trim() == "Batteries");
    }

    private static DashboardHarness Harness(params BatteryStatus[] statuses) =>
        new(Batteries.None, extra: services =>
        {
            foreach (var status in statuses)
            {
                services.AddSingleton(status);
            }
        });

    private static Rendered Shown(DashboardHarness harness)
    {
        var page = Rendered.Render(ActivatorUtilities.CreateInstance<SystemPage>(harness.Services), harness.Services);
        page.Shows("Batteries");
        return page;
    }
}
