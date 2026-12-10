using Rask.Data;

namespace Rask.Auth;

/// <summary>
/// What an app's own <c>Password</c> column is hashed and checked with: the hasher Rask.Auth's sign-in uses, so one rule
/// hashes every password the app holds and every format it reads (PBKDF2, bcrypt, Identity's V3) is still accepted.
/// </summary>
internal sealed class AuthPasswordHashes : IPasswordHashes
{
    private AuthPasswordHashes() { }

    /// <summary>The one instance: it holds nothing, and asks for the hasher of the work in progress each time.</summary>
    internal static AuthPasswordHashes Instance { get; } = new();

    public string Hash(string password) => PasswordHashers.Current.Hash(password);

    public bool Verify(string hash, string typed) => PasswordHashers.Current.Verify(hash, typed) != PasswordCheck.Failed;
}
