using System.Globalization;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authentication;
using Rask.Wire;

namespace Rask.Core;

/// <summary>
///     Sign-in for an app that keeps no accounts of its own — it checked the credentials itself, or holds a token
///     another system issued — from an event handler or a form submit, with nothing injected:
/// </summary>
/// <remarks>
///     <code>
///     await Auth.SignIn(principal, returnUrl: "/orders");
///     await Auth.SignInWithToken(token);
///     await Auth.SignOut();
///     </code>
///     <para>
///         An app with Rask.Auth's accounts signs in, registers and signs out on its own user instead —
///         <c>User.SignIn(email, password)</c>, <c>User.Register(…)</c>, <c>User.SignOut()</c> — which the build generates
///         into the aggregate that says <c>IUser</c>. Outside any work in progress (a constructor, a static initializer, a
///         background thread) there is no session to act on: inject <see cref="IAuthSignIn" /> there instead.
///     </para>
/// </remarks>
public static class Auth
{
    /// <summary>
    ///     Signs <paramref name="principal" /> in once the current handler finishes — an app that checked the credentials
    ///     itself, on a host whose authentication scheme can sign a principal in (a cookie scheme).
    /// </summary>
    /// <param name="principal">Who is signing in.</param>
    /// <param name="returnUrl">Where to land afterwards. Sanitized to a local URL before it is used.</param>
    public static Task SignIn(ClaimsPrincipal principal, string? returnUrl = null) =>
        Handover().SignIn(principal, returnUrl);

    /// <inheritdoc cref="IAuthSignIn.SignInWithToken(string, string?)" />
    public static Task SignInWithToken(string token, string? returnUrl = null) =>
        Handover().SignInWithToken(token, returnUrl);

    /// <summary>Signs the current visitor out of an app that keeps no accounts: the session alone
    /// (<see cref="IAuthSignIn.SignOut(string?, string?)" />), which clears the session cookie.</summary>
    /// <param name="returnUrl">Where to land afterwards. Sanitized to a local URL before it is used.</param>
    /// <exception cref="InvalidOperationException">The app keeps accounts: <c>User.SignOut()</c> signs out of them.</exception>
    public static Task SignOut(string? returnUrl = null) =>
        NoAccounts("SignOut()").GetRequiredService<IAuthSignIn>().SignOut(returnUrl);

    /// <summary>
    ///     Chooses <paramref name="tenant" /> for an app that signs its users in itself: it is handed to the choice
    ///     <c>MapRaskTenantChoice</c> mapped, which writes it into the app's own sign-in; the page then loads again at
    ///     <paramref name="returnUrl" />.
    /// </summary>
    /// <param name="tenant">The tenant to act in.</param>
    /// <param name="returnUrl">Where to land afterwards.</param>
    /// <returns>Whether the choice was taken.</returns>
    /// <exception cref="InvalidOperationException">The app keeps accounts: <c>User.ActInTenant(tenant)</c> chooses there.</exception>
    public static Task<AuthResult> ActInTenant(Guid tenant, string? returnUrl = null)
    {
        NoAccounts("ActInTenant(tenant)");
        return OwnSignIn().ChooseTenant(tenant.ToString(), returnUrl);
    }

    /// <summary>Chooses the tenant numbered <paramref name="tenant" /> for an app that signs its users in itself.</summary>
    /// <param name="tenant">The tenant's number, from one.</param>
    /// <param name="returnUrl">Where to land afterwards.</param>
    /// <returns>Whether the choice was taken.</returns>
    /// <exception cref="InvalidOperationException">The app keeps accounts: <c>User.ActInTenant(tenant)</c> chooses there.</exception>
    public static Task<AuthResult> ActInTenant(long tenant, string? returnUrl = null)
    {
        NoAccounts("ActInTenant(tenant)");
        return tenant > 0
            ? OwnSignIn().ChooseTenant(tenant.ToString(CultureInfo.InvariantCulture), returnUrl)
            : Task.FromResult(AuthResult.Fail(AuthError.NotAllowed, "Tenants are numbered from one."));
    }

    /// <summary>Leaves the chosen tenant, in an app that signs its users in itself.</summary>
    /// <param name="returnUrl">Where to land afterwards.</param>
    /// <returns>Whether the choice was cleared.</returns>
    /// <exception cref="InvalidOperationException">The app keeps accounts: <c>User.LeaveTenant()</c> leaves there.</exception>
    public static Task<AuthResult> LeaveTenant(string? returnUrl = null)
    {
        NoAccounts("LeaveTenant()");
        return OwnSignIn().ChooseTenant(null, returnUrl);
    }

    private static IAuthSignIn Handover() => Work().GetRequiredService<IAuthSignIn>();

    // One way to each: an app with accounts reaches them through its user, so Auth's own spelling is refused there.
    private static IServiceProvider NoAccounts(string call)
    {
        var services = Work();
        return services.GetService<IAuth>() is null
            ? services
            : throw new InvalidOperationException(
                $"This app keeps accounts, so it signs in and out through its user: User.{call}. Auth.{call} is for an app " +
                "that signs its users in itself.");
    }

    // The Server host's sign-in relay, for an app with no IAuth: it signs its users in itself.
    private static AuthSignIn OwnSignIn() =>
        Work().GetService<AuthSignIn>()
        ?? throw new NotSupportedException(
            "Choosing a tenant with your own sign-in goes through the Server host's sign-in relay. In WebAssembly, POST " +
            "{ \"tenant\": \"…\" } with the X-Rask-Auth header to the path app.MapRaskTenantChoice(…) mapped.");

    private static IServiceProvider Work() => Ambient.Require("Auth", "Inject IAuthSignIn there instead.");
}
