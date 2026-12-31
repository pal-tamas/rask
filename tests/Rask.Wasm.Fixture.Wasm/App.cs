using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests;

namespace Rask.Wasm.Fixture.Wasm;

public sealed partial class App : Component
{
    protected override Component? HeadAssets => [
        Title["Rask.Wasm fixture"],
        Meta.Charset("utf-8"),
    ];

    protected override Component? Render() => Main[Router];
}

/// <summary>
///     A page anybody may open: who it is drawn for, and what the last call to the host's API answered. Public on
///     purpose — a tab whose sign-in ended goes to the sign-in page from any page, not only from one that needs it.
/// </summary>
[Route("/desk")]
public sealed partial class DeskPage(IUserProvider users, HttpClient http, IAuthSignIn auth) : Component
{
    private string _note = "none";

    protected override Component? Render() =>
    [
        P.Id("who")[$"who={users.Current.Identity?.Name ?? "nobody"}"],
        P.Id("note")[$"note={_note}"],
        Button.Id("act").OnClick(Act)["act"],
        Button.Id("sign-out").OnClick(() => auth.SignOut("/desk"))["sign out"]
    ];

    private async Task Act()
    {
        try
        {
            _note = await http.GetStringAsync(new Uri("api/note", UriKind.Relative));
        }
        catch (HttpRequestException ex)
        {
            _note = $"refused {(int?)ex.StatusCode}";
        }
    }
}

[Route("/login")]
public sealed partial class SignInPage : Component
{
    protected override Component? Render() => P.Id("sign-in-page")["sign in here"];
}

/// <summary>The measured virtual lists the Server host draws too (<c>VirtualListPage</c>), drawn by the browser host.</summary>
[Route("/virtual")]
public sealed partial class VirtualPage : Component
{
    protected override Component? Render() => VirtualListPage;
}

/// <summary>The image that is none, which the Server host draws too (<c>EarlyImagePage</c>).</summary>
[Route("/early-image")]
public sealed partial class EarlyPage : Component
{
    protected override Component? Render() => EarlyImagePage;
}

/// <summary>A toast whose button runs a handler of the page, which the Server host draws too (<c>ToastActionPage</c>).</summary>
[Route("/toast-action")]
public sealed partial class ToastPage : Component
{
    protected override Component? Render() => ToastActionPage;
}

/// <summary>Lists whose rows are deleted with the keyboard, which the Server host draws too (<c>DeletedRowPage</c>).</summary>
[Route("/deleted-row")]
public sealed partial class RowsPage : Component
{
    protected override Component? Render() => DeletedRowPage;
}

/// <summary>One of <c>Rask.Ui</c>'s icons: the publish keeps this one of all of Lucide's (<c>TrimmedIconsTests</c>).</summary>
[Route("/icon")]
public sealed partial class IconPage : Component
{
    protected override Component? Render() => P.Id("icon")[Lucide.FerrisWheel];
}

/// <summary>Two peers that talk over WebRTC, which the Server host draws too (<c>PeersPage</c>).</summary>
[Route("/peers")]
public sealed partial class TalkPage : Component
{
    protected override Component? Render() => PeersPage;
}
