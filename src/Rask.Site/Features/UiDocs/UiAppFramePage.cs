using Rask.Core.Routing;

namespace Rask.Site.Features.UiDocs;

/// <summary>
///     An app's whole layout, written out of Flux's sidebar layout: the recipe an app on the kit starts from, its demo
///     with its code.
/// </summary>
/// <remarks>
///     A layout is a whole document — the sidebar's states are page-wide ids and its pages nest under it — so the demo is
///     an app of its own. The address keeps its old name, <c>app-frame</c>, so links to the page still land.
/// </remarks>
[Route("app-frame")]
[ParentRoute(typeof(UiDocsLayout))]
public sealed partial class UiAppFramePage : Component
{
    /// <inheritdoc />
    protected override Component? HeadAssets => UiDocsCatalog.AppFrame.Meta();

    /// <inheritdoc />
    protected override Component? Render() =>
        UiComponentDoc
            .Entry(UiDocsCatalog.AppFrame)
            .Lead("An application's layout out of Flux's parts, as Flux's sidebar layout lays them out: the menu in the "
                  + "sidebar, who is signed in at its foot with a menu that signs out in one press, a header for a phone, and "
                  + "each page in the main with its own breadcrumbs.")
            // A recipe of the Sidebar, Header, Dropdown, Menu and Breadcrumbs pages' parts: their references are there.
            .Api([])[
            UiDocsExample.Key("ui-app-frame").Heading("An app's layout").File("AppFrameExample.cs")
                .Demo(UiLayoutPreview.Demo(Routes.AppFrameHomeDemoPage()).Title("An app laid out of Flux's parts")).Testid("ui-app-frame")
                .Blurb("The layout is the route its pages nest under; Outlet is where each page goes. Open Drivers, choose "
                       + "Active, then a driver: the driver's breadcrumbs lead back to the list still filtered. On a phone the "
                       + "menu slides in from the header's toggle.")
                .After([
                    "Sign out is an ordinary menu item: `Ui.MenuItem.OnClick(() => User.SignOut())[\"Sign out\"]`. One press "
                    + "ends the session at once and lands on the sign-in page, on the server and in WebAssembly alike.",
                    "Breadcrumbs are the page's own, as in Flux: `Ui.Breadcrumbs` at the top of the page. A step back to a "
                    + "list written `Routes.DriversPage().AsLeft()` keeps its filters, sort and page as the reader left them, "
                    + "as a form's `Ui.FormButtons` Cancel does.",
                    "A row is lit while its page is shown (`.Current(…)` lights it by hand, for a page beneath it).",
                    "`Ui.Toast`, `Ui.ConfirmLeave` and `Ui.Confirm` are placed once, in the layout beside the `Outlet`: "
                    + "every page's toast, unsaved-changes question and confirmation then asks there.",
                    "The look is the kit's: the accent is the app's theme (`--color-accent` in its stylesheet).",
                ])
        ];
}
