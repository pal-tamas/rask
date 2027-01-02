using Microsoft.AspNetCore.Authorization;
using Rask.Core;
using Rask.Core.Routing;

namespace Rask.Testing.Fixture.App;

using Ui = Rask.Old.Ui;

/// <summary>Something only this app's Program.cs registers — a page shows it only if the app's own services are in play.</summary>
public sealed record Greeting(string Text);

public sealed partial class App : Component
{
    // This app has no Tailwind build, so nothing resets its document (box-sizing, margins): it is drawn with the kit alone,
    // which gives such a document its reset by this attribute. Without it a padded w-full input is wider than its box.
    protected override Component? HeadAssets =>
    [
        Meta.Charset("utf-8"),
        Meta.Name("viewport").Content("width=device-width, initial-scale=1"),
    ];

    protected override Component Shell(Component head, Component body) =>
        Html.Lang(HtmlLang).Dir(HtmlDir).Attributes((UiStylesheet.DocumentAttribute, ""))[
            head,
            Body[body]
        ];

    protected override Component? Render() => Router;
}

/// <summary>The app's own state, one per app: what a test sets before its visit, the page it visits reads.</summary>
public sealed class Guestbook
{
    public List<string> Names { get; } = [];
}

[Route("/")]
public sealed partial class HomePage(Greeting greeting, Guestbook guestbook) : Component
{
    protected override Component? Render() =>
        [H1[greeting.Text], P[$"{guestbook.Names.Count} signed the guestbook"]];
}

[Route("/admin")]
[Authorize(Roles = "Admin")]
public sealed partial class AdminPage : Component
{
    protected override Component? Render() => H1["Only admins"];
}

[Route("/save")]
public sealed partial class SavePage : Component
{
    protected override Component? Render() => Button.Type(ButtonType.Button).OnClick(() => Toast.Success("Saved"))["Save"];
}

/// <summary>A page wider than a phone: a walk at phone width must name the table that does not fit.</summary>
[Route("/wide")]
public sealed partial class WidePage : Component
{
    protected override Component? Render() => Table.Id("orders").Style("width: 900px")[Tr[Td["Too wide for a phone"]]];
}

[Route("/login")]
public sealed partial class LoginPage : Component
{
    protected override Component? Render() => H1["Sign in"];
}

/// <summary>
///     A roster whose rows arrive a moment after the page — a skeleton table meanwhile — and a dialog holding a table of its
///     own, for <c>page.Rows</c> to wait on and read (GuestbookJourneyTests).
/// </summary>
[Route("/roster")]
public sealed partial class RosterPage : Component
{
    private static readonly TimeSpan Slow = TimeSpan.FromSeconds(1.5);
    private string[]? _rows;
    private bool _open;

    protected override Component? Render() =>
        Div[
            H1["Roster"],
            Ui.Button.OnClick(Reload)["Reload"],
            Ui.Button.OnClick(() => _open = true)["Staff"],
            Ui.Table.Id("roster").Loading(_rows is null)[
                Ui.TableColumns[Ui.TableColumn["Name"], Ui.TableColumn["Role"]],
                Ui.TableRows[
                    (_rows ?? []).Select(name => Ui.TableRow.Key(name)[Ui.TableCell[name], Ui.TableCell["Guest"]])
                ]
            ],
            Ui.Dialog.Name("staff").Open(_open).OnClose(CloseStaff)[
                Ui.Table.Id("staff")[
                    Ui.TableColumns[Ui.TableColumn["Name"], Ui.TableColumn["Role"]],
                    Ui.TableRows[
                        Ui.TableRow.Key("cook")[Ui.TableCell["Cook"], Ui.TableCell["Kitchen"]],
                        Ui.TableRow.Key("host")[Ui.TableCell["Host"], Ui.TableCell["Door"]]
                    ]
                ]
            ]
        ];

    protected override async Task OnFirstRender() => await Load();

    private void CloseStaff() => _open = false;

    private async Task Reload()
    {
        _rows = null;
        StateHasChanged();
        await Load();
    }

    private async Task Load()
    {
        await Task.Delay(Slow);
        _rows = ["Ann", "Bob"];
        StateHasChanged();
    }
}
