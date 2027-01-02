using Rask.Data;

namespace Rask.Auth.SignInName.Tests;

/// <summary>A user name: what the people of an app moved onto Rask sign in with.</summary>
/// <param name="Value">The name as stored.</param>
public readonly record struct Username(string Value);

/// <summary>
///     A partner the app keeps apart from the others, keyed by a <see cref="Guid" />: what the users' <c>TenantId</c> names.
///     It says no <c>ITenant</c>, as an app whose tenants have no row of their own; the users still say whose they are.
/// </summary>
public sealed class Partner : Aggregate<Guid>;

/// <summary>
///     The account of an app whose users table another framework made: keyed by a Guid kept as text, signing in by
///     user name, its passwords hashed with bcrypt, each user a partner's — or none, an administrator.
/// </summary>
/// <remarks>
///     It says <c>IBelongsTo&lt;Partner&gt;</c>: a <c>TenantId</c> without it would put users in tenants while nothing kept
///     the accounts apart (RASK375).
/// </remarks>
public sealed partial class User : Aggregate<string>, IUser, IBelongsTo<Partner>
{
    /// <summary>What the user signs in with.</summary>
    [SignInName]
    public Username Username { get; private set; }

    /// <summary>The user's full name, as the app shows it; none until it is given.</summary>
    public string? FullName { get; private set; }

    /// <summary>An empty row, for a test that writes one as the table it moved from holds it.</summary>
    /// <returns>A user with nothing set.</returns>
    public static User Blank() => new();

    /// <summary>The tenant the user belongs to, or none for an administrator: the column the table it moved from keeps.</summary>
    public Guid? TenantId { get; private set; }

    /// <summary>Moves the user into <paramref name="tenant" />.</summary>
    /// <param name="tenant">The tenant.</param>
    public void JoinTenant(Guid tenant) => TenantId = tenant;
}
