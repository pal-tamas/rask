using Rask.Data;
using Rask.Values;

namespace Rask.Auth;

/// <summary>
/// What Rask.Auth does to an account's credentials — each one an <see cref="AccountWrite" /> the user's generated
/// <see cref="IAccount.Write" /> applies — and what it reads off them.
/// </summary>
internal static class AccountCredentials
{
    /// <summary>Normalizes an address the way <see cref="IAccount.Email" /> stores it: trimmed and lower-cased.</summary>
    /// <param name="email">The address as typed.</param>
    /// <returns>The normalized address.</returns>
    internal static string NormalizeEmail(string email)
    {
        ArgumentNullException.ThrowIfNull(email);
        return email.Trim().ToLowerInvariant();
    }

    extension(IAccount user)
    {
        // The tenant the principal carries, or null for a user of none — an administrator, or any user of an account type
        // that says no IBelongsTo<Tenant>: nothing keeps such accounts apart, so none of them may act in a tenant (RASK375).
        internal Guid? CarriedTenant =>
            user.TenantKey == Guid.Empty || !AccountTenancy.Declares(user.GetType()) ? null : user.TenantKey;
    }

    // Empty for an account that signs in by name: the app's own setter (IAuth.Register's apply) has written the name.
    internal static void Register(this IAccount user, string email, string passwordHash) =>
        user.Write(AccountWrite.Registering(email.Length == 0 ? "" : NormalizeEmail(email), PasswordHash.Stored(passwordHash)));

    // Raised once the new row is saved, not as it is made: a numbered account has its id only after the identity column
    // numbered it, and an event naming user 0 would name nobody.
    internal static void Announce(this IAccount user) =>
        user.Write(AccountWrite.Announcing(new UserRegistered(user.AccountId, user.Email)));

    internal static void ChangePasswordHash(this IAccount user, string passwordHash, Timestamp now) =>
        user.Write(AccountWrite.PasswordChanged(PasswordHash.Stored(passwordHash), now));

    // A rehash on sign-in is the same password under stronger parameters, so it is not a password change.
    internal static void Rehash(this IAccount user, string passwordHash) =>
        user.Write(AccountWrite.Rehashed(PasswordHash.Stored(passwordHash)));

    internal static void ConfirmEmail(this IAccount user, Timestamp now)
    {
        if (user.EmailConfirmedAt is null)
        {
            user.Write(AccountWrite.Confirmed(now, new EmailConfirmed(user.AccountId, user.Email)));
        }
    }

    internal static void ResetPassword(this IAccount user, string passwordHash, Timestamp now) =>
        user.Write(AccountWrite.PasswordChanged(PasswordHash.Stored(passwordHash), now, new PasswordReset(user.AccountId)));

    // A new address is not a proved one: it is confirmed again, by whoever reads mail sent to it.
    internal static void ChangeEmail(this IAccount user, string normalized)
    {
        if (!string.Equals(user.Email, normalized, StringComparison.Ordinal))
        {
            user.Write(AccountWrite.Readdressed(normalized));
        }
    }

    // Checked here rather than where the principal is built, so sign-in and a resumed session refuse the same way.
    internal static OwnClaim[] OwnClaims(this IAccount user)
    {
        var claims = new List<OwnClaim>();
        foreach (var claim in user.Claims())
        {
            if (AuthPrincipal.Issues(claim.Type))
            {
                throw new InvalidOperationException(
                    $"{user.GetType().Name}.Claims() returned a '{claim.Type}' claim, which Rask.Auth issues itself. "
                    + "Give roles with GrantRole, and leave the id, name, address, session and tenant to the account.");
            }

            claims.Add(new OwnClaim(claim.Type, claim.Value));
        }

        return [.. claims];
    }
}
