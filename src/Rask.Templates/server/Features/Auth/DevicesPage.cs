using Company.RaskServer.Features.Shared;
using Microsoft.AspNetCore.Authorization;

namespace Company.RaskServer.Features.Auth;

public sealed class PasskeyModel
{
    public string Name { get; set; } = "";
}

// Every device signed in to this account: one Session row each. Signing out the others deletes their rows, and
// each of those devices finds itself signed out on its next request. Passkeys live here too — they are the other
// thing a person keeps on a device, and taking one away is the same kind of decision.
[Authorize]
[Route("/devices")]
public sealed partial class DevicesPage(IUserProvider users, IWebAuthn webAuthn) : AuthPage
{
    private readonly PasskeyModel _passkey = new();
    private List<SessionRead> _sessions = [];
    private List<PasskeyRead> _passkeys = [];
    private bool _signedOutOthers;
    private bool _passkeysSupported;
    private AuthError _passkeyError;

    protected override string? PageTitle => "Your devices";

    protected override async Task OnMount() => await Load();

    // The support check is JavaScript, so it waits for a browser to exist: on the first render this page is HTML
    // on its way out, with nothing to ask.
    protected override async Task OnFirstRender()
    {
        _passkeysSupported = await webAuthn.IsSupported();
        StateHasChanged();
    }

    protected override Component? Content =>
        [
            Title("Your devices"),
            _signedOutOthers ? Ok("devices-signed-out", "Every other device is signed out.") : null,
            Ui.ItemGroup[
                _sessions.Select(session =>
                    Ui.Item.Outline.Sm.Key(session.Id)[
                        Ui.ItemContent[
                            Ui.ItemTitle[Browser(session.UserAgent)],
                            Ui.ItemDescription[
                                session.Id == users.Current.SessionId()
                                    ? "This device"
                                    : "Last seen " + Format.Moment(session.LastSeenAt)]
                        ]
                    ])
            ],
            _sessions.Count > 1
                ? Ui.Button.Outline.Id("devices-sign-out-others").Class("w-full").OnClick(SignOutOthers)["Sign out every other device"]
                : null,
            Passkeys
        ];

    // A passkey is a second way into this account, so the list says what each one is and offers to take it away.
    private Component? Passkeys =>
        [
            Or("Passkeys"),
            _passkeyError is AuthError.None ? null : Error("passkey-error", Refused(_passkeyError)),
            _passkeys.Count == 0
                ? Ui.FieldDescription["No passkeys yet. Add one to sign in without a password."]
                : Ui.ItemGroup.Id("passkey-list")[
                    _passkeys.Select(passkey =>
                        Ui.Item.Outline.Sm.Key(passkey.Id)[
                            Ui.ItemContent[
                                Ui.ItemTitle[passkey.Name],
                                Ui.ItemDescription[
                                    passkey.LastUsedAt is { } used
                                        ? "Last used " + Format.Moment(used)
                                        : "Never used"]
                            ],
                            Ui.ItemActions[Ui.Button.Ghost.Sm.OnClick(() => Remove(passkey.Id))["Remove"]]
                        ])
                ],
            _passkeysSupported
                ? Form.Model(_passkey).OnSubmit(Add)[
                    Ui.FieldGroup[
                        Ui.Field.Bind(() => _passkey.Name)[Ui.FieldLabel["Name this device"], Ui.Input.Id("passkey-name")],
                        Ui.Button.Submit.Outline.Id("passkey-add")["Add a passkey"]
                    ]
                ]
                : Ui.FieldDescription["This browser cannot use passkeys."]
        ];

    private async Task Add(PasskeyModel model)
    {
        // The whole ceremony runs inside this click: the browser prompts, the authenticator signs, the server
        // verifies. A dismissed dialog comes back as a refusal rather than an exception.
        var result = await User.AddPasskey(model.Name);
        _passkeyError = result.Error;

        if (result.Succeeded)
        {
            model.Name = "";
            await Load();
        }
    }

    private async Task Remove(Guid id)
    {
        var result = await User.RemovePasskey(id);
        _passkeyError = result.Error;
        await Load();
    }

    private async Task SignOutOthers()
    {
        await User.SignOutOtherDevices();
        _signedOutOthers = true;
        await Load();
    }

    private async Task Load()
    {
        if (users.Current.UserId() is not { } me)
        {
            _sessions = [];
            _passkeys = [];
            return;
        }

        // Read faces, like any other aggregate's: no context to inject, nothing tracked, and each read
        // opens and disposes its own. Your own aggregates work the same way — Product.Where(…).
        // A session that has ended keeps its row a while: signed in is what has not expired.
        var now = Moment.At(Clock.Now);
        _sessions = await Session
            .Where(s => s.UserId == me && s.ExpiresAt > now)
            .OrderByDescending(s => s.LastSeenAt);

        _passkeys = await Passkey
            .Where(p => p.UserId == me)
            .OrderByDescending(p => p.CreatedAt);
    }

    // The one refusal that says what was asked for: everywhere else it is a sign-in that waits for the address.
    private static string Refused(AuthError error) => error is AuthError.EmailNotConfirmed
        ? "Confirm your email address before adding a passkey. The link was sent when you registered."
        : AuthMessages.For(error);

    // "Chrome on macOS", out of the line a browser sends about itself. Most say they are several, so the order matters:
    // Edge and Opera say Chrome too, Chrome says Safari, and Android says Linux.
    private static string Browser(string? userAgent)
    {
        var browser = Named(userAgent, [("Edg", "Edge"), ("OPR/", "Opera"), ("Firefox/", "Firefox"), ("FxiOS/", "Firefox"), ("Chrome/", "Chrome"), ("CriOS/", "Chrome"), ("Safari/", "Safari")]);
        var system = Named(userAgent, [("iPhone", "iPhone"), ("iPad", "iPad"), ("Android", "Android"), ("Windows", "Windows"), ("Mac OS X", "macOS"), ("CrOS", "ChromeOS"), ("Linux", "Linux")]);

        return (browser, system) switch
        {
            (null, null) => "Unknown browser",
            (null, _) => $"A browser on {system}",
            (_, null) => browser,
            _ => $"{browser} on {system}",
        };
    }

    private static string? Named(string? userAgent, (string Says, string Name)[] known) =>
        known.FirstOrDefault(one => userAgent?.Contains(one.Says, StringComparison.Ordinal) == true).Name;
}
