using Rask.Core;
using Rask.Core.Routing;

namespace Rask.Testing.Fixture.App;

/// <summary>
///     The guestbook as a list and a form — a row's ⋯ that deletes after asking, a combobox by its label and a select by its bound member, a row's own grouped menu, a checkbox, a field that must be
///     filled — for Rask.Testing.Playwright's journey helpers to drive (GuestbookJourneyTests).
/// </summary>
[Route("/guests")]
public sealed partial class GuestsPage(Guestbook guestbook) : Component
{
    private Guest _guest = new();
    private string _said = "";

    protected override Component? Render() =>
        Div[
            H1["Guests"],
            Ui.Table.Id("guests")[
                Ui.TableHeader[Ui.TableRow[Ui.TableHead["Name"], Ui.TableHead["Greet"], Ui.TableHead]],
                Ui.TableBody[
                    guestbook.Names.Select(name => Ui.TableRow.Key(name)[
                        Ui.TableCell[name],
                        Ui.TableCell[Greeting(name)],
                        Ui.TableCell[More(name)]
                    ])
                ]
            ],
            Form.Model(_guest).OnSubmit(Sign).Class("grid gap-4 max-w-sm")[
                Ui.Field[Ui.FieldLabel["Name"], Ui.Input.Bind(() => _guest.Name).Validate(Filled)],
                Ui.Field[Ui.FieldLabel["Colour"], Ui.Combobox.Bind(() => _guest.Colour).Items(["Red", "Dark green", "Green"])],
                Ui.Select.Bind(() => _guest.Seat).Items(["Window", "Aisle"]),
                Ui.Field[Ui.Checkbox.Bind(() => _guest.Agreed), Ui.FieldLabel["Agreed"]],
                Ui.Button.Submit["Sign"]
            ],
            P.Id("said")[_said]
        ];

    private void Sign(Guest guest)
    {
        guestbook.Names.Add(guest.Name);
        _said = $"{guest.Name} signed in {guest.Colour} by the {guest.Seat}{(guest.Agreed ? ", agreed" : "")}.";
        _guest = new();
    }

    // A row's own grouped menu beside its ⋯, as a page draws one: its items keyed by the row.
    private Component Greeting(string name) =>
        Ui.DropdownMenu.Key("greet-" + name)[
            Ui.DropdownMenuTrigger[Ui.Button.Ghost.Sm.Aria("label", "Greet " + name)["Greet"]],
            Ui.DropdownMenuContent[
                Ui.DropdownMenuGroup.Key("say-" + name)[
                    Ui.DropdownMenuLabel["Say"],
                    Ui.DropdownMenuItem.Key("wave-" + name).OnClick(() => { _said = $"{name} waved."; })["Wave"]
                ]
            ]
        ];

    private Component More(string name) =>
        Ui.DropdownMenu.Key("more-" + name)[
            Ui.DropdownMenuTrigger[Ui.Button.Ghost.Sm.Aria("label", "More")["⋯"]],
            Ui.DropdownMenuContent[Ui.DropdownMenuItem.Key("remove").Confirm($"Remove {name}?", heading: "Remove guest").OnClick(() => Leave(name))["Remove"]]
        ];

    private void Leave(string name)
    {
        guestbook.Names.Remove(name);
        _said = $"{name} left.";
    }

    private static IEnumerable<string> Filled(string? value) => string.IsNullOrWhiteSpace(value) ? ["Fill this in."] : [];

    /// <summary>What the form signs: a name, a colour, and whether they agreed.</summary>
    public sealed class Guest
    {
        public string Name { get; set; } = "";

        public string Colour { get; set; } = "";

        public string Seat { get; set; } = "";

        public bool Agreed { get; set; }
    }
}

/// <summary>The guestbook as a file: <c>GET /guests.txt</c>, a name a line.</summary>
public static class GuestList
{
    /// <summary>Maps <c>/guests.txt</c>.</summary>
    public static void Map(IEndpointRouteBuilder endpoints) =>
        endpoints.MapGet("/guests.txt", (Guestbook guestbook) =>
            Results.File(System.Text.Encoding.UTF8.GetBytes(string.Join('\n', guestbook.Names)), "text/plain", "guests.txt"));
}
