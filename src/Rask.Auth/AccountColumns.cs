using System.ComponentModel;
using Rask.Values;

namespace Rask.Auth;

/// <summary>
/// The account columns the build generates into the app's <c>User</c> and shows on its read face (<c>UserRead</c>): a shape
/// for the generators to read, which cannot see what another generator writes. Nothing derives from it.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public abstract class AccountColumns
{
    /// <summary>Not made: a shape only.</summary>
    private protected AccountColumns()
    {
    }

    /// <inheritdoc cref="IAccount.Email" />
    public abstract string Email { get; protected set; }

    /// <inheritdoc cref="IAccount.EmailConfirmedAt" />
    public abstract Timestamp? EmailConfirmedAt { get; protected set; }

    /// <inheritdoc cref="IAccount.PasswordChangedAt" />
    public abstract Timestamp? PasswordChangedAt { get; protected set; }

    /// <inheritdoc cref="IAccount.Roles" />
    public abstract IReadOnlyList<string> Roles { get; protected set; }
}
