using System.Security.Claims;
using Rask.Core.Authentication;
using Rask.Data;
using Rask.Hosting.Shared;
using Rask.Wire;

namespace Rask.Auth;

/// <summary>
/// <see cref="IAuth" /> inside a <c>TestDatabase</c>: the app's own <c>User.SignIn(name, password)</c>, <c>User.SignOut()</c>
/// and <c>User.ActInTenant(id)</c>, through the same account checks as the Server host, with the test as the browser.
/// </summary>
/// <remarks>
/// A sign-in starts the <see cref="Session" /> row the cookie handler would, and the test is then signed in as that
/// session (<see cref="TestSignedIn" />): ending the row — a sign-out, a password set by an administrator, the daily
/// expiry — is what the session rows say, as on a real host. Passkeys need a browser, so they stay
/// <see cref="NotSupportedException" />, as on every host without one.
/// </remarks>
/// <typeparam name="TUser">The application's user aggregate.</typeparam>
/// <typeparam name="TKey">Its key.</typeparam>
internal sealed class TestDatabaseAuth<TUser, TKey>(
    AccountService<TUser, TKey> accounts,
    IAuthSessions sessions,
    TestSignedIn signedIn) : IAuth
    where TUser : Aggregate<TKey>, IAccount, new()
    where TKey : notnull
{
    // What a test's attempts are counted against: one client, as one browser's would be.
    private const string Client = "test";

    public Task<AuthResult> Register(string email, string password, string? returnUrl = null, string? firstRunToken = null) =>
        RegisterAsync(email, password, apply: null, firstRunToken);

    public Task<AuthResult> Register<T>(
        string email, string password, Action<T> apply, string? returnUrl = null, string? firstRunToken = null)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(apply);

        if (!typeof(T).IsAssignableFrom(typeof(TUser)))
        {
            throw new ArgumentException(
                $"The registering user is a {typeof(TUser).Name}, which is not a {typeof(T).Name}.", nameof(apply));
        }

        return RegisterAsync(email, password, user => apply((T)(object)user), firstRunToken);
    }

    public async Task<AuthResult> SignIn(string email, string password, bool remember = false, string? returnUrl = null)
    {
        var outcome = await accounts.ValidateAsync(email, password, Client).ConfigureAwait(false);
        if (outcome is { Result.Succeeded: true, Principal: { } principal })
        {
            await StartAsync(principal, remember).ConfigureAwait(false);
        }

        return outcome.Result;
    }

    public async Task SignOut(string? returnUrl = null)
    {
        if (AuthPrincipal.SessionId(signedIn.Current) is { } sessionId)
        {
            await sessions.EndAsync(sessionId).ConfigureAwait(false);
        }

        signedIn.Use(null);
    }

    public Task SignOutOtherDevices() => accounts.SignOutOtherDevicesAsync(signedIn.Acting);

    public async Task SignOutEverywhere(string? returnUrl = null)
    {
        await accounts.SignOutEverywhereAsync(signedIn.Acting).ConfigureAwait(false);
        signedIn.Use(null);
    }

    public Task<AuthResult> SendPasswordReset(string email) => accounts.SendPasswordResetAsync(email, Client);

    public Task<AuthResult> ResetPassword(string userId, string token, string password) =>
        accounts.ResetPasswordAsync(userId, token, password);

    public Task<AuthResult> ConfirmEmail(string userId, string token) => accounts.ConfirmEmailAsync(userId, token);

    public Task<AuthResult> ActInTenant(Guid tenant, string? returnUrl = null) => ChooseTenantAsync(tenant);

    public Task<AuthResult> ActInTenant(long tenant, string? returnUrl = null) =>
        tenant > 0
            ? ChooseTenantAsync(TenantChoosing.Of(tenant))
            : Task.FromResult(AuthResult.Fail(AuthError.NotAllowed, "Tenants are numbered from one."));

    public Task<AuthResult> LeaveTenant(string? returnUrl = null) => ChooseTenantAsync(null);

    // Kept on the session row, as on the Server host; the test's principal is then the one that row issues.
    private async Task<AuthResult> ChooseTenantAsync(Guid? tenant)
    {
        var result = await accounts.ActInTenantAsync(signedIn.Acting, tenant).ConfigureAwait(false);
        if (result.Succeeded && AuthPrincipal.SessionId(signedIn.Current) is { } sessionId)
        {
            signedIn.Use(await sessions.ResumeAsync(sessionId).ConfigureAwait(false));
        }

        return result;
    }

    private async Task<AuthResult> RegisterAsync(string email, string password, Action<TUser>? apply, string? firstRunToken)
    {
        var outcome = await accounts.RegisterAsync(email, password, firstRunToken, Client, apply).ConfigureAwait(false);
        if (outcome is { Result.Succeeded: true, Principal: { } principal })
        {
            await StartAsync(principal, persistent: false).ConfigureAwait(false);
        }

        return outcome.Result;
    }

    // What the cookie handler does at a sign-in: the session signed in before ends, a new row starts, and the principal is
    // the one that row issues.
    private async Task StartAsync(ClaimsPrincipal principal, bool persistent)
    {
        if (AuthPrincipal.UserId(principal) is not { } userId)
        {
            return;
        }

        if (AuthPrincipal.SessionId(signedIn.Current) is { } previous)
        {
            await sessions.EndAsync(previous).ConfigureAwait(false);
        }

        var sessionId = await sessions.StartAsync(userId, ipAddress: null, userAgent: null, persistent).ConfigureAwait(false);
        signedIn.Use(await sessions.ResumeAsync(sessionId).ConfigureAwait(false));
    }
}
