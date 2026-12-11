namespace Rask.Site.Features;

// Auth-gating by injecting IUserProvider and reading .Current — no AuthorizeView component. The demo
// injects the toggleable provider to sign in/out; Render() branches on _auth.Current. It subscribes
// to the provider's Changed event so a sign-in originating anywhere re-renders this component.
public sealed partial class UserGateDemo : Component
{
    private readonly DemoUserProvider _auth;

    public UserGateDemo(DemoUserProvider auth) => _auth = auth;

    protected override async Task OnMount() => _auth.Changed += StateHasChanged;

    protected override async Task OnUnmount() => _auth.Changed -= StateHasChanged;

    private UiCallout? AdminPanel() =>
        _auth.Current.IsInRole(Role.Admin.Name)
            ? Ui.Callout.Warning.Heading("🔑 Admin-only panel")
            : null;

    protected override Component? Render() =>
        Div.Id("user-gate")[
            _auth.Current.Identity?.IsAuthenticated == true
                ? [
                    P["Signed in as ", Strong[_auth.Current.Identity.Name ?? "?"]],
                    // Role-gated: only an admin sees this panel.
                    AdminPanel(),
                    Ui.Button.OnClick(_auth.SignOut)["Sign out"]]
                : [
                    P.Class("text-zinc-500 dark:text-white/70")["You are signed out."],
                    Div.Class("flex gap-2 flex-wrap items-center")[
                        Ui.Button.Primary.OnClick(() => _auth.SignIn("alice", Role.User))["Sign in as user"],
                        Ui.Button.Filled.Amber
                            .OnClick(() => _auth.SignIn("rootadmin", Role.Admin))["Sign in as admin"]
                    ]]
        ];
}
