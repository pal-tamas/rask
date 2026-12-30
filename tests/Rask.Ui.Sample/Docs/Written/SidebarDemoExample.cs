namespace Parcels.Docs;

// shadcn's sidebar-demo: a block of its own page, /view/sidebar-demo.
public sealed partial class SidebarDemoExample : Component
{
    private sealed record Team(string Name, LucideIcon Logo, string Plan);

    private static readonly (string Title, LucideIcon Icon, string[] Items)[] Platform =
    [
        ("Playground", Lucide.SquareTerminal, ["History", "Starred", "Settings"]),
        ("Models", Lucide.Bot, ["Genesis", "Explorer", "Quantum"]),
        ("Documentation", Lucide.BookOpen, ["Introduction", "Get Started", "Tutorials", "Changelog"]),
        ("Settings", Lucide.Settings2, ["General", "Team", "Billing", "Limits"]),
    ];

    private static readonly (string Name, LucideIcon Icon)[] Projects =
        [("Design Engineering", Lucide.Frame), ("Sales & Marketing", Lucide.PieChart), ("Travel", Lucide.Map)];

    private static readonly Team[] Teams =
        [new("Acme Inc", Lucide.GalleryVerticalEnd, "Enterprise"), new("Acme Corp.", Lucide.AudioWaveform, "Startup"), new("Evil Corp.", Lucide.Command, "Free")];

    private Team _team = Teams[0];

    protected override Component? Render() =>
        Ui.SidebarProvider[
            Ui.Sidebar.Collapsible(Ui.SidebarCollapsible.Icon)[
                Ui.SidebarHeader[TeamSwitcher()],
                Ui.SidebarContent[NavMain(), NavProjects()],
                Ui.SidebarFooter[NavUser()],
                Ui.SidebarRail
            ],
            Ui.SidebarInset[
                Header.Class("flex h-16 shrink-0 items-center gap-2 transition-[width,height] ease-linear group-has-data-[collapsible=icon]/sidebar-wrapper:h-12")[
                    Div.Class("flex items-center gap-2 px-4")[Ui.SidebarTrigger.Class("-ml-1")]
                ]
            ]
        ];

    private Component TeamSwitcher() =>
        Ui.SidebarMenu[
            Ui.SidebarMenuItem[
                Ui.DropdownMenu[
                    Ui.DropdownMenuTrigger[
                        Ui.SidebarMenuButton.Lg[
                            Div.Class("flex aspect-square size-8 items-center justify-center rounded-lg bg-sidebar-primary text-sidebar-primary-foreground")[_team.Logo.Class("size-4")],
                            TwoLines(_team.Name, _team.Plan),
                            Lucide.ChevronsUpDown.Class("ml-auto")
                        ]
                    ],
                    Ui.DropdownMenuContent.Class("min-w-56 rounded-lg").Side(Ui.Side.Right).Align(Ui.Align.Start)[
                        Ui.DropdownMenuGroup[
                            Ui.DropdownMenuLabel.Class("text-xs text-muted-foreground")["Teams"],
                            Teams.Select((team, i) => Ui.DropdownMenuItem.Key(team.Name).Class("gap-2 p-2").OnClick(() => _team = team)[
                                Div.Class("flex size-6 items-center justify-center rounded-md border")[team.Logo.Class("size-3.5 shrink-0")],
                                team.Name,
                                Ui.DropdownMenuShortcut[$"⌘{i + 1}"]
                            ])
                        ],
                        Ui.DropdownMenuSeparator,
                        Ui.DropdownMenuItem.Class("gap-2 p-2")[
                            Div.Class("flex size-6 items-center justify-center rounded-md border bg-transparent")[Lucide.Plus.Class("size-4")],
                            Div.Class("font-medium text-muted-foreground")["Add team"]
                        ]
                    ]
                ]
            ]
        ];

