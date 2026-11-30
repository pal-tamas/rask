using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace Rask.Auth;

/// <summary>
/// A password as it is stored: its hash, never the password — <c>public PasswordHash Password { get; private set; }</c>
/// on an aggregate of the app's own, made with <see cref="Of" /> and checked with <see cref="Accepts" />.
/// </summary>
/// <remarks>
/// <para>
/// It hashes and checks with Rask.Auth's own hasher, so it reads every format the built-in sign-in reads — Rask's PBKDF2,
/// bcrypt (<c>$2a$</c>, <c>$2b$</c>, <c>$2y$</c>) and ASP.NET Core Identity's V3 — and makes new hashes the way
/// <see cref="AuthOptions.PasswordHashing" /> says, at its configured cost. Outside an app that calls
/// <c>AddRaskAuth</c> that is PBKDF2-HMAC-SHA256 at 600,000 iterations. A hash in another format, or under weaker
/// parameters, says <see cref="NeedsRehash" />, so an aggregate renews it on the sign-in that proves the password:
/// <code>
/// public bool SignsInWith(string typed)
/// {
///     if (!Password.Accepts(typed)) return false;
///     if (Password.NeedsRehash) Password = PasswordHash.Of(typed);
///     return true;
/// }
/// </code>
/// </para>
/// <para>
/// It never shows the hash: <see cref="ToString" />, the debugger and JSON say <c>"••••"</c>, the read face leaves it out,
/// and a form has no field for it. It is stored as a text column of the hash (at most 256 characters), through
/// <see cref="PasswordHashConverter" />, which the generated model registers for every aggregate that holds one.
/// </para>
/// </remarks>
[DebuggerDisplay("••••")]
[JsonConverter(typeof(MaskedJsonConverter<PasswordHash>))]
public sealed class PasswordHash : IEquatable<PasswordHash>
{
    /// <summary>The most characters a stored hash holds: room for every format it reads, Identity's longest included.</summary>
    internal const int MaxLength = 256;

    private PasswordHash(string encoded) => Encoded = encoded;

    /// <summary>Whether this hash should be made again from the password the next time it is typed and accepted.</summary>
    /// <remarks>
    /// <see langword="true" /> for a format other than the configured one (bcrypt under PBKDF2, Identity's always), and
    /// for the configured one under weaker parameters — fewer iterations, a lower bcrypt cost.
    /// </remarks>
    public bool NeedsRehash => PasswordHashers.Current.IsOutdated(Encoded);

    // The hash text the column holds. Internal: nothing that reads a value's public members can reach it.
    internal string Encoded { get; }

    /// <summary>Hashes <paramref name="password" /> under a new random salt: <c>Password = PasswordHash.Of(typed);</c></summary>
    /// <param name="password">The password as it was typed.</param>
    /// <returns>Its hash.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="password" /> is null.</exception>
    /// <exception cref="ArgumentException">
    /// bcrypt is configured and <paramref name="password" /> is longer than the 72 bytes bcrypt reads.
    /// </exception>
    public static PasswordHash Of(string password) => Hashed(password, PasswordHashers.Current);

    /// <summary>Whether <paramref name="typed" /> is the password this is the hash of, compared in constant time.</summary>
    /// <param name="typed">The password that was typed.</param>
    /// <returns><see langword="true" /> when it matches.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="typed" /> is null.</exception>
    public bool Accepts(string typed) => PasswordHashers.Current.Verify(Encoded, typed) != PasswordCheck.Failed;

    /// <summary>Whether both are the same hash text.</summary>
    /// <param name="left">One hash.</param>
    /// <param name="right">The other.</param>
    /// <returns><see langword="true" /> when they are equal.</returns>
    public static bool operator ==(PasswordHash? left, PasswordHash? right) => Equals(left, right);

    /// <summary>Whether they differ.</summary>
    /// <param name="left">One hash.</param>
    /// <param name="right">The other.</param>
    /// <returns><see langword="true" /> when they are not equal.</returns>
    public static bool operator !=(PasswordHash? left, PasswordHash? right) => !Equals(left, right);

    /// <summary>The mask, never the hash — so a log line or an interpolation does not leak it.</summary>
    /// <returns><c>"••••"</c>.</returns>
    public override string ToString() => MaskedJsonConverter<PasswordHash>.Masked;

    /// <summary>Whether <paramref name="other" /> is the same hash text, compared in constant time.</summary>
    /// <param name="other">The other hash.</param>
    /// <returns><see langword="true" /> when they are equal.</returns>
    public bool Equals(PasswordHash? other) =>
        other is not null && CryptographicOperations.FixedTimeEquals(
            MemoryMarshal.AsBytes(Encoded.AsSpan()), MemoryMarshal.AsBytes(other.Encoded.AsSpan()));

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as PasswordHash);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Encoded);

    // With the hasher in hand: Rask.Auth's own flows, and tests that hash at a cost they can afford.
    internal static PasswordHash Hashed(string password, PasswordHasher hasher)
    {
        ArgumentNullException.ThrowIfNull(password);

        if (hasher.Refuse(password) is { } problem)
        {
            throw new ArgumentException(problem, nameof(password));
        }

        return new PasswordHash(hasher.Hash(password));
    }

    // A hash as the column holds it, read back as it was written.
    internal static PasswordHash Stored(string encoded) => new(encoded);
}
