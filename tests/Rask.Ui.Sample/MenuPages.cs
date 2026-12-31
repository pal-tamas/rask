namespace Parcels;

/// <summary>An app's layout: the menu beside its pages, a sheet over them on a phone.</summary>
[Route("/menu")]
public sealed partial class MenuLayout : Component
{
    protected override Component? Render() =>
        Ui.SidebarProvider[
            Ui.Sidebar.Collapsible(Ui.SidebarCollapsible.Icon)[
                Ui.SidebarContent[
                    Ui.SidebarGroup[
                        Ui.SidebarGroupLabel["Parcels"],
                        Ui.SidebarMenu[
                            Ui.SidebarMenuItem[Ui.SidebarMenuButton.Href(Routes.MenuInPage()).Tooltip("Coming in")[Lucide.ArrowDown, Span["Coming in"]]],
                            Ui.SidebarMenuItem[Ui.SidebarMenuButton.Href(Routes.MenuOutPage()).Tooltip("Going out")[Lucide.ArrowUp, Span["Going out"]]],
                            Ui.SidebarMenuItem[Ui.SidebarMenuButton.Href(Routes.HomePage()).Tooltip("Start")[Lucide.ArrowRight, Span["Start"]]]
                        ]
                    ]
                ]
            ],
            Ui.SidebarInset[Ui.SidebarTrigger, Outlet]
        ];
}

[Route("in")]
[ParentRoute(typeof(MenuLayout))]
public sealed partial class MenuInPage : Component
{
    protected override Component? Render() => H1["Coming in"];
}

[Route("out")]
[ParentRoute(typeof(MenuLayout))]
public sealed partial class MenuOutPage : Component
{
    protected override Component? Render() => H1["Going out"];
}

/// <summary>Every way a sidebar stands beside its page, for the pictures and the computed styles.</summary>
[Route("/sidebars")]
public sealed partial class SidebarsPage : Component
{
    protected override Component? Render() =>
        Main[
            Provider(Ui.Sidebar.Floating.Collapsible(Ui.SidebarCollapsible.Icon)[Rows()]),
            Provider(Ui.Sidebar.Inset[Rows()]),
            Provider(Ui.Sidebar.Side(Ui.SidebarSide.Right)[Rows()]),
            Provider(Ui.Sidebar.Collapsible(Ui.SidebarCollapsible.None)[Rows()])
        ];

    private static Component Provider(Component sidebar) => Ui.SidebarProvider.Open(false)[sidebar, Ui.SidebarInset[Ui.SidebarTrigger, P["The page"]]];

    private static Component Rows() =>
        Ui.SidebarContent[Ui.SidebarGroup[Ui.SidebarGroupLabel["Parcels"], Ui.SidebarMenu[Ui.SidebarMenuItem[Ui.SidebarMenuButton[Lucide.ArrowDown, Span["Coming in"]]]]]];
}
