using System.Security.Claims;

namespace Rask.Data;

/// <summary>
///     How a test signs in as one of the app's users: Rask.Auth names, when the app's user is its account, the one call
///     that finds or writes the row and builds the principal its sign-in would. Rask.Testing.Data's
///     <c>User.SignIn(name, roles)</c> asks it; nothing in production does.
/// </summary>
internal static class TestAccounts
{
    /// <summary>
    ///     Finds the account named so — writes it, without a password, when there is none — grants it every role given, and
    ///     returns the row with the principal Rask.Auth signs it in with. Null in an app whose user is no Rask.Auth account.
    /// </summary>
    internal static Func<string, Role[], (object User, ClaimsPrincipal Principal)>? SignIn { get; set; }
}
