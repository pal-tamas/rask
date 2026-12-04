namespace Rask.Data;

/// <summary>
///     Says which of the app's aggregates is its user: the row <c>Current.User</c> returns.
/// </summary>
/// <remarks>
///     <para>
///         Nothing to implement — the interface is the declaration, read by the build. In an app that signs people in
///         with Rask.Auth the build also generates the account into it — <c>Email</c>, <c>Password</c> (its hash),
///         <c>EmailConfirmedAt</c>, <c>PasswordChangedAt</c>, <c>Roles</c>, <c>GrantRole</c> — so it is declared
///         <c>partial</c> (RASK240 says so otherwise):
///         <code>
/// public sealed partial class User : Aggregate&lt;UserId&gt;, IUser { … }
///         </code>
///         A user keyed by an <see cref="int" /> or a <see cref="long" /> is one the app keeps itself: it gets no account.
///     </para>
///     <para>
///         <c>Current.User</c> is then that user's read face (<c>UserRead?</c>), looked up by <c>Current.UserId</c>,
///         and <c>Current.RequiredUser</c> the same row or a thrown exception when nobody is signed in. A signed-in
///         user whose row is gone throws rather than reading as nobody. <c>User.Current</c> is the same row, read off the
///         user type itself.
///     </para>
///     <para>
///         One aggregate per app says it, keyed like the tenant: a <see cref="Guid" />, an <see cref="int" />, a
///         <see cref="long" />, a <see cref="string" /> holding a <see cref="Guid" />, or a typed id over a
///         <see cref="Guid" />, an <see cref="int" /> or a <see cref="long" /> — which <c>Current.UserId</c> and
///         <c>Current.UseUser</c> then take and return.
///     </para>
/// </remarks>
public interface IUser;
