namespace Rask.Site.Features.UiDocs.Examples;

// A row that can do a great deal: eighteen actions in named groups, taller than a phone. The menu is held to the room
// it has and scrolls inside, so every action is reachable — by a finger, a wheel or the arrow keys.
public sealed partial class RowActionsLongMenuExample : Component
{
    private static readonly string[] Printers =
    [
        "North yard", "South yard", "Depot 1", "Depot 2", "Harbour", "Airfield", "Quarry", "Farm east", "Farm west", "Washbay",
    ];

    private static readonly string[] Reads =
    [
        "Status", "Clock", "New labels", "Missing labels", "All labels", "Settings", "Paper level", "Last record",
        "Capabilities", "Stored labels",
    ];

    private static readonly string[] Writes = ["Set the clock", "Send the drivers", "Restart", "Rewind the counters"];

    private List<string> _printers = [.. Printers];
    private string? _asked;

    protected override Component? Render() =>
        Div.Class("grid gap-3")[
            Div.Class("flex items-center gap-3")[
                Ui.Button.Key("restore").Sm.OnClick(() => { _printers = [.. Printers]; _asked = null; })["Restore"],
                Ui.Text.Id("url-asked")[_asked ?? "Nothing asked yet."]
            ],
            Ui.Table.Id("url-printers")[
                Ui.TableColumns[
                    Ui.TableColumn["Printer"],
                    Ui.TableColumn.RowMenu
                ],
                Ui.TableRows[
                    _printers.Select(printer => Ui.TableRow.Key(printer)[
                        Ui.TableCell.Variant(Ui.TableCellVariant.Strong).Cut(printer),
                        Ui.RowActions.Key(printer)
                            .View(Routes.UiTablePage())
                            .Edit(Routes.UiFormButtonsPage())
                            .Remove(() => _printers.Remove(printer), "Delete printer", $"Delete {printer}?")[
                                Ui.MenuGroup.Heading("Read")[Reads.Select(what => Ui.MenuItem.Key($"{printer}/{what}").OnClick(() => { _asked = $"{printer}: {what}."; })[what])],
                                Ui.MenuGroup.Heading("Write")[Writes.Select(what => Ui.MenuItem.Key($"{printer}/{what}").OnClick(() => { _asked = $"{printer}: {what}."; })[what])],
                                Ui.MenuGroup[Ui.MenuItem.Danger.Icon(Ui.IconName.StopCircle).OnClick(() => { _asked = $"{printer}: stopped."; })["Stop"]]
                            ]
                    ])
                ]
            ]
        ];
}
