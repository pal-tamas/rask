using Rask.Core.Routing;

namespace Rask.Site.Features.UiDocs;

/// <summary>The app layout demo's page beneath its list: one driver, its name its own trail's last step.</summary>
[Route("drivers/{Id}")]
[ParentRoute(typeof(Examples.AppFrameExample))]
public sealed partial class AppFrameDriverDemoPage : Component
{
    /// <summary>Which driver.</summary>
    public string Id { get; set; } = "";

    private AppFrameDemoDriver? Driver => AppFrameDemoDrivers.All.FirstOrDefault(driver => string.Equals(driver.Id, Id, StringComparison.Ordinal));

    /// <inheritdoc />
    protected override string? PageTitle => Driver?.Name;

    /// <inheritdoc />
    protected override Component? Render() =>
        Driver is { } driver ? Details(driver) : Ui.NotFound.Home(Routes.AppFrameHomeDemoPage());

    private static Component Details(AppFrameDemoDriver driver) =>
        Div.Key("driver").Class("space-y-4")[
            // The page's own trail, as in Flux: its list step leads back to the list as the reader left it.
            Ui.Breadcrumbs[
                Ui.BreadcrumbsItem.Href(Routes.AppFrameHomeDemoPage())["Home"],
                Ui.BreadcrumbsItem.Href(Routes.AppFrameDriversDemoPage().AsLeft())["Drivers"],
                Ui.BreadcrumbsItem[driver.Name]
            ],
            Ui.Heading.Level(1).Xl[driver.Name],
            Ui.Text["Licence " + driver.Licence],
            driver.Active ? Ui.Badge.Color(Ui.Color.Lime)["Driving this week"] : null,
            // Back to the list as the reader left it: the tab they were on, kept in its address.
            Div[Ui.Button.Ghost.Href(Routes.AppFrameDriversDemoPage().AsLeft()).Attributes(("data-testid", "af-back"))["Back to drivers"]]
        ];
}
