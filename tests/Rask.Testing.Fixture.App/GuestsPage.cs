using Rask.Core;
using Rask.Core.Routing;

namespace Rask.Testing.Fixture.App;

using Ui = Rask.Old.Ui;

/// <summary>
///     The guestbook as a list and a form — a row's ⋯ that deletes after asking, a listbox by its label and one by its bound member, a row's own grouped menu, a checkbox, a field that must be
///     filled — for Rask.Testing.Playwright's journey helpers to drive (GuestbookJourneyTests).
/// </summary>
[Route("/guests")]
public sealed partial class GuestsPage(Guestbook guestbook) : Component
{
    private Guest _guest = new();
    private string _said = "";

    protected override Component? Render() =>
        Div[
            Ui.Confirm,
            H1["Guests"],
            Ui.Table.Id("guests")[
                Ui.TableColumns[Ui.TableColumn["Name"], Ui.TableColumn["Greet"], Ui.TableColumn.RowMenu],
                Ui.TableRows[
                    guestbook.Names.Select(name => Ui.TableRow.Key(name)[
                        Ui.TableCell[name],
                        Ui.TableCell[Greeting(name)],
                        Ui.RowActions.Key(name).Remove(() => Leave(name), "Remove guest", $"Remove {name}?")
                    ])
                ]
            ],
            Form.Model(_guest).OnSubmit(Sign).Class("grid gap-4 max-w-sm")[
                Ui.Input.Bind(() => _guest.Name).Label("Name").Validate(Filled),
                Ui.Select.Bind(() => _guest.Colour).Listbox.Searchable().Label("Colour").Placeholder("Choose a colour")[
                    Ui.SelectOption["Red"],
                    Ui.SelectOption["Dark green"],
                    Ui.SelectOption["Green"]
                ],
                Ui.Select.Bind(() => _guest.Seat).Listbox.Placeholder("Choose a seat")[
                    Ui.SelectOption["Window"],
                    Ui.SelectOption["Aisle"]
                ],
                Ui.Checkbox.Bind(() => _guest.Agreed).Label("Agreed"),
                Ui.Button.Submit.Primary["Sign"]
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
        Ui.Dropdown.Key("greet-" + name).Bottom.End[
            Ui.Button.Ghost.Sm.Icon(Ui.IconName.HandRaised).Aria("label", "Greet " + name),
            Ui.Menu[
                Ui.MenuGroup.Key("say-" + name).Heading("Say")[
                    Ui.MenuItem.Key("wave-" + name).OnClick(() => { _said = $"{name} waved."; })["Wave"]
                ]
            ]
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
