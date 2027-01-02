namespace Parcels;

/// <summary>Four rows, each with a menu of its own, a press that renders the page, and a press that deletes the first row.</summary>
[Route("/menu-rows")]
public sealed partial class MenuRowsPage : Component
{
    private readonly List<string> _rows = ["Alpha", "Beta", "Gamma", "Delta"];
    private int _ticks;
    private int _dropped;
    private string _picked = "nothing";

    protected override Component? Render() =>
    [
        Ui.Button.Id("tick").OnClick(() => _ticks++)[$"Ticked {_ticks}"],
        Ui.Button.Id("drop").OnClick(() => { _rows.RemoveAt(0); _dropped++; })[$"Dropped {_dropped}"],
        P.Id("picked")[$"picked {_picked}"],
        Div[_rows.Select(row => Div.Key(row).Class("flex items-center gap-4 p-2")[
            Span[row],
            Ui.DropdownMenu[
                Ui.DropdownMenuTrigger[Ui.Button.Outline.Id("menu-" + row)["Actions " + row]],
                Ui.DropdownMenuContent[
                    Ui.DropdownMenuItem.OnClick(() => _picked = "open " + row)["Open"],
                    Ui.DropdownMenuItem.OnClick(() => _picked = "rename " + row)["Rename"],
                    Ui.DropdownMenuItem["Copy"]
                ]
            ]
        ])]
    ];
}

/// <summary>A row of a list whose menu button wears a tooltip.</summary>
[Route("/tooltip-menu")]
public sealed partial class TooltipMenuPage : Component
{
    private int _picked;

    protected override Component? Render() =>
        Div.Class("p-4")[
            Ui.Button.Id("before")["Before"],
            P.Id("picked")["Picked " + _picked],
            Div.Class("flex items-center gap-4 p-2")[
                Span["Beszállító 1"],
                Ui.DropdownMenu[
                    Ui.Tooltip[
                        Ui.TooltipTrigger[Ui.DropdownMenuTrigger[Ui.Button.Ghost.IconSm.Id("actions-1").Aria("label", "Actions")["⋯"]]],
                        Ui.TooltipContent["Actions"]
                    ],
                    Ui.DropdownMenuContent[
                        Ui.DropdownMenuItem.OnClick(() => _picked++)["Edit"],
                        Ui.DropdownMenuItem["Remove"]
                    ]
                ]
            ]
        ];
}

/// <summary>A list wider than a phone: a field, a tick and a menu button in every row.</summary>
[Route("/ring-list")]
public sealed partial class RingListPage : Component
{
    protected override Component? Render() =>
        Div.Class("p-4")[
            Ui.Button.Id("before")["Before"],
            Ui.Table.Class("min-w-[40rem]")[
                Ui.TableHeader[Ui.TableRow[Ui.TableHead["Quantity"], Ui.TableHead["Picked"], Ui.TableHead["Actions"]]],
                Ui.TableBody[new[] { 1, 2, 3 }.Select(id => Ui.TableRow.Key(id)[
                    Ui.TableCell[Ui.Input.Value((id * 10).ToString(System.Globalization.CultureInfo.InvariantCulture)).Id("qty-" + id)],
                    Ui.TableCell[Ui.Checkbox.Id("pick-" + id).Aria("label", "Pick " + id)],
                    Ui.TableCell[
                        Ui.DropdownMenu[
                            Ui.DropdownMenuTrigger[Ui.Button.Ghost.IconSm.Id("more-" + id).Aria("label", "Actions " + id)["⋯"]],
                            Ui.DropdownMenuContent[Ui.DropdownMenuItem["Edit"]]
                        ]
                    ]
                ])]
            ]
        ];
}

/// <summary>Twenty-four rows, each with a menu of forty-three actions in three groups.</summary>
[Route("/tall-menus")]
public sealed partial class TallMenusPage : Component
{
    protected override Component? Render() =>
        Div.Class("p-4")[Enumerable.Range(1, 24).Select(id => Div.Key(id).Class("flex h-12 items-center justify-between")[
            Span["Row " + id],
            Ui.DropdownMenu[
                Ui.DropdownMenuTrigger[Ui.Button.Outline.Id("menu-" + id)["⋯"]],
                Ui.DropdownMenuContent[
                    Ui.DropdownMenuGroup[Ui.DropdownMenuLabel["Download"], Enumerable.Range(1, 30).Select(i => Ui.DropdownMenuItem.Key("ask" + i)["Query " + i])],
                    Ui.DropdownMenuSeparator,
                    Ui.DropdownMenuGroup[Ui.DropdownMenuLabel["Upload"], Enumerable.Range(1, 4).Select(i => Ui.DropdownMenuItem.Key("tell" + i)["Upload " + i])],
                    Ui.DropdownMenuSeparator,
                    Ui.DropdownMenuItem["Stop"],
                    Ui.DropdownMenuItem["Cancel"],
                    Ui.DropdownMenuItem["Retry"]
                ]
            ]
        ])];
}

/// <summary>A sheet holding a table whose first column is a field, at the scroll frame's very edge.</summary>
[Route("/ring-sheet")]
public sealed partial class RingSheetPage : Component
{
    protected override Component? Render() =>
        Ui.Sheet[
            Ui.SheetTrigger[Ui.Button.Id("open")["Open"]],
            Ui.SheetContent[
                Ui.SheetHeader[Ui.SheetTitle["Lines"], Ui.SheetDescription["Quantities per shelf."]],
                Ui.Table[
                    Ui.TableHeader[Ui.TableRow[Ui.TableHead["Quantity"], Ui.TableHead["Shelf"]]],
                    Ui.TableBody[new[] { 1, 2, 3 }.Select(id => Ui.TableRow.Key(id)[
                        Ui.TableCell[Ui.Input.Value((id * 10).ToString(System.Globalization.CultureInfo.InvariantCulture)).Id("qty-" + id)],
                        Ui.TableCell["Shelf " + id]
                    ])]
                ],
                Ui.SheetFooter[Ui.Button.Id("save")["Save"]]
            ]
        ];
}
