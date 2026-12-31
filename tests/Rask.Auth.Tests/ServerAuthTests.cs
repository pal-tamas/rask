using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authentication;
using Rask.Core.Browser;
using Rask.Values;
using Rask.Wire;

namespace Rask.Auth.Tests;

/// <summary>
///     <see cref="IAuth" /> on the Server host: a component decides whether somebody may sign in, and the host's
///     <see cref="IAuthSignIn" /> carries the session to the browser. What it must never do is hand a principal over
///     for a refused sign-in, or start a passkey for nobody.
/// </summary>
public sealed class ServerAuthTests
{
    private const string Email = "owner@example.com";
    private const string Password = "Password1";

    [Fact]
    public async Task Registering_the_first_owner_hands_their_principal_to_the_host_to_sign_in()
    {
        await using var harness = new AuthHarness();
        await harness.StartAsync();
        using var scope = harness.NewScope();
        var signIn = new RecordingSignIn();
        var auth = Auth(scope, signIn);

        var registered = await auth.Register(Email, Password, returnUrl: "/welcome", firstRunToken: AuthHarness.FirstRunTokenValue);

        Assert.True(registered.Succeeded, registered.Message);
        var (principal, returnUrl, persistent) = Assert.Single(signIn.SignedIn);
        Assert.Equal(Email, principal.FindFirstValue(ClaimTypes.Email));
        Assert.Equal(("/welcome", false), (returnUrl, persistent));
    }

    [Fact]
    public async Task A_wrong_password_hands_nobody_to_the_host()
    {
        await using var harness = new AuthHarness();
        await harness.StartAsync();
        using var scope = harness.NewScope();
        await Auth(scope, new RecordingSignIn()).Register(Email, Password, firstRunToken: AuthHarness.FirstRunTokenValue);
        var signIn = new RecordingSignIn();

        var refused = await Auth(scope, signIn).SignIn(Email, "WrongPassword1", remember: true);

        Assert.Equal(AuthError.InvalidCredentials, refused.Error);
        Assert.Empty(signIn.SignedIn);
    }

    [Fact]
    public async Task The_right_password_signs_in_remembered_where_the_reader_asked_to_go()
    {
        await using var harness = new AuthHarness();
        await harness.StartAsync();
        using var scope = harness.NewScope();
        await Auth(scope, new RecordingSignIn()).Register(Email, Password, firstRunToken: AuthHarness.FirstRunTokenValue);
        var signIn = new RecordingSignIn();

        var signedIn = await Auth(scope, signIn).SignIn(Email, Password, remember: true, returnUrl: "/orders");

        Assert.True(signedIn.Succeeded, signedIn.Message);
        var (_, returnUrl, persistent) = Assert.Single(signIn.SignedIn);
        Assert.Equal(("/orders", true), (returnUrl, persistent));
    }

    [Fact]
    public async Task Adding_a_passkey_with_nobody_signed_in_is_not_allowed_and_asks_the_browser_nothing()
    {
        await using var harness = new AuthHarness();
        await harness.StartAsync();
        using var scope = harness.NewScope();
        var webAuthn = new RecordingWebAuthn();

        var refused = await Auth(scope, new RecordingSignIn(), webAuthn: webAuthn).AddPasskey("laptop");

        Assert.Equal(AuthError.NotAllowed, refused.Error);
        Assert.Equal(0, webAuthn.Asked);
    }

