using Microsoft.AspNetCore.Authorization;
using Rask.Core;
using Rask.Core.Routing;

namespace Rask.Testing.Fixture.App;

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
