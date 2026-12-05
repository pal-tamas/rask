namespace Rask.Site.Features;

// Declarative auth gating with the headless Authorize gate: its content (or Authorized) for the user the rule admits,
// Forbidden for a signed-in user it refuses, NotSignedIn for an anonymous visitor, Checking while it asks. Driven by the
// same toggleable DemoUserProvider as UserGateDemo — but unlike that imperative demo this needs NO manual Changed
// subscription: the gate subscribes to IUserProvider.Changed itself, and its Authorized slot is a delegate handed the
// current principal, so the greeting reads the name with zero plumbing. An inner Authorize() in the Forbidden slot
// greets the signed-in user who is not an admin.
public sealed partial class AuthorizeDemo : Component
{
    private readonly DemoUserProvider _auth;

    public AuthorizeDemo(DemoUserProvider auth) => _auth = auth;

    protected override Component? Render() =>
        Div.Id("authorize-demo")[
            Div.Class("flex gap-2 flex-wrap items-center mb-3")[
                Ui.Button.Primary.OnClick(() => _auth.SignIn("alice", Role.User))["Sign in as user"],
                Ui.Button.Filled.Amber.OnClick(() => _auth.SignIn("rootadmin", Role.Admin))["Sign in as admin"],
                Ui.Button.OnClick(_auth.SignOut)["Sign out"]
            ],
            // admin → Authorized; any other signed-in user → Forbidden (an inner gate greeting them); anonymous → NotSignedIn.
            // The Authorized delegates greet the signed-in user by name straight off the principal.
            Authorize(Role.Admin)
                .Authorized(user => Ui.Callout.Warning.Heading($"🔑 Admin-only content — welcome, {user.Identity!.Name}."))
                .Forbidden[Authorize()
                    .Authorized(user => Ui.Callout.Success.Heading($"✅ Signed in as {user.Identity!.Name} — standard access."))]
                .NotSignedIn[Ui.Callout.Secondary.Heading("🔒 Sign in to see member content.")]
        ];
}
