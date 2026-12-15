using System.Runtime.CompilerServices;
using Rask.Data;

namespace Rask.Testing;

/// <summary>
///     <c>var ann = User.SignIn("ann@x.io", Role.Admin);</c> — the test's code runs as one of the app's own users, from
///     the row up.
/// </summary>
public static class SignIns
{
#pragma warning disable CA1000 // the user's own static is the DX: User.SignIn("ann@x.io")
    extension<TUser>(TUser)
        where TUser : class, IUser
    {
        /// <summary>
        ///     Signs <paramref name="name" /> in for the rest of the test's flow as the app's sign-in would — the account's
        ///     row, written when it is missing, holding every role given — and returns that row.
        /// </summary>
        /// <remarks>
        ///     <code>
        ///     await using var database = await TestDatabase.Start&lt;AppDbContext&gt;();
        ///     var ann = User.SignIn("ann@x.io", Role.Admin);
        ///
        ///     var order = await Order.Place(OrderReference.Create("PO-1"));
        ///
        ///     Assert.Equal(ann.Id, (await Order.Find(order))!.CreatedBy);
        ///     </code>
        ///     <para>
        ///         <c>User.Current</c>, <c>Current.IsInRole</c>, <c>Current.Claim</c>, the tenant filter and the audit stamps
        ///         all see them: the principal is the one Rask.Auth issues for that row, so its tenant is the row's — sign in
        ///         inside <c>acme.Use()</c> to write a user of Acme. The same name is the same row every time; a row written
        ///         here has no password, so no sign-in form opens it. Only the test package has this overload: the app signs
        ///         in with <c>User.SignIn(email, password)</c>, which never writes a row.
        ///     </para>
        ///     <para>
        ///         Not async, so it signs in the flow of whatever calls it — the test, or the helper it calls — and a later
        ///         <c>User.SignIn</c> in the same flow signs in someone else. A page visited with <c>Rendered.Visit(url)</c> signs
        ///         in through its own app: <c>Rendered.Visit(url).As(ann)</c>.
        ///     </para>
        /// </remarks>
        /// <param name="name">What the user signs in with — their email address, or the app's <c>[SignInName]</c>.</param>
        /// <param name="roles">Roles they hold; granted when the row lacks them.</param>
        /// <returns>The user's row, as it was saved.</returns>
        /// <exception cref="InvalidOperationException">
        ///     The app's user is no Rask.Auth account, or no database is bound to the test.
        /// </exception>
        public static TUser SignIn(string name, params Role[] roles)
        {
            // The app's module initializer names its user to Rask.Auth; a test that signs in first has not loaded it yet.
            RuntimeHelpers.RunModuleConstructor(typeof(TUser).Module.ModuleHandle);
            var signIn = TestAccounts.SignIn
                         ?? throw new InvalidOperationException(
                             $"{typeof(TUser).Name}.SignIn(name) signs in as a Rask.Auth account, and this app's user is not one. " +
                             "Sign a principal of your own in with Current.UsePrincipal(principal).");
            var (user, principal) = signIn(name, roles);
            _ = Current.UsePrincipal(principal);
            return (TUser)user;
        }
    }
#pragma warning restore CA1000
}
