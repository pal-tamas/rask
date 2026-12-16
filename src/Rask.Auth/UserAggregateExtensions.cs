using System.ComponentModel;
using Rask.Core.Authentication;
using Rask.Wire;

namespace Rask.Auth;

/// <summary>
///     The account calls that name the app's own user type, beside the ones <see cref="UserAggregate{TKey}" /> carries:
///     <c>User.Register(email, password, u =&gt; u.Rename(name))</c>. Machinery; the app calls it on its <c>User</c>.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class UserAggregateExtensions
{
#pragma warning disable CA1000 // the user's own static is the DX: User.Register(email, password, u => u.Rename(name))
    extension<TUser>(TUser)
        where TUser : class, IAccount
    {
        /// <inheritdoc cref="IAuth.Register{TUser}(string, string, Action{TUser}, string, string)" />
        public static Task<AuthResult> Register(
            string email, string password, Action<TUser> apply, string? returnUrl = null, string? firstRunToken = null) =>
            AccountsInFlight.Auth.Register(email, password, apply, returnUrl, firstRunToken);
    }
#pragma warning restore CA1000
}
