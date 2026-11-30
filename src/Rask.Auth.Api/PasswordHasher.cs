using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Rask.Auth;

/// <summary>
/// Hashes and checks passwords.
/// </summary>
/// <remarks>
/// <para>
/// Three formats are read: Rask's PBKDF2 (<c>$rask$pbkdf2-sha256$&lt;iterations&gt;$&lt;salt&gt;$&lt;hash&gt;</c>), bcrypt, and ASP.NET
/// Core Identity's V3 blob, so rows copied over from <c>AspNetUsers</c> keep working. New hashes use
/// <see cref="AuthOptions.PasswordHashing" />, and a match in any other format or under weaker parameters asks to be
/// rehashed.
/// </para>
/// <para>
/// PBKDF2 at 600,000 iterations is OWASP's recommendation and needs no dependency. bcrypt comes from BCrypt.Net-Next.
/// </para>
/// </remarks>
internal sealed class PasswordHasher
{
    /// <summary>The PBKDF2 work factor new hashes are made with.</summary>
    internal const int DefaultIterations = 600_000;

    /// <summary>bcrypt reads only this many bytes of a password.</summary>
    internal const int BcryptMaximumBytes = 72;

    private const string Pbkdf2Prefix = "$rask$pbkdf2-sha256$";
    private const int SaltBytes = 16;
    private const int HashBytes = 32;

    // Identity V3: 0x01 | prf (uint32 BE) | iterations (uint32 BE) | salt length (uint32 BE) | salt | subkey.
    private const byte IdentityV3Marker = 0x01;
    private const int IdentityV3HeaderBytes = 13;

    private readonly Lazy<string> _dummy;