    [Fact]
    public async Task Adding_a_passkey_on_a_device_that_has_one_says_so()
    {
        await using var harness = new AuthHarness();
        await harness.StartAsync();
        using var scope = harness.NewScope();
        var registered = new RecordingSignIn();
        await Auth(scope, registered).Register(Email, Password, firstRunToken: AuthHarness.FirstRunTokenValue);
        await using (var db = harness.NewContext())
        {
            (await db.Set<TestUser>().SingleAsync(u => u.Email == Email, TestContext.Current.CancellationToken)).ConfirmEmail(Moment.Now);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var webAuthn = new RecordingWebAuthn { HoldsOne = true };

        var refused = await Auth(scope, new RecordingSignIn(), webAuthn: webAuthn, users: new Signed(Assert.Single(registered.SignedIn).Principal)).AddPasskey("laptop");

        Assert.Equal((AuthError.PasskeyAlreadyAdded, "This device already has a passkey."), (refused.Error, refused.Message));
        Assert.Equal(1, webAuthn.Asked);
    }

    [Fact]
    public async Task Signing_out_lets_every_battery_let_go_first_and_lands_on_the_login_page()
    {
        await using var harness = new AuthHarness();
        await harness.StartAsync();
        using var scope = harness.NewScope();
        var said = new List<string>();
        var signIn = new RecordingSignIn(said);
        var options = new AuthOptions { LoginPath = "/sign-in" };

        await Auth(scope, signIn, options, steps: [new Step(said, "push"), new Step(said, "cache")]).SignOut();

        Assert.Equal(["push", "cache", "sign out to /sign-in"], said);
    }

    [Fact]
    public async Task Signing_out_ends_the_session_at_once_before_the_browser_takes_the_cookie_away()
    {
        await using var harness = new AuthHarness();
        await harness.StartAsync();
        using var scope = harness.NewScope();
        var registered = new RecordingSignIn();
        await Auth(scope, registered).Register(Email, Password, firstRunToken: AuthHarness.FirstRunTokenValue);
        var sessions = scope.ServiceProvider.GetRequiredService<IAuthSessions>();
        var userId = AuthPrincipal.UserId(Assert.Single(registered.SignedIn).Principal)!.Value;
        var session = await sessions.StartAsync(userId, ipAddress: null, userAgent: null, persistent: false, cancellationToken: TestContext.Current.CancellationToken);
        var other = await sessions.StartAsync(userId, ipAddress: null, userAgent: null, persistent: false, cancellationToken: TestContext.Current.CancellationToken);
        var signedIn = new Signed(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, userId.ToString()), new Claim(AuthPrincipal.SessionClaim, session.ToString())], "Test")));

        await Auth(scope, new RecordingSignIn(), users: signedIn).SignOut();

        Assert.Null(await sessions.ResumeAsync(session, TestContext.Current.CancellationToken));
        Assert.NotNull(await sessions.ResumeAsync(other, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Signing_out_everywhere_ends_every_session_of_the_user_and_lands_on_the_login_page()
    {
        await using var harness = new AuthHarness();
        await harness.StartAsync();
        using var scope = harness.NewScope();
        var registered = new RecordingSignIn();
        await Auth(scope, registered).Register(Email, Password, firstRunToken: AuthHarness.FirstRunTokenValue);
        var sessions = scope.ServiceProvider.GetRequiredService<IAuthSessions>();
        var userId = AuthPrincipal.UserId(Assert.Single(registered.SignedIn).Principal)!.Value;
        var here = await sessions.StartAsync(userId, ipAddress: null, userAgent: null, persistent: false, cancellationToken: TestContext.Current.CancellationToken);
        var phone = await sessions.StartAsync(userId, ipAddress: null, userAgent: null, persistent: true, cancellationToken: TestContext.Current.CancellationToken);
        var signedIn = new Signed(await sessions.ResumeAsync(here, TestContext.Current.CancellationToken) ?? throw new InvalidOperationException("The session did not start."));
        var said = new List<string>();

        await Auth(scope, new RecordingSignIn(said), new AuthOptions { LoginPath = "/sign-in" }, users: signedIn).SignOutEverywhere();

        Assert.Null(await sessions.ResumeAsync(here, TestContext.Current.CancellationToken));
        Assert.Null(await sessions.ResumeAsync(phone, TestContext.Current.CancellationToken));
        Assert.Equal(["sign out to /sign-in"], said);
    }

    private static IAuth Auth(
        IServiceScope scope,
        IAuthSignIn signIn,
        AuthOptions? options = null,
        IWebAuthn? webAuthn = null,
        IEnumerable<ISignOutStep>? steps = null,
        IUserProvider? users = null) =>
        new ServerAuth<TestUser, Guid>(
            scope.ServiceProvider.GetRequiredService<AccountService<TestUser, Guid>>(),
            signIn,
            users ?? new Nobody(),
            webAuthn ?? new RecordingWebAuthn(),
            new HttpContextAccessor(),
            options ?? new AuthOptions(),
            steps ?? [],
            scope.ServiceProvider.GetRequiredService<IAuthSessions>());

    private sealed class RecordingSignIn(List<string>? said = null) : IAuthSignIn
    {
        public List<(ClaimsPrincipal Principal, string? ReturnUrl, bool Persistent)> SignedIn { get; } = [];

        public Task SignIn(ClaimsPrincipal principal, string? returnUrl = null, string? scheme = null, bool persistent = false)
        {
            SignedIn.Add((principal, returnUrl, persistent));
            return Task.CompletedTask;
        }

        public Task SignInWithToken(string token, string? returnUrl = null) => Task.CompletedTask;

        public Task SignOut(string? returnUrl = null, string? scheme = null)
        {
            said?.Add($"sign out to {returnUrl}");
            return Task.CompletedTask;
        }
    }

    private sealed class Signed(ClaimsPrincipal principal) : IUserProvider
    {
        public ClaimsPrincipal Current { get; } = principal;

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    private sealed class Nobody : IUserProvider
    {
        public ClaimsPrincipal Current { get; } = new(new ClaimsIdentity());

        public event EventHandler? Changed
        {
            add { }
            remove { }
        }
    }

    private sealed class RecordingWebAuthn : IWebAuthn
    {
        public int Asked { get; private set; }

        public bool HoldsOne { get; init; }

        public ValueTask<bool> IsSupported() => ValueTask.FromResult(true);

        public ValueTask<bool> IsPlatformAuthenticatorAvailable() => ValueTask.FromResult(true);

        public ValueTask<AttestationResult?> Create(PublicKeyCredentialCreationOptions options)
        {
            Asked++;
            return HoldsOne ? throw new CredentialAlreadyRegisteredException() : ValueTask.FromResult<AttestationResult?>(null);
        }

        public ValueTask<AssertionResult?> Get(PublicKeyCredentialRequestOptions options)
        {
            Asked++;
            return ValueTask.FromResult<AssertionResult?>(null);
        }
    }

    private sealed class Step(List<string> said, string name) : ISignOutStep
    {
        public Task BeforeSignOut()
        {
            said.Add(name);
            return Task.CompletedTask;
        }
    }
}
