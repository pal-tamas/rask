using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Rask.Auth;
using Rask.Hosting.Shared;
using Rask.Server.Authentication;
using Rask.Wire;

namespace Rask.Server;

/// <summary>Maps the tenant choice of an app that signs its users in itself.</summary>
public static class TenantChoiceExtensions
{
    /// <summary>
    /// Lets an administrator choose the tenant they act in, for an app whose sign-in is its own (a refresh-token cookie,
    /// a JWT): Rask answers the request and keeps its rules, the app writes the choice where its sign-in lives.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Rask owns the endpoint — <c>POST</c> to <see cref="TenantChoiceOptions.Path" /> with <c>{ "tenant": "…" }</c>,
    /// the <c>X-Rask-Auth</c> header, refused (<c>403</c>) when the browser says another site sent it — and who may
    /// choose: a signed-in user who holds <see cref="TenantChoiceOptions.Role" /> (admin) and does not
    /// <see cref="TenantChoiceOptions.BelongsToTenant" />. The same rules Rask.Auth's <c>auth.ActInTenant</c> keeps.
    /// </para>
    /// <para>
    /// The value is a <see cref="Guid" /> or a tenant's number; <paramref name="find" /> answers the tenant it names, or
    /// <see langword="null" /> for none (<c>400</c>). <paramref name="onChosen" /> is handed the request and the tenant —
    /// <see langword="null" /> when the administrator leaves — and writes it into the sign-in: a cookie tied to it, or a
    /// token issued again. It runs only for a choice that is allowed. With <see cref="TenantChoiceOptions.SignIn" />
    /// set, open pages of the same sign-in follow the choice at their next event.
    /// </para>
    /// <para>
    /// A live page chooses from a click handler with <c>Auth.ActInTenant(id, returnUrl)</c> / <c>Auth.LeaveTenant()</c> — <c>User.ActInTenant</c> in an app with accounts:
    /// the choice reaches <paramref name="onChosen" /> on the browser's own request, and the page loads again at
    /// <c>returnUrl</c> in the chosen tenant. Map this before <c>MapRask</c>, whose fallback answers every path after it.
    /// </para>
    /// </remarks>
    /// <param name="endpoints">The app's endpoints.</param>
    /// <param name="find">The tenant an id names, or <see langword="null" /> for one the app does not know.</param>
    /// <param name="onChosen">Writes the chosen tenant (<see langword="null" />: none) into the sign-in.</param>
    /// <param name="configure">The path, who may choose, and what names a sign-in.</param>
    /// <typeparam name="TTenant">What the app knows a tenant as.</typeparam>
    /// <returns>The endpoint, for further conventions.</returns>
    /// <exception cref="InvalidOperationException">The app signs in through Rask.Auth, whose sessions keep the choice.</exception>
    public static IEndpointConventionBuilder MapRaskTenantChoice<TTenant>(
        this IEndpointRouteBuilder endpoints,
        Func<Guid, HttpContext, Task<TTenant?>> find,
        Func<HttpContext, TTenant?, Task> onChosen,
        Action<TenantChoiceOptions>? configure = null)
        where TTenant : class
    {
        ArgumentNullException.ThrowIfNull(onChosen);
        return endpoints.Map(find, onChosen, configure);
    }

    /// <summary>
    /// <see cref="MapRaskTenantChoice{TTenant}(IEndpointRouteBuilder, Func{Guid, HttpContext, Task{TTenant}}, Func{HttpContext, TTenant, Task}, Action{TenantChoiceOptions})" />
    /// for an app whose tenants are numbered: <paramref name="find" /> is handed the number, and a
    /// <see cref="Guid" /> that carries none names no tenant.
    /// </summary>
    /// <param name="endpoints">The app's endpoints.</param>
    /// <param name="find">The tenant a number names, or <see langword="null" /> for one the app does not know.</param>
    /// <param name="onChosen">Writes the chosen tenant (<see langword="null" />: none) into the sign-in.</param>
    /// <param name="configure">The path, who may choose, and what names a sign-in.</param>
    /// <typeparam name="TTenant">What the app knows a tenant as.</typeparam>
    /// <returns>The endpoint, for further conventions.</returns>
    /// <exception cref="InvalidOperationException">The app signs in through Rask.Auth, whose sessions keep the choice.</exception>
    public static IEndpointConventionBuilder MapRaskTenantChoice<TTenant>(
        this IEndpointRouteBuilder endpoints,
        Func<long, HttpContext, Task<TTenant?>> find,
        Func<HttpContext, TTenant?, Task> onChosen,
        Action<TenantChoiceOptions>? configure = null)
        where TTenant : class
    {
        ArgumentNullException.ThrowIfNull(onChosen);
        return endpoints.Map(Numbered(find), onChosen, configure);
    }

