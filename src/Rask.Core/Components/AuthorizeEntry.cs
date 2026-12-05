using Rask.Core.Authorization;

namespace Rask.Core.Components;

/// <summary>
///     The one body of the <c>Authorize(…)</c> entries, which <see cref="RaskMarkup" /> (inherited by every component)
///     and <c>Rask.Markup</c> (for <c>using static</c>) both forward to.
/// </summary>
/// <remarks>
///     The positional instance, its resets and its pending mask come from the generated
///     <c>RaskMarkup.__RaskEntry_Authorize</c> — the body a property entry would have had, emitted because these
///     methods hold the name — and each overload then says what the gate asks.
/// </remarks>
internal static class AuthorizeEntry
{
    public static Authorize SignedIn() => RaskMarkup.__RaskEntry_Authorize.AskRoles(null);

    // The roles as [Authorize(Roles = …)] takes them, comma-separated: the gate asks them of the principal by name.
    public static Authorize InRoles(params Role[] roles)
    {
        ArgumentNullException.ThrowIfNull(roles);
        if (roles.Length == 0)
        {
            throw new ArgumentException("Name at least one role: Authorize(Role.Admin). Authorize() admits anyone signed in.", nameof(roles));
        }

        if (roles.Any(static role => string.IsNullOrWhiteSpace(role.Name)))
        {
            throw new ArgumentException("Every role has a name: new Role(\"billing\"), Role.Admin.", nameof(roles));
        }

        return RaskMarkup.__RaskEntry_Authorize.AskRoles(string.Join(',', roles.Select(static role => role.Name)));
    }

    public static Authorize To<T>(T resource, string operation)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(resource);
        return RaskMarkup.__RaskEntry_Authorize.AskOperation(OperationRules.Of(typeof(T), operation), resource);
    }

    public static Authorize To<T>(string operation)
        where T : class =>
        RaskMarkup.__RaskEntry_Authorize.AskOperation(OperationRules.Of(typeof(T), operation), resource: null);
}
