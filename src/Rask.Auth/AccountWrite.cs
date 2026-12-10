using System.ComponentModel;
using Rask.Cqrs;
using Rask.Values;

namespace Rask.Auth;

/// <summary>
/// A change of an account's credentials that Rask.Auth decided on, applied by the user's generated
/// <see cref="IAccount.Write" />. Only Rask.Auth makes one, so nothing else can change a password, an address or its
/// confirmation.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class AccountWrite
{
    private AccountWrite()
    {
    }

    /// <summary>Whether the account takes a new key: a registration.</summary>
    public bool NewKey { get; private init; }

    /// <summary>The address to keep, already normalized, or <see langword="null" /> to keep the one it has.</summary>
    public string? Email { get; private init; }

    /// <summary>The password's new hash, or <see langword="null" /> to keep the one it has.</summary>
    public PasswordHash? Password { get; private init; }

    /// <summary>Whether the address is no longer confirmed.</summary>
    public bool Unconfirms { get; private init; }

    /// <summary>When the address was confirmed, or <see langword="null" /> to keep what the account says.</summary>
    public Timestamp? EmailConfirmedAt { get; private init; }

    /// <summary>When the password changed, or <see langword="null" /> to keep what the account says.</summary>
    public Timestamp? PasswordChangedAt { get; private init; }

    /// <summary>The domain event the change raises, or <see langword="null" />.</summary>
    public IEvent? Event { get; private init; }

    internal static AccountWrite Registering(string email, PasswordHash password) =>
        new() { NewKey = true, Email = email, Password = password };

    internal static AccountWrite Announcing(IEvent raised) => new() { Event = raised };

    internal static AccountWrite PasswordChanged(PasswordHash password, Timestamp now, IEvent? raised = null) =>
        new() { Password = password, PasswordChangedAt = now, Event = raised };

    internal static AccountWrite Rehashed(PasswordHash password) => new() { Password = password };

    internal static AccountWrite Confirmed(Timestamp now, IEvent raised) => new() { EmailConfirmedAt = now, Event = raised };

    internal static AccountWrite Readdressed(string email) => new() { Email = email, Unconfirms = true };
}
