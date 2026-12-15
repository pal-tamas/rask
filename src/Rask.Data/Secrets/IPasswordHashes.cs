namespace Rask.Data;

/// <summary>
///     What a <see cref="Rask.Values.Password" /> column is hashed and checked with. Rask.Server registers Rask.Auth's
///     hasher — PBKDF2 by default, reading bcrypt and ASP.NET Core Identity's hashes too; register your own only to hash
///     some other way.
/// </summary>
public interface IPasswordHashes
{
    /// <summary>The hash to store in place of <paramref name="password" />, under a new random salt.</summary>
    /// <param name="password">The password as it was typed.</param>
    /// <returns>Its hash.</returns>
    string Hash(string password);

    /// <summary>Whether <paramref name="typed" /> is the password <paramref name="hash" /> was made from.</summary>
    /// <param name="hash">A hash <see cref="Hash" /> made, or one stored before in a format it reads.</param>
    /// <param name="typed">What was typed.</param>
    /// <returns><see langword="true" /> when it matches.</returns>
    bool Verify(string hash, string typed);
}
