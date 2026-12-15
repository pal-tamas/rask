using Rask.Core.Routing;

namespace Rask.Site.Features.UiDocs.Examples;

// An app's layout, whole, written out of Flux's sidebar layout: the route its pages nest under. The sidebar holds the
// brand, the menu and who is signed in, whose menu signs out; a phone gets a header with the menu's toggle and the same
// profile; the main holds the page — the Outlet — with its own breadcrumbs. Ui.Toast, Ui.ConfirmLeave and Ui.Confirm are
// placed once, here, for every page.
[Route("demo/app-frame")]
public sealed partial class AppFrameExample : Component
{
    protected override Component? HeadAssets => UiLayoutDemo.Meta("App layout", UiDocsCatalog.AppFrame);

    // The wrapper stands in for the app's <body> (its Shell's min-h-screen bg-white dark:bg-zinc-800): the layout's grid.
    protected override Component? Render() =>
        Div.Class("min-h-screen bg-white antialiased dark:bg-zinc-800")[
            Ui.Sidebar.Sticky(true).Collapsible(Ui.SidebarCollapsible.Mobile)
                .Class("border-e border-zinc-200 bg-zinc-50 dark:border-zinc-700 dark:bg-zinc-900")[
                Ui.SidebarHeader[
                    Ui.SidebarBrand.Name("Acme Fuels").Logo("/img/rask-mark.svg").Href(Routes.AppFrameHomeDemoPage()),
                    Ui.SidebarCollapse.Class("lg:hidden")
                ],
                Ui.SidebarNav[
                    Ui.SidebarItem.Key("home").Icon(Ui.IconName.Home).Href(Routes.AppFrameHomeDemoPage())["Home"],
                    Ui.SidebarItem.Key("drivers").Icon(Ui.IconName.Identification).Href(Routes.AppFrameDriversDemoPage())["Drivers"],
                    Ui.SidebarGroup.Key("fleet").Expandable(true).Icon(Ui.IconName.Truck).Heading("Fleet")[
                        Ui.SidebarItem.Key("vehicles").Icon(Ui.IconName.Truck).Href(Routes.AppFrameVehiclesDemoPage())["Vehicles"]
                    ]
                ],
                Ui.SidebarSpacer,
                Ui.Dropdown.Position(Ui.DropdownPosition.Top).Align(Ui.DropdownAlign.Start).Class("flex max-lg:hidden")[
                    Ui.SidebarProfile.Name("Mara Lind"),
                    Account("sidebar-sign-out")
                ]
            ],
            Ui.Header.Class("border-b border-zinc-200 bg-white lg:hidden dark:border-zinc-700 dark:bg-zinc-900")[
                Ui.SidebarToggle.Inset(Ui.Position.Left),
                Ui.Spacer,
                Ui.Dropdown.Position(Ui.DropdownPosition.Top).Align(Ui.DropdownAlign.End)[
                    Ui.Profile.Initials("ML"),
                    Account("header-sign-out")
                ]
            ],
            Ui.Main[Outlet],
            Ui.Toast,
            Ui.ConfirmLeave,
            Ui.Confirm
        ];

    // In an app with Rask.Auth the item runs User.SignOut(): one press, and the reader lands on the sign-in page. This
    // demo keeps no accounts, so it goes back to the page the demo is on. The sidebar and the phone's header each draw
    // the menu, so each names its item with a key of its own.
    private static Component Account(string key) =>
        Ui.Menu[
            Ui.MenuItem.Key(key).Icon(Ui.IconName.ArrowRightStartOnRectangle)
                .OnClick(() => Go.To(Routes.UiAppFramePage()))["Sign out"]
        ];
}