    /// <summary>
    /// Lets an administrator choose the tenant they act in, for an app whose sign-in is its own, with the choice kept in
    /// Rask's own <c>rask-tenant</c> cookie: every request — and every open page of the same sign-in — then carries the
    /// chosen tenant as a <c>rask:tenant</c> claim (<c>Tenant.ClaimType</c>), and the app writes nothing.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <paramref name="configure" /> names the sign-in the cookie belongs to:
    /// <c>o =&gt; o.Cookie(user =&gt; user.FindFirst("sid")?.Value)</c>. The endpoint and its rules are those of the
    /// overload with <c>onChosen</c>; leaving deletes the cookie. <c>Current.MayChooseTenant</c> answers whether the
    /// signed-in user may choose, for the page that offers the choice.
    /// </para>
    /// <para>
    /// Not for an app that signs in through Rask.Auth: its sessions keep the choice themselves (<c>auth.ActInTenant</c>),
    /// and mapping this beside them refuses to start.
    /// </para>
    /// </remarks>
    /// <param name="endpoints">The app's endpoints.</param>
    /// <param name="find">The tenant an id names, or <see langword="null" /> for one the app does not know.</param>
    /// <param name="configure">
    /// The sign-in the cookie belongs to (<see cref="TenantChoiceOptions.Cookie" />), the path, and who may choose.
    /// </param>
    /// <typeparam name="TTenant">What the app knows a tenant as.</typeparam>
    /// <returns>The endpoint, for further conventions.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="configure" /> named no sign-in with <see cref="TenantChoiceOptions.Cookie" />, or the app signs in
    /// through Rask.Auth.
    /// </exception>
    public static IEndpointConventionBuilder MapRaskTenantChoice<TTenant>(
        this IEndpointRouteBuilder endpoints,
        Func<Guid, HttpContext, Task<TTenant?>> find,
        Action<TenantChoiceOptions> configure)
        where TTenant : class
    {
        ArgumentNullException.ThrowIfNull(configure);
        return endpoints.Map(find, onChosen: null, configure);
    }

    /// <summary>
    /// <see cref="MapRaskTenantChoice{TTenant}(IEndpointRouteBuilder, Func{Guid, HttpContext, Task{TTenant}}, Action{TenantChoiceOptions})" />
    /// for an app whose tenants are numbered: <paramref name="find" /> is handed the number, and a
    /// <see cref="Guid" /> that carries none names no tenant.
    /// </summary>
    /// <param name="endpoints">The app's endpoints.</param>
    /// <param name="find">The tenant a number names, or <see langword="null" /> for one the app does not know.</param>
    /// <param name="configure">
    /// The sign-in the cookie belongs to (<see cref="TenantChoiceOptions.Cookie" />), the path, and who may choose.
    /// </param>
    /// <typeparam name="TTenant">What the app knows a tenant as.</typeparam>
    /// <returns>The endpoint, for further conventions.</returns>
    /// <exception cref="InvalidOperationException">
    /// <paramref name="configure" /> named no sign-in with <see cref="TenantChoiceOptions.Cookie" />, or the app signs in
    /// through Rask.Auth.
    /// </exception>
    public static IEndpointConventionBuilder MapRaskTenantChoice<TTenant>(
        this IEndpointRouteBuilder endpoints,
        Func<long, HttpContext, Task<TTenant?>> find,
        Action<TenantChoiceOptions> configure)
        where TTenant : class
    {
        ArgumentNullException.ThrowIfNull(configure);
        return endpoints.Map(Numbered(find), onChosen: null, configure);
    }

    private static IEndpointConventionBuilder Map<TTenant>(
        this IEndpointRouteBuilder endpoints,
        Func<Guid, HttpContext, Task<TTenant?>> find,
        Func<HttpContext, TTenant?, Task>? onChosen,
        Action<TenantChoiceOptions>? configure)
        where TTenant : class
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(find);

