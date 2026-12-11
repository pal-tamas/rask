using System.Security.Claims;
using Rask.Data;

namespace Rask.Auth;

/// <summary>
/// Who <c>await User.SignIn(name, password)</c> signed in inside a <c>TestDatabase</c>, for the rest of that test.
/// </summary>
/// <remarks>
/// A sign-in is awaited, and a value an awaited call sets in its own flow is gone when it returns. So the signed-in
/// principal is kept here, in the test database's services, which every call of the test reaches whatever flow it is in;
/// <c>User.Current</c>, <c>Current.IsInRole</c> and the tenant filter read it as they read a live session's. A principal
/// the test opened itself (<c>Current.UsePrincipal</c>, <c>User.SignIn(name, roles)</c>) still comes first.
/// </remarks>
internal sealed class TestSignedIn : IPrincipalSource
{
    private volatile ClaimsPrincipal? _current;

    /// <inheritdoc />
    public ClaimsPrincipal? Current => _current;

    /// <summary>The principal the work of the test acts as: one it opened itself, else who signed in here.</summary>
    internal ClaimsPrincipal Acting => CurrentUser.ExplicitPrincipal ?? _current ?? new ClaimsPrincipal(new ClaimsIdentity());

    /// <summary>Makes <paramref name="principal" /> the signed-in one; null signs out.</summary>
    internal void Use(ClaimsPrincipal? principal) => _current = principal;
}
