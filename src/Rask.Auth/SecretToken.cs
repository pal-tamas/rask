using System.Buffers.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace Rask.Auth;

/// <summary>
/// A token handed out once and kept only as its hash — an API key, an invitation, a device's session:
/// <c>public SecretToken Token { get; private set; }</c>, made with <see cref="Create" /> and looked up with
/// <see cref="Of" />.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Create" /> draws the token from <see cref="RandomNumberGenerator" /> and returns it as URL-safe text
/// (base64url, no padding: 43 characters for the default 32 bytes) for the one response that hands it out, beside the
/// value to store. What is stored is the SHA-256 of the token's text as 64 lowercase hex characters — hex rather than
/// base64, so a column under a case-insensitive collation (SQL Server's default) still tells every hash apart. A database
/// dump, a backup or a log of the SQL parameters holds nothing that opens anything.
/// </para>
/// <para>
/// A token presented later is hashed the same way and looked up by it — the query translates, as an equality of the
/// column:
/// <code>
/// var key = await db.Set&lt;ApiKey&gt;().FirstOrDefaultAsync(k =&gt; k.Token == SecretToken.Of(presented));
/// </code>
/// SHA-256 with no salt is right here and wrong for a password: the token is 128 bits of randomness or more, so there is
/// nothing to guess, and the same token has to hash the same way to be found.
/// </para>
/// <para>
/// It never shows the hash: <see cref="ToString" />, the debugger and JSON say <c>"••••"</c>, and a form has no field
/// for it. It is stored as a fixed-length column of 64 characters through <see cref="SecretTokenConverter" />, which the
/// generated model registers for every aggregate that holds one.
/// </para>
/// </remarks>
[DebuggerDisplay("••••")]
[JsonConverter(typeof(MaskedJsonConverter<SecretToken>))]
public sealed class SecretToken : IEquatable<SecretToken>, Rask.Data.IStoredHash
{
    /// <summary>The characters a stored hash holds: SHA-256, in hex.</summary>
    internal const int HashLength = SHA256.HashSizeInBytes * 2;

    /// <summary>The fewest random bytes a token is made of: 128 bits, past any guessing.</summary>
    internal const int MinimumBytes = 16;

    /// <summary>The most random bytes a token is made of: far past any need, and short enough to sit in a URL.</summary>
    internal const int MaximumBytes = 1024;

    private SecretToken(string hash) => Hash = hash;

    // The hash text the column holds. Internal: nothing that reads a value's public members can reach it.
    internal string Hash { get; }

    /// <summary>
    /// Makes a new token: <c>var (token, stored) = SecretToken.Create();</c> — hand <c>token</c> out once, keep
    /// <c>stored</c>.
    /// </summary>
    /// <param name="bytes">How many random bytes it is made of: 32 by default, at least 16.</param>
    /// <returns>The token as URL-safe text, and the value to store in its place.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bytes" /> is under 16 or over 1024.</exception>
    public static (string Token, SecretToken Stored) Create(int bytes = 32)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(bytes, MinimumBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bytes, MaximumBytes);

        var token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(bytes));
        return (token, Of(token));
    }

    /// <summary>The stored value of <paramref name="presented" />, to find or compare it by.</summary>
    /// <param name="presented">The token as it came back: a header, a link, a cookie.</param>
    /// <returns>Its hash, equal to the <c>Stored</c> that <see cref="Create" /> returned beside it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presented" /> is null.</exception>
    public static SecretToken Of(string presented)
    {
        ArgumentNullException.ThrowIfNull(presented);
        return new SecretToken(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(presented))));
    }

    /// <summary>Whether both are the hash of the same token.</summary>
    /// <param name="left">One token.</param>
    /// <param name="right">The other.</param>
    /// <returns><see langword="true" /> when they are equal.</returns>
    public static bool operator ==(SecretToken? left, SecretToken? right) => Equals(left, right);

    /// <summary>Whether they differ.</summary>
    /// <param name="left">One token.</param>
    /// <param name="right">The other.</param>
    /// <returns><see langword="true" /> when they are not equal.</returns>
    public static bool operator !=(SecretToken? left, SecretToken? right) => !Equals(left, right);

    /// <summary>The mask, never the hash — so a log line or an interpolation does not leak it.</summary>
    /// <returns><c>"••••"</c>.</returns>
    public override string ToString() => MaskedJsonConverter<SecretToken>.Masked;

    /// <summary>Whether <paramref name="other" /> is the hash of the same token, compared in constant time.</summary>
    /// <param name="other">The other token.</param>
    /// <returns><see langword="true" /> when they are equal.</returns>
    public bool Equals(SecretToken? other) =>
        other is not null && CryptographicOperations.FixedTimeEquals(
            MemoryMarshal.AsBytes(Hash.AsSpan()), MemoryMarshal.AsBytes(other.Hash.AsSpan()));

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as SecretToken);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Hash);

    /// <inheritdoc />
    static string Rask.Data.IStoredHash.HashOf(string plain) => Of(plain).Hash;

    /// <inheritdoc />
    static bool Rask.Data.IStoredHash.IsStoredHash(string stored) =>
        stored.Length == HashLength && stored.All(static c => char.IsAsciiDigit(c) || c is >= 'a' and <= 'f');

    // A hash as the column holds it, read back as it was written.
    internal static SecretToken Stored(string hash) => new(hash);
}