        var options = new TenantChoiceOptions();
        configure?.Invoke(options);
        var services = endpoints.ServiceProvider;
        RefuseBesideRaskAuth(services);
        if (onChosen is null && !options.KeepsCookie)
        {
            throw new InvalidOperationException(
                "MapRaskTenantChoice without onChosen keeps the choice in Rask's cookie: name the sign-in it belongs to "
                + "with o.Cookie(user => …), or pass onChosen to write the choice into your sign-in yourself.");
        }

        // The relay redeems a live handler's choice through the same rules, and open pages follow it; a host without
        // AddRask has neither, and keeps its own memory of what was chosen.
        var choices = services.GetService<TenantChoices>();
        var cookie = options.KeepsCookie ? CookieFor(services, choices) : null;
        var choice = new TenantChoice<TTenant>(find, onChosen, options, cookie, choices ?? new TenantChoices());
        choices?.Map(choice);

        // Rask's own inside endpoint: it answers only the app's own page where the host hands the page cookie out (an
        // endpoint filter does not reach a RequestDelegate, so the check is here).
        var ownPageOnly = OwnPage.IsHandedOut(services);
        return endpoints
            .MapPost(options.Path, (RequestDelegate)(context => !ownPageOnly || OwnPage.Allows(context.Request)
                ? AnswerAsync(context, choice)
                : Results.NotFound().ExecuteAsync(context)))
            // Antiforgery would be ASP.NET's token pair, which a front end would have to fetch and echo; the required
            // header is the same defence without the round trip, as on Rask.Auth's endpoints.
            .DisableAntiforgery();
    }

    // Rask.Auth's sessions keep the tenant an administrator acts in themselves; a second place would be a second truth.
    private static void RefuseBesideRaskAuth(IServiceProvider services)
    {
        if (services.GetService<IServiceProviderIsService>()?.IsService(typeof(IAccounts)) == true)
        {
            throw new InvalidOperationException(
                "Rask.Auth keeps the choice on its session; MapRaskTenantChoice is for an app that signs its users in itself.");
        }
    }

    // The cookie, once it is certain Rask's claims transformation is the one ASP.NET asks, so it is read back.
    private static TenantChoiceCookie CookieFor(IServiceProvider services, TenantChoices? choices)
    {
        using var scope = services.CreateScope();
        if (choices is null || scope.ServiceProvider.GetService<IClaimsTransformation>() is not TenantChoiceClaims)
        {
            throw new InvalidOperationException(
                "o.Cookie(…) keeps the tenant in a cookie Rask's IClaimsTransformation reads back, and this app registers "
                + "its own after AddRask, which replaces Rask's. Register yours before AddRask: Rask's runs it first.");
        }

        return new TenantChoiceCookie(services.GetRequiredService<IDataProtectionProvider>());
    }

    private static Func<Guid, HttpContext, Task<TTenant?>> Numbered<TTenant>(Func<long, HttpContext, Task<TTenant?>> find)
        where TTenant : class
    {
        ArgumentNullException.ThrowIfNull(find);
        return (id, context) => TenantChoosing.TryNumber(id, out var number)
            ? find(number, context)
            : Task.FromResult<TTenant?>(null);
    }

    // The checks only a request from a page needs — the live relay's redeem made its own — then the choice itself.
    private static async Task AnswerAsync<TTenant>(HttpContext context, TenantChoice<TTenant> choice)
        where TTenant : class
    {
        // The answer changes a credential: no cache, shared or the browser's, keeps it.
        context.Response.Headers.CacheControl = "no-store";

        if (!context.Request.Headers.ContainsKey(AuthApi.RequestHeader))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (!TenantChoosing.FromThisSite(context.Request))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        if (await ReadTenantAsync(context).ConfigureAwait(false) is not { } request)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        context.Response.StatusCode = await choice.Choose(context, request.Tenant).ConfigureAwait(false);
    }

    // { "tenant": "…" } — a string, a number, or null to leave; null when the body is not that.
    private static async Task<ActInTenantRequest?> ReadTenantAsync(HttpContext context)
    {
        try
        {
            using var body = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted)
                .ConfigureAwait(false);
            if (body.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (!body.RootElement.TryGetProperty("tenant", out var tenant) || tenant.ValueKind == JsonValueKind.Null)
            {
                return new ActInTenantRequest(null);
            }

            return tenant.ValueKind switch
            {
                JsonValueKind.String => new ActInTenantRequest(tenant.GetString()),
                JsonValueKind.Number => new ActInTenantRequest(tenant.GetRawText()),
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
