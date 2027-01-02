using Rask.Dashboard.Panels;

namespace Rask.Dashboard.Pages;

using Ui = Rask.Old.Ui;

/// <summary>
/// The batteries that report whether they are configured: each one's name, and <c>configured</c> or
/// <c>not configured</c> with the setting it waits on.
/// </summary>
/// <remarks>Absent when nothing reports, as on a host wired by hand.</remarks>
internal sealed partial class BatteriesCard(IEnumerable<BatteryStatus> batteries) : Component
{
    /// <inheritdoc />
    protected override Component? Render()
    {
        var listed = batteries.OrderBy(b => b.Battery, StringComparer.Ordinal).ToList();
        if (listed.Count == 0)
        {
            return null;
        }

        return Ui.Card.Key("batteries")[Ui.CardHeader[Ui.CardHeading.Level(2)["Batteries"]], Ui.CardBody[
            DashboardFacts[
                listed.Select(b => DashboardFact
                    .Key(b.Battery)
                    .Label(b.Battery)
                    .Value(b.Missing is { } missing ? $"not configured — {missing}" : "configured")
                    .Warning(!b.Configured))
            ]
        ]];
    }
}
