using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Rask.Hosting.Shared;

namespace Rask.Server.Authentication;

/// <summary>
/// One tenant choice for an app with its own sign-in: who may choose (the rules Rask.Auth's choice keeps), the tenant
/// the app knows by that id, and where the choice is kept — Rask's own cookie, the app's hand writing it into its
/// sign-in, or both.
/// </summary>
/// <param name="find">The tenant an id names, or null for one the app does not know.</param>
/// <param name="onChosen">The app's own hand, or null when Rask's cookie keeps the choice alone.</param>
/// <param name="options">The rules, and what names a sign-in.</param>
/// <param name="cookie">Rask's cookie, when the options keep the choice in it.</param>
/// <param name="choices">Where each sign-in's last choice is remembered for its open pages.</param>
internal sealed class TenantChoice<TTenant>(
    Func<Guid, HttpContext, Task<TTenant?>> find,
    Func<HttpContext, TTenant?, Task>? onChosen,
    TenantChoiceOptions options,
    TenantChoiceCookie? cookie,
    TenantChoices choices) : ITenantChoice
    where TTenant : class
{
    /// <inheritdoc />
    public bool MayChoose(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true
        && TenantChoosing.MayChoose(options.BelongsToTenant(user), options.Role, role => user.IsInRole(role.Name));

    /// <summary>
    /// Chooses the tenant <paramref name="value" /> names — a <see cref="Guid" />, a tenant's number, or nothing to leave
    /// — for the request's user. <c>204</c>; <c>401</c> for nobody; <c>403</c> for a user who may not choose, or whose
    /// sign-in names none to keep it for; <c>400</c> for a value that names no tenant, or one <c>find</c> does not know.
    /// Nothing is written, nor reaches <c>onChosen</c>, unless it answers <c>204</c>.
    /// </summary>
    public async Task<int> Choose(HttpContext context, string? value)
    {
        var user = context.User;
        if (user.Identity?.IsAuthenticated != true)
        {
            return StatusCodes.Status401Unauthorized;
        }

        var signIn = options.SignIn?.Invoke(user) is { Length: > 0 } named ? TenantChoiceCookie.Hash(named) : null;
        if (!MayChoose(user) || (cookie is not null && signIn is null))
        {
            return StatusCodes.Status403Forbidden;
        }

        if (!TenantChoosing.TryRead(value, out var tenant))
        {
            return StatusCodes.Status400BadRequest;
        }

        TTenant? chosen = null;
        if (tenant is { } id && (chosen = await find(id, context).ConfigureAwait(false)) is null)
        {
            return StatusCodes.Status400BadRequest;
        }

        var chosenClaim = tenant?.ToString();
        if (cookie is not null)
        {
            if (chosenClaim is null)
            {
                TenantChoiceCookie.Delete(context.Response);
            }
            else
            {
                cookie.Write(context.Response, chosenClaim, signIn!);
            }
        }

        if (onChosen is not null)
        {
            await onChosen(context, chosen).ConfigureAwait(false);
        }

        if (signIn is not null)
        {
            choices.Record(signIn, chosenClaim);
        }

        return StatusCodes.Status204NoContent;
    }

    /// <inheritdoc />
    /// <remarks>
    /// Asked of every request, so the common answer costs nothing: no cookie, or nobody who may choose, hands the
    /// principal back as it came. <c>find</c> is asked once per request, however often the request authenticates.
    /// </remarks>
    public async ValueTask<ClaimsPrincipal> Transform(HttpContext context, ClaimsPrincipal principal)
    {
        if (cookie is null
            || !context.Request.Cookies.ContainsKey(TenantChoiceCookie.Name)
            || !MayChoose(principal)
            || options.SignIn?.Invoke(principal) is not { Length: > 0 } signIn)
        {
            return principal;
        }

        if (!context.Items.TryGetValue(this, out var found))
        {
            found = await FoundAsync(context, cookie.Read(context.Request, TenantChoiceCookie.Hash(signIn)))
                .ConfigureAwait(false);
            context.Items[this] = found;
        }

        return found is string tenant ? ChosenTenantClaim.With(principal, tenant) : principal;
    }

    /// <inheritdoc />
    public ClaimsPrincipal? Follow(ClaimsPrincipal held, ClaimsPrincipal? fresh)
    {
        if (options.SignIn is not { } signIn || fresh?.Identity?.IsAuthenticated != true)
        {
            return fresh;
        }

        // Nothing chosen since the app started is the common case, and asks for no hash: the page stays where it was.
        var tenant = choices.AnyChosen && signIn(fresh) is { Length: > 0 } named
                                       && choices.TryChosen(TenantChoiceCookie.Hash(named), out var chosen)
            ? chosen
            : ChosenTenantClaim.Of(held);
        if (tenant is not null && !MayChoose(fresh))
        {
            tenant = null;
        }

        return string.Equals(tenant, ChosenTenantClaim.Of(fresh), StringComparison.Ordinal)
            ? fresh
            : ChosenTenantClaim.With(fresh, tenant);
    }

    // The tenant the cookie names as a claim value, when the app still knows it.
    private async Task<string?> FoundAsync(HttpContext context, string? kept) =>
        TenantChoosing.TryRead(kept, out var tenant) && tenant is { } id
        && await find(id, context).ConfigureAwait(false) is not null
            ? id.ToString()
            : null;
}
