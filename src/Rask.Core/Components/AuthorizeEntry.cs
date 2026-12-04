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

    public static Authorize InRoles(string roles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roles);
        return RaskMarkup.__RaskEntry_Authorize.AskRoles(roles);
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
