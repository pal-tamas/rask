using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Core.Authentication;

/// <summary>
///     The <see cref="IAuth" /> of the work in flight, which the account calls the build generates into the app's user —
///     <c>User.SignIn</c>, <c>User.Register</c>, <c>User.SignOut</c> — go through. Not for app code: call those.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class AccountsInFlight
{
    /// <summary>The work's own <see cref="IAuth" />: the account store on the Server host, <c>/api/auth</c> in the browser.</summary>
    /// <exception cref="InvalidOperationException">No work is in flight, or the app registered no accounts.</exception>
    public static IAuth Auth => Ambient.Require("User.SignIn", "Inject IAuth there instead.").GetRequiredService<IAuth>();
}
