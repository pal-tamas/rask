using System.ComponentModel;
using Rask.Values;

namespace Rask.Auth;

/// <summary>
/// The account columns <see cref="UserAggregate{TKey}" /> gives the app's <c>User</c> and its read face (<c>UserRead</c>)
/// shows: a shape for the generators to read, which see the base's private setters no more than its private members.
/// Nothing derives from it.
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
    public abstract Moment? EmailConfirmedAt { get; protected set; }

    /// <inheritdoc cref="IAccount.PasswordChangedAt" />
    public abstract Moment? PasswordChangedAt { get; protected set; }

    /// <inheritdoc cref="IAccount.Roles" />
    public abstract IReadOnlyList<string> Roles { get; protected set; }
}