    /// <summary>Creates a hasher.</summary>
    /// <param name="algorithm">What new hashes are made with.</param>
    /// <param name="bcryptWorkFactor">The bcrypt cost, when <paramref name="algorithm" /> is bcrypt.</param>
    /// <param name="iterations">The PBKDF2 iteration count. Tests use fewer.</param>
    internal PasswordHasher(
        PasswordHashing algorithm = PasswordHashing.Pbkdf2,
        int bcryptWorkFactor = AuthOptions.DefaultBcryptWorkFactor,
        int iterations = DefaultIterations)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iterations, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(bcryptWorkFactor, 4);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bcryptWorkFactor, 31);

        Algorithm = algorithm;
        BcryptWorkFactor = bcryptWorkFactor;
        Iterations = iterations;
        _dummy = new Lazy<string>(() => Hash(Convert.ToBase64String(RandomNumberGenerator.GetBytes(18))));
    }

    /// <summary>What new hashes are made with.</summary>
    internal PasswordHashing Algorithm { get; }

    /// <summary>The bcrypt cost new bcrypt hashes are made with.</summary>
    internal int BcryptWorkFactor { get; }

    /// <summary>The PBKDF2 iteration count new PBKDF2 hashes are made with.</summary>
    internal int Iterations { get; }

    /// <summary>Why <paramref name="password" /> cannot be hashed by the configured algorithm, or <see langword="null" />.</summary>
    /// <param name="password">The password.</param>
    /// <returns>A message for the person choosing it, or <see langword="null" /> when it is fine.</returns>
    public string? Refuse(string password) =>
        Algorithm == PasswordHashing.Bcrypt && Encoding.UTF8.GetByteCount(password) > BcryptMaximumBytes
            ? $"Passwords must be at most {BcryptMaximumBytes} bytes."
            : null;

    /// <summary>Hashes <paramref name="password" /> under a new random salt.</summary>
    /// <param name="password">The password.</param>
    /// <returns>The encoded hash.</returns>
    public string Hash(string password)
    {
        ArgumentNullException.ThrowIfNull(password);

        if (Algorithm == PasswordHashing.Bcrypt)
        {
            return BCrypt.Net.BCrypt.HashPassword(password, BcryptWorkFactor);
        }

        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashBytes);

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Pbkdf2Prefix}{Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}");
    }


    /// <summary>Checks <paramref name="password" /> against <paramref name="encoded" />.</summary>
    /// <param name="encoded">The stored hash.</param>
    /// <param name="password">The password that was typed.</param>
    /// <returns>Whether it matched, and whether the hash should be renewed.</returns>
    public PasswordCheck Verify(string? encoded, string password)
    {
        ArgumentNullException.ThrowIfNull(password);

        if (string.IsNullOrEmpty(encoded) || !Matches(encoded, password))
        {
            return PasswordCheck.Failed;
        }

        return IsOutdated(encoded) ? PasswordCheck.SuccessRehashNeeded : PasswordCheck.Success;
    }

    /// <summary>
    /// Whether <paramref name="encoded" /> is not what <see cref="Hash" /> makes now: another format, or the configured one
    /// under weaker parameters. Read from the hash alone, so it needs no password.
    /// </summary>
    /// <param name="encoded">The stored hash.</param>
    /// <returns><see langword="true" /> when a matching password should be hashed again.</returns>
    public bool IsOutdated(string encoded)
    {
        ArgumentNullException.ThrowIfNull(encoded);

        if (encoded.StartsWith(Pbkdf2Prefix, StringComparison.Ordinal))
        {
            return Algorithm != PasswordHashing.Pbkdf2
                   || ReadPbkdf2(encoded) is not { } stored
                   || stored.Iterations < Iterations
                   || stored.Hash.Length != HashBytes
                   || stored.Salt.Length != SaltBytes;
        }

        // Identity's format is read so existing rows keep working, never written: a match is always rehashed.
        return !IsBcrypt(encoded) || Algorithm != PasswordHashing.Bcrypt || BcryptCost(encoded) < BcryptWorkFactor;
    }

    /// <summary>
    /// Spends the same work as a real check, against nothing. Called for an address with no account, so answering takes
    /// as long as it does for one that has.
    /// </summary>
    /// <param name="password">The password that was typed.</param>
    public void VerifyNothing(string password) => _ = Verify(_dummy.Value, password);

    private static bool Matches(string encoded, string password)
    {
        if (encoded.StartsWith(Pbkdf2Prefix, StringComparison.Ordinal))
        {
            return MatchesPbkdf2(encoded, password);
        }

        return IsBcrypt(encoded) ? MatchesBcrypt(encoded, password) : MatchesIdentityV3(encoded, password);
    }

    private static bool MatchesPbkdf2(string encoded, string password)
    {
        if (ReadPbkdf2(encoded) is not { } stored)
        {
            return false;
        }

        var actual = Rfc2898DeriveBytes.Pbkdf2(password, stored.Salt, stored.Iterations, HashAlgorithmName.SHA256, stored.Hash.Length);
        return CryptographicOperations.FixedTimeEquals(actual, stored.Hash);
    }

    // $rask$pbkdf2-sha256$<iterations>$<salt>$<hash>, or null for a value that only starts like one.
    private static Pbkdf2Parts? ReadPbkdf2(string encoded)
    {
        var parts = encoded[Pbkdf2Prefix.Length..].Split('$');
        if (parts.Length != 3
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var iterations)
            || iterations < 1)
        {
            return null;
        }

        try
        {
            var salt = Convert.FromBase64String(parts[1]);
            var hash = Convert.FromBase64String(parts[2]);
            return hash.Length == 0 ? null : new Pbkdf2Parts(iterations, salt, hash);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static bool MatchesBcrypt(string encoded, string password)
    {
        try
        {
            return BCrypt.Net.BCrypt.Verify(password, encoded);
        }
        catch (Exception exception) when (
            exception is BCrypt.Net.SaltParseException or BCrypt.Net.BcryptAuthenticationException
                or BCrypt.Net.HashInformationException or ArgumentException or FormatException)
        {
            // A stored value that looks like bcrypt but is not parses no further. Checking a password is not the
            // place to throw: it fails closed, like every other unreadable hash.
            return false;
        }
    }

    private static bool MatchesIdentityV3(string encoded, string password)
    {
        byte[] blob;
        try
        {
            blob = Convert.FromBase64String(encoded);
        }
        catch (FormatException)
        {
            return false;
        }

        if (blob.Length < IdentityV3HeaderBytes || blob[0] != IdentityV3Marker)
        {
            return false;
        }

        var prf = BinaryPrimitives.ReadUInt32BigEndian(blob.AsSpan(1));
        var iterations = BinaryPrimitives.ReadUInt32BigEndian(blob.AsSpan(5));
        var saltLength = BinaryPrimitives.ReadUInt32BigEndian(blob.AsSpan(9));

        HashAlgorithmName? algorithm = prf switch
        {
            0 => HashAlgorithmName.SHA1,
            1 => HashAlgorithmName.SHA256,
            2 => HashAlgorithmName.SHA512,
            _ => null,
        };

        if (algorithm is not { } name
            || iterations is 0 or > int.MaxValue
            || saltLength < 8
            || IdentityV3HeaderBytes + (long)saltLength >= blob.Length)
        {
            return false;
        }

        var salt = blob.AsSpan(IdentityV3HeaderBytes, (int)saltLength).ToArray();
        var expected = blob.AsSpan(IdentityV3HeaderBytes + (int)saltLength);
        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, (int)iterations, name, expected.Length);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    // $2a$10$…, $2b$12$…, $2y$12$… — the cost is the two digits after the second '$'.
    private static bool IsBcrypt(string encoded) =>
        encoded.Length == 60
        && encoded[0] == '$'
        && encoded[1] == '2'
        && encoded[3] == '$'
        && encoded[6] == '$';

    private static int BcryptCost(string encoded) =>
        int.TryParse(encoded.AsSpan(4, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var cost) ? cost : 0;

    // A stored PBKDF2 hash, read back into what it was made from.
    private readonly record struct Pbkdf2Parts(int Iterations, byte[] Salt, byte[] Hash);
}
