using Microsoft.AspNetCore.Authorization;
using Rask.Core;
using Rask.Core.Routing;

namespace Rask.Testing.Fixture.App;

/// <summary>Something only this app's Program.cs registers — a page shows it only if the app's own services are in play.</summary>
public sealed record Greeting(string Text);

public sealed partial class App : Component
{
    // This app has no Tailwind build, so nothing resets its document: without this a padded input is wider than its box.
    protected override Component? HeadAssets =>
    [
        Meta.Charset("utf-8"),
        Meta.Name("viewport").Content("width=device-width, initial-scale=1"),
        Style["*{box-sizing:border-box;margin:0}"],
    ];

    protected override Component? Render() => [Router, Ui.Toaster];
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
            Ui.Table.Id("roster")[
                Ui.TableHeader[Ui.TableRow[Ui.TableHead["Name"], Ui.TableHead["Role"]]],
                Ui.TableBody[
                    _rows is null
                        ? Enumerable.Range(0, 3).Select(n => Ui.TableRow.Key(n)[Ui.TableCell[Ui.Skeleton], Ui.TableCell[Ui.Skeleton]])
                        : _rows.Select(name => Ui.TableRow.Key(name)[Ui.TableCell[name], Ui.TableCell["Guest"]])
                ]
            ],
            Ui.Dialog.Open(_open).OnClose(CloseStaff)[
                Ui.DialogTitle["Staff"],
                Ui.Table.Id("staff")[
                    Ui.TableHeader[Ui.TableRow[Ui.TableHead["Name"], Ui.TableHead["Role"]]],
                    Ui.TableBody[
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