    private static Component NavMain() =>
        Ui.SidebarGroup[
            Ui.SidebarGroupLabel["Platform"],
            Ui.SidebarMenu[
                Platform.Select((item, i) => Ui.Collapsible.Key(item.Title).Open(i == 0).Class("group/collapsible")[
                    Ui.SidebarMenuItem[
                        Ui.CollapsibleTrigger[
                            Ui.SidebarMenuButton.Tooltip(item.Title)[
                                item.Icon,
                                Span[item.Title],
                                Lucide.ChevronRight.Class("ml-auto transition-transform duration-200 group-data-open/collapsible:rotate-90")
                            ]
                        ],
                        Ui.CollapsibleContent[
                            Ui.SidebarMenuSub[
                                item.Items.Select(sub => Ui.SidebarMenuSubItem.Key(sub)[Ui.SidebarMenuSubButton.Href("#")[Span[sub]]])
                            ]
                        ]
                    ]
                ])
            ]
        ];

    private static Component NavProjects() =>
        Ui.SidebarGroup.Class("group-data-[collapsible=icon]:hidden")[
            Ui.SidebarGroupLabel["Projects"],
            Ui.SidebarMenu[
                Projects.Select(item => Ui.SidebarMenuItem.Key(item.Name)[
                    Ui.SidebarMenuButton.Href("#")[item.Icon, Span[item.Name]],
                    Ui.DropdownMenu[
                        Ui.DropdownMenuTrigger[Ui.SidebarMenuAction.ShowOnHover().Aria("label", "More of " + item.Name)[Lucide.Ellipsis]],
                        Ui.DropdownMenuContent.Class("w-48 rounded-lg").Side(Ui.Side.Right).Align(Ui.Align.Start)[
                            Ui.DropdownMenuItem[Lucide.Folder.Class("text-muted-foreground"), Span["View Project"]],
                            Ui.DropdownMenuItem[Lucide.Forward.Class("text-muted-foreground"), Span["Share Project"]],
                            Ui.DropdownMenuSeparator,
                            Ui.DropdownMenuItem[Lucide.Trash2.Class("text-muted-foreground"), Span["Delete Project"]]
                        ]
                    ]
                ]),
                Ui.SidebarMenuItem[
                    Ui.SidebarMenuButton.Class("text-sidebar-foreground/70")[Lucide.Ellipsis.Class("text-sidebar-foreground/70"), Span["More"]]
                ]
            ]
        ];

    private static Component NavUser() =>
        Ui.SidebarMenu[
            Ui.SidebarMenuItem[
                Ui.DropdownMenu[
                    Ui.DropdownMenuTrigger[
                        Ui.SidebarMenuButton.Lg[User(), Lucide.ChevronsUpDown.Class("ml-auto size-4")]
                    ],
                    Ui.DropdownMenuContent.Class("min-w-56 rounded-lg").Side(Ui.Side.Right).Align(Ui.Align.End)[
                        Ui.DropdownMenuLabel.Class("p-0 font-normal")[Div.Class("flex items-center gap-2 px-1 py-1.5 text-left text-sm")[User()]],
                        Ui.DropdownMenuSeparator,
                        Ui.DropdownMenuItem[Lucide.Sparkles, "Upgrade to Pro"],
                        Ui.DropdownMenuSeparator,
                        Ui.DropdownMenuGroup[
                            Ui.DropdownMenuItem[Lucide.BadgeCheck, "Account"],
                            Ui.DropdownMenuItem[Lucide.CreditCard, "Billing"],
                            Ui.DropdownMenuItem[Lucide.Bell, "Notifications"]
                        ],
                        Ui.DropdownMenuSeparator,
                        Ui.DropdownMenuItem[Lucide.LogOut, "Log out"]
                    ]
                ]
            ]
        ];

    private static Component User() =>
        (Component)([
            Ui.Avatar.Class("h-8 w-8 rounded-lg")[Ui.AvatarFallback.Class("rounded-lg")["CN"]],
            TwoLines("shadcn", "m@example.com")
        ]);

    private static Component TwoLines(string first, string second) =>
        Div.Class("grid flex-1 text-left text-sm leading-tight")[
            Span.Class("truncate font-medium")[first],
            Span.Class("truncate text-xs")[second]
        ];
}
