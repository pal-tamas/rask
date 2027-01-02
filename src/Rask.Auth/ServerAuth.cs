using Microsoft.AspNetCore.Http;
using Rask.Core.Authentication;
using Rask.Core.Browser;
using Rask.Core.Globalization;
using Rask.Core.Routing;
using Rask.Data;
using Rask.Hosting.Shared;
using Rask.Wire;

namespace Rask.Auth;

/// <summary>
/// <see cref="IAuth"/> for a component running on the Server host.
/// </summary>
/// <remarks>
/// The session is issued through <see cref="IAuthSignIn"/> rather than by writing a cookie here, because a component
/// handler runs on the WebSocket and a WebSocket cannot write a <c>Set-Cookie</c>. <c>IAuthSignIn</c> records the intent,
/// the host mints a single-use session-bound ticket, the browser redeems it over ordinary HTTP — where the cookie handler
/// starts the <see cref="Session" /> row — and the socket reconnects with the new identity. This type only decides
/// <em>whether</em> somebody may sign in.
/// </remarks>
/// <typeparam name="TUser">The application's user aggregate.</typeparam>
/// <typeparam name="TKey">Its key: a Guid, an int, a long, a typed id over one of them, or a string holding a Guid.</typeparam>
internal sealed class ServerAuth<TUser, TKey>(
    AccountService<TUser, TKey> accounts,
    IAuthSignIn signIn,
    IUserProvider users,
    IWebAuthn webAuthn,
    IHttpContextAccessor http,
    AuthOptions options,
    IEnumerable<ISignOutStep> signOutSteps,
    IAuthSessions sessions) : IAuth
    where TUser : Aggregate<TKey>, IAccount, new()
    where TKey : notnull
{
    public Task<AuthResult> Register(
        string email, string password, string? returnUrl = null, string? firstRunToken = null) =>
        RegisterCoreAsync(email, password, apply: null, returnUrl, firstRunToken);

    public Task<AuthResult> Register<T>(
        string email,
        string password,
        Action<T> apply,
        string? returnUrl = null,
        string? firstRunToken = null)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(apply);

        if (!typeof(T).IsAssignableFrom(typeof(TUser)))
        {
            throw new ArgumentException(
                $"The registering user is a {typeof(TUser).Name}, which is not a {typeof(T).Name}.", nameof(apply));
        }

        return RegisterCoreAsync(email, password, user => apply((T)(object)user), returnUrl, firstRunToken);
    }

    public async Task<AuthResult> SignIn(
        string email, string password, bool remember = false, string? returnUrl = null)
    {
        var outcome = await accounts.ValidateAsync(email, password, Client()).ConfigureAwait(false);

        if (outcome is { Result.Succeeded: true, Principal: { } principal })
        {
            await signIn.SignIn(principal, returnUrl, persistent: remember).ConfigureAwait(false);
        }

        return outcome.Result;
    }

    public async Task SignOut(string? returnUrl = null)
    {
        await BeforeSignOutAsync().ConfigureAwait(false);
        // The session ends here, now: the cookie goes only when the browser redeems the relay's ticket, and a browser that
        // never does — closed, offline, a script that stops it — must not keep a cookie that still opens the session.
        if (AuthPrincipal.SessionId(users.Current) is { } session)
        {
            await sessions.EndAsync(session).ConfigureAwait(false);
        }

        await signIn.SignOut(returnUrl ?? options.LoginPath).ConfigureAwait(false);
    }

    public Task SignOutOtherDevices() => accounts.SignOutOtherDevicesAsync(users.Current);

    public async Task SignOutEverywhere(string? returnUrl = null)
    {
        await BeforeSignOutAsync().ConfigureAwait(false);
        await accounts.SignOutEverywhereAsync(users.Current).ConfigureAwait(false);
        await signIn.SignOut(returnUrl ?? options.LoginPath).ConfigureAwait(false);
    }

    // While the user is still the current one: what another battery lets go of as they leave.
    private async Task BeforeSignOutAsync()
    {
        foreach (var step in signOutSteps)
        {
            await step.BeforeSignOut().ConfigureAwait(false);
        }
    }

    public Task<AuthResult> SendPasswordReset(string email) =>
        accounts.SendPasswordResetAsync(email, Client());

    public Task<AuthResult> ResetPassword(string userId, string token, string password) =>
        accounts.ResetPasswordAsync(userId, token, password);

    public Task<AuthResult> ConfirmEmail(string userId, string token) =>
        accounts.ConfirmEmailAsync(userId, token);

    public async Task<AuthResult> AddPasskey(string? name = null)
    {
        if (AuthPrincipal.UserId(users.Current) is not { } userId)
        {
            return AuthResult.Fail(AuthError.NotAllowed);
        }

        // Begin and complete in one handler, so the challenge stays in this process and the sealed state never has to
        // travel: on this host the browser half is a call over the live socket rather than a second HTTP request.
        if (await accounts.BeginAddPasskeyAsync(userId, Origin()).ConfigureAwait(false) is not { } challenge)
        {
            return AuthResult.Fail(await accounts.PasskeyRefusalAsync(userId).ConfigureAwait(false));
        }

        AttestationResult? created;
        try
        {
            created = await webAuthn
                .Create(new PublicKeyCredentialCreationOptions
                {
                    Challenge = challenge.Challenge,
                    Rp = new RelyingParty(challenge.RelyingPartyName, challenge.RelyingPartyId),
                    User = new PublicKeyCredentialUser(challenge.UserId, challenge.UserName, challenge.UserDisplayName),
                    PubKeyCredParams = [new PubKeyCredParam(-7), new PubKeyCredParam(-257)],
                    TimeoutMs = challenge.TimeoutMs,
                    Attestation = "none",
                    AuthenticatorSelection = new AuthenticatorSelection
                    {
                        // Discoverable and verified, always: a passkey that cannot be found without an email is not what
                        // "sign in with a passkey" promises, and one that skips the biometric is a single factor.
                        ResidentKey = "required",
                        UserVerification = "required",
                    },
                    ExcludeCredentials = [.. challenge.ExcludeCredentials.Select(id => new CredentialDescriptor(id))],
                })
                .ConfigureAwait(false);
        }
        catch (CredentialAlreadyRegisteredException)
        {
            return AuthResult.Fail(AuthError.PasskeyAlreadyAdded, RaskStrings.Get(RaskString.PasskeyAlreadyAdded, "This device already has a passkey."));
        }

        if (created is null)
        {
            // The visitor dismissed the dialog, or it timed out. Not an error to throw at them.
            return AuthResult.Fail(AuthError.PasskeyRejected, "No passkey was created.");
        }

        return await accounts
            .CompleteAddPasskeyAsync(
                userId,
                new PasskeyRegistrationRequest(
                    challenge.State,
                    name,
                    created.RawId,
                    created.ClientDataJson,
                    created.AttestationObject,
                    created.Transports),
                Origin())
            .ConfigureAwait(false);
    }

    public async Task<AuthResult> SignInWithPasskey(bool remember = false, string? returnUrl = null)
    {
        if (accounts.BeginPasskeySignIn(Origin()) is not { } challenge)
        {
            return AuthResult.Fail(AuthError.NotAllowed);
        }

        var assertion = await webAuthn
            .Get(new PublicKeyCredentialRequestOptions
            {
                Challenge = challenge.Challenge,
                RpId = challenge.RelyingPartyId,
                TimeoutMs = challenge.TimeoutMs,

                // No allow-list: the authenticator offers what it holds for this site, so the visitor types nothing.
                UserVerification = "required",
            })
            .ConfigureAwait(false);

        if (assertion is null)
        {
            return AuthResult.Fail(AuthError.InvalidCredentials);
        }

        var outcome = await accounts
            .CompletePasskeySignInAsync(
                new PasskeyLoginRequest(
                    challenge.State,
                    assertion.RawId,
                    assertion.ClientDataJson,
                    assertion.AuthenticatorData,
                    assertion.Signature,
                    assertion.UserHandle,
                    remember),
                Origin(),
                Client())
            .ConfigureAwait(false);

        if (outcome is { Result.Succeeded: true, Principal: { } principal })
        {
            await signIn.SignIn(principal, returnUrl, persistent: remember).ConfigureAwait(false);
        }

        return outcome.Result;
    }

    public Task<AuthResult> RemovePasskey(Guid id) =>
        AuthPrincipal.UserId(users.Current) is { } userId
            ? accounts.RemovePasskeyAsync(userId, id)
            : Task.FromResult(AuthResult.Fail(AuthError.NotAllowed));

    public Task<AuthResult> ActInTenant(Guid tenant, string? returnUrl = null) => ChooseTenantAsync(tenant, returnUrl);

    public Task<AuthResult> ActInTenant(long tenant, string? returnUrl = null) =>
        tenant > 0
            ? ChooseTenantAsync(TenantChoosing.Of(tenant), returnUrl)
            : Task.FromResult(AuthResult.Fail(AuthError.NotAllowed, "Tenants are numbered from one."));

    public Task<AuthResult> LeaveTenant(string? returnUrl = null) => ChooseTenantAsync(null, returnUrl);

    // Kept on the session row, so nothing needs a cookie written: the page loads afresh and its GET, its socket and
    // every other page of this sign-in read the choice back from the row.
    private async Task<AuthResult> ChooseTenantAsync(Guid? tenant, string? returnUrl)
    {
        var result = await accounts.ActInTenantAsync(users.Current, tenant).ConfigureAwait(false);

        if (result.Succeeded && Navigator.Current is { } navigator)
        {
            navigator.NavigateOut(LocalUrl.Sanitize(returnUrl));
        }

        return result;
    }

    private async Task<AuthResult> RegisterCoreAsync(
        string email, string password, Action<TUser>? apply, string? returnUrl, string? firstRunToken)
    {
        var outcome = await accounts
            .RegisterAsync(email, password, firstRunToken, Client(), apply)
            .ConfigureAwait(false);

        if (outcome is { Result.Succeeded: true, Principal: { } principal })
        {
            await signIn.SignIn(principal, returnUrl).ConfigureAwait(false);
        }

        return outcome.Result;
    }

    // The socket's own request, when the host flows it to handlers, counted as the endpoints count it (an IPv6 /64 is one).
    private string? Client() => http.HttpContext is { } context ? AuthClient.Of(context) : null;

    // Only consulted when the app configured neither PasskeyOrigins nor PublicOrigin, which is the development case.
    private string? Origin() =>
        http.HttpContext is { Request: { } request } ? request.Scheme + "://" + request.Host.Value : null;
}
