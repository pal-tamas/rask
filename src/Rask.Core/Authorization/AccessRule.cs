using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Diagnostics;

namespace Rask.Core.Authorization;

/// <summary>
///     The one evaluation of an <c>[Authorize]</c> rule — what an aggregate's write asks before it runs, and what
///     <c>Authorize(product, nameof(Product.Mark))[…]</c> and <c>principal.IsAuthorized(…)</c> ask before they show or
///     answer — so hiding and refusing can never disagree.
/// </summary>
/// <remarks>
///     <para>
///         A rule is the <see cref="IAuthorizeData" /> its attributes carry, every one of which must pass, as ASP.NET
///         reads several <c>[Authorize]</c> on one endpoint. An empty rule (<c>[AllowAnonymous]</c>, or nothing said)
///         admits anyone. Every other rule needs a principal: work with none — a job nobody signed in to — is refused.
///     </para>
///     <para>
///         Roles and the sign-in are answered at once, from the principal alone (<see cref="AdmitsNow" />), so a write
///         refuses before it reads anything. A policy is ASP.NET's: <see cref="IAuthorizationService" /> asked with the
///         resource — the aggregate — and refused when no authorization services are registered or the policy throws.
///     </para>
/// </remarks>
internal static class AccessRule
{
    /// <summary>Whether <paramref name="rule" /> names a policy, which needs services and may need the resource.</summary>
    public static bool AsksPolicy(IReadOnlyList<IAuthorizeData>? rule) =>
        rule is not null && rule.Any(static data => !string.IsNullOrWhiteSpace(data.Policy));

    /// <summary>
    ///     What the principal alone answers: signed in, and holding one of the roles of each attribute that names any.
    ///     A rule with nothing in it admits anyone, a principal or none.
    /// </summary>
    public static bool AdmitsNow(ClaimsPrincipal? user, IReadOnlyList<IAuthorizeData>? rule)
    {
        if (rule is not { Count: > 0 })
        {
            return true;
        }

        if (user is null)
        {
            return false;
        }

        foreach (var data in rule)
        {
            if (RolesOf(data.Roles) is { Length: > 0 } roles)
            {
                if (user.Identity?.IsAuthenticated != true || !roles.Any(user.IsInRole))
                {
                    return false;
                }
            }
            else if (string.IsNullOrWhiteSpace(data.Policy) && user.Identity?.IsAuthenticated != true)
            {
                // A bare [Authorize]: anyone signed in.
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     The whole rule: <see cref="AdmitsNow" />, then each policy asked of <paramref name="resource" /> through
    ///     <paramref name="services" />' <see cref="IAuthorizationService" />.
    /// </summary>
    /// <param name="user">The principal of the work in flight, or <see langword="null" /> for none.</param>
    /// <param name="rule">The rule; <see langword="null" /> or empty admits anyone.</param>
    /// <param name="resource">What the policy is asked about — the aggregate — or <see langword="null" />.</param>
    /// <param name="services">Where the authorization services are; with none a policy refuses.</param>
    /// <returns>True when the rule admits.</returns>
    public static async ValueTask<bool> Allows(
        ClaimsPrincipal? user, IReadOnlyList<IAuthorizeData>? rule, object? resource, IServiceProvider? services)
    {
        if (!AdmitsNow(user, rule))
        {
            return false;
        }

        if (!AsksPolicy(rule))
        {
            return true;
        }

        if (services?.GetService<IAuthorizationPolicyProvider>() is not { } policies ||
            services.GetService<IAuthorizationService>() is not { } authorization)
        {
            RaskDiagnostics.ReportOnce(
                "authorization:no-services", RaskLogLevel.Warning, "Rask.Authorization",
                static () => "Rask: an [Authorize(Policy = …)] was asked with no authorization services registered, so it "
                             + "refuses. Call AddAuthorization() (server) or AddAuthorizationCore() (WASM).");
            return false;
        }

        try
        {
            // Roles are answered above; the policy is asked alone, with the resource its handlers are written for.
            var asked = rule!.Where(static data => !string.IsNullOrWhiteSpace(data.Policy))
                .Select(static data => (IAuthorizeData)new AuthorizeAttribute(data.Policy!));
            var policy = await AuthorizationPolicy.CombineAsync(policies, asked).ConfigureAwait(false);
            return policy is null ||
                   (await authorization.AuthorizeAsync(user!, resource, policy).ConfigureAwait(false)).Succeeded;
        }
#pragma warning disable CA1031 // A policy that throws refuses: what it guards must not run, or show, on a failed check.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            RaskDiagnostics.Report(RaskLogLevel.Warning, "Rask.Authorization", "Rask: an [Authorize] policy threw; it refuses.", ex);
            return false;
        }
    }

    /// <summary>The rule as a sentence for a refusal: <c>the roles 'Admin'</c>, <c>the policy 'OwnsIt'</c>.</summary>
    public static string Describe(IReadOnlyList<IAuthorizeData> rule)
    {
        return string.Join(" and ", rule.Select(Said).Distinct(StringComparer.Ordinal));
    }

    // One attribute as words: its roles, else its policy, else a bare sign-in.
    private static string Said(IAuthorizeData data)
    {
        if (RolesOf(data.Roles) is { Length: > 0 })
        {
            return "one of the roles '" + data.Roles + "'";
        }

        return string.IsNullOrWhiteSpace(data.Policy) ? "a signed-in user" : "the policy '" + data.Policy + "'";
    }

    private static string[] RolesOf(string? roles) =>
        roles?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
}
