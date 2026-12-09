namespace Rask.Data;

/// <summary>
///     Says which of the app's aggregates is its user: the row <c>User.Current</c> returns.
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
///         A user keyed by an <see cref="int" /> or a <see cref="long" /> — a users table older than Rask — is an account
///         too: the store numbers it, and Rask carries it as the <see cref="Guid" /> that holds the number.
///     </para>
///     <para>
///         <c>User.Current</c> is then that user's read face (<c>UserRead?</c>), <see langword="null" /> when nobody is
///         signed in, and <c>User.Current?.Id</c> their id — free, as the row is read ahead of the work. A signed-in
///         user whose row is gone throws rather than reading as nobody.
///     </para>
///     <para>
///         One aggregate per app says it, keyed like the tenant: a <see cref="Guid" />, an <see cref="int" />, a
///         <see cref="long" />, a <see cref="string" /> holding a <see cref="Guid" />, or a typed id over a
///         <see cref="Guid" />, an <see cref="int" /> or a <see cref="long" /> — which <c>User.Current?.Id</c> returns
///         and <c>Current.UseUser</c> takes.
///     </para>
/// </remarks>
public interface IUser;
