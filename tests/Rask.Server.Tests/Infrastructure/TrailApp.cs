using Rask.Core;
using Rask.Core.Routing;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.Tests.Infrastructure;

/// <summary>
///     A layout whose breadcrumb names the list as plain words on the list's own page and as a link back to it
///     on the form's: one KEYED item whose inner element is a <c>div</c> on one page and an <c>a</c> on the
///     other, in the header, while the page in the outlet changes too — two changes of shape in one navigation,
///     far apart, with a menu of eighty-four links between them that does not change at all.
/// </summary>
public sealed partial class TrailApp : Component
{
    protected override Component? HeadAssets => [Meta.Charset("utf-8"), Markup.Title["Trail"]];

    protected override Component? Render() => Router;
}

[Route("/trail")]
public sealed partial class TrailLayout(RouteState route) : Component
{
    protected override Component? HeadAssets => Title[route.Title is { } title ? title + " | Trail" : "Trail"];

    protected override Component? Render() =>
        Div.Id("layout")[
            Ui.SidebarProvider[
                Ui.Sidebar[
                    Ui.SidebarContent[Ui.SidebarMenu[
                        Enumerable.Range(1, 84).Select(n => (Component)Ui.SidebarMenuItem.Key(n)[Ui.SidebarMenuButton.Href($"/trail/menu/{n}")[$"Menu {n}"]]).ToArray()
                    ]]
                ],
                Ui.SidebarInset[
                    Header[
                        Input.Value("").Name("search").Id("search"),
                        Ui.Breadcrumb[Ui.BreadcrumbList[
                            Ui.BreadcrumbItem.Key("home")[Ui.BreadcrumbLink.Href(Routes.TrailListPage())[Lucide.House]],
                            route.Title == TrailNewPage.Name
                                ? Ui.BreadcrumbItem.Key("list")[Ui.BreadcrumbLink.Href(Routes.TrailListPage())[TrailListPage.Name]]
                                : Ui.BreadcrumbItem.Key("list")[Ui.BreadcrumbPage[TrailListPage.Name]],
                            route.Title == TrailNewPage.Name ? Ui.BreadcrumbItem.Key("here")[Ui.BreadcrumbPage[TrailNewPage.Name]] : null
                        ]]
                    ],
                    Div[Outlet]
                ]
            ]
        ];
}

[Route("orders")]
[ParentRoute(typeof(TrailLayout))]
public sealed partial class TrailListPage : Component
{
    internal const string Name = "Orders";

    protected override string? PageTitle => Name;

    protected override Component? Render() =>
    [
        Div.Class("mb-6")[H1[Name], Ui.Button.Href(Routes.TrailNewPage())["New order"]],
        P.Id("rows")["Three orders."],
    ];
}

[Route("orders/new")]
[ParentRoute(typeof(TrailLayout))]
public sealed partial class TrailNewPage : Component
{
    internal const string Name = "New order";

    protected override string? PageTitle => Name;

    protected override Component? Render() =>
    [
        H1.Class("mb-6")[Name],
        Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Value("")],
        Ui.Button.Id("save").OnClick(static () => { })["Save"],
    ];
}
