namespace Rask.Data;

/// <summary>
///     The app's user: the row <c>User.Current</c> returns — <c>public sealed class User : UserAggregate&lt;UserId&gt;</c>.
///     An app that signs people in with Rask.Auth derives from its <c>AccountAggregate&lt;TKey&gt;</c>, which is this with
///     the account's members.
/// </summary>
/// <remarks>
///     <para>
///         One aggregate per app derives from it, keyed like the tenant: a <see cref="Guid" />, an <see cref="int" />, a
///         <see cref="long" />, a <see cref="string" /> holding a <see cref="Guid" />, or a typed id over one of the first
///         three — which <c>User.Current?.Id</c> returns and <c>Current.UseUser</c> takes. In an app with tenants it
///         declares <c>public BelongsTo&lt;Tenant&gt;? Tenant { get; }</c>: optional, as an administrator belongs to none.
///     </para>
///     <para>It replaces the retired <c>IUser</c> marker (RASK351 moves a class onto it).</para>
/// </remarks>
/// <typeparam name="TKey">The user's key.</typeparam>
public abstract class UserAggregate<TKey> : Aggregate<TKey>, IUser;
