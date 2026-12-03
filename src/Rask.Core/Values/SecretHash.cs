using System.Buffers;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Rask.Values;

/// <summary>
///     The base of a value object kept only as its hash and checked, never read back — an API key the app hands out and
///     a partner presents: <c>public sealed partial record EszafAccessKey : SecretHash;</c>, made with
///     <c>EszafAccessKey.Create(key)</c> and checked with <see cref="Matches" />.
/// </summary>
/// <remarks>
///     <para>
///         <b>What is stored</b> is the SHA-256 of the key's text (trimmed, UTF-8) as 64 lowercase hex characters. SHA-256
///         with no salt is right for a key and wrong for a password: a key is machine-made randomness — the base refuses
///         one under 32 characters, and the generated <c>New()</c> draws 256 bits — so there is nothing to guess, while a
///         slow, salted hash would cost every request its CPU (a lever for anyone flooding the endpoint) and make the row
///         unfindable by its key. A person's password is <c>Rask.Auth</c>'s <c>PasswordHash</c>.
///     </para>
///     <para>
///         <b>Found without storing the key.</b> The same key always hashes the same way, so a presented key finds its row
///         by an equality of the column — <c>Where(k =&gt; k.Key == EszafAccessKey.Of(presented))</c> — and a row in hand
///         is checked with <see cref="Matches" />, in constant time. No lookup prefix is needed.
///     </para>
///     <para>
///         <b>Never shown.</b> <see cref="ToString" />, the debugger and System.Text.Json say <c>"••••"</c>; the hash itself
///         has no public member, and JSON is never read into one.
///     </para>
/// </remarks>
[DebuggerDisplay("••••")]
public abstract record SecretHash : Value
{
    /// <summary>The characters a stored hash holds: SHA-256, in hex.</summary>
    internal const int HashLength = SHA256.HashSizeInBytes * 2;

    /// <summary>The fewest characters a key holds: 128 bits of hex, past any guessing.</summary>
    internal const int MinimumLength = 32;

    // The key as it was given, only while the record's own rules are asked; never kept.
    private readonly string? _given;

    /// <summary>
    ///     Keeps the hash of <paramref name="text" />, trimmed, once it is filled, at least 32 characters long and the
    ///     record's own rules accept it; a value loaded from a row is the hash it stored.
    /// </summary>
    /// <param name="text">The key; the generated constructor hands it on.</param>
    /// <exception cref="Rask.Cqrs.RaskValidationException">It is blank, too short, or a rule refuses it.</exception>
    protected SecretHash(string text)
        : base(checkNow: false)
    {
        if (RowLoading.IsOn)
        {
            Hash = text ?? "";
            return;
        }

        var key = (text ?? "").Trim();
        Hash = HashOf(key);
        _given = key;
        try
        {
            Check(Refusal(key));
        }
        finally
        {
            _given = null;
        }
    }

    /// <summary>The hash text the column holds. Internal: nothing that reads a value's public members can reach it.</summary>
    internal string Hash { get; }

    /// <summary>Whether <paramref name="presented" /> is the key this is the hash of, compared in constant time.</summary>
    /// <param name="presented">The key as it came back: a header, a link, a form.</param>
    /// <returns><see langword="true" /> when it is the key.</returns>
    public bool Matches(string? presented)
    {
        if (presented is null)
        {
            return false;
        }

        Span<byte> given = stackalloc byte[SHA256.HashSizeInBytes];
        Digest(presented.Trim(), given);
        Span<byte> stored = stackalloc byte[SHA256.HashSizeInBytes];
        var decoded = Convert.FromHexString(Hash, stored, out _, out var written) == OperationStatus.Done &&
                      written == SHA256.HashSizeInBytes;
        return CryptographicOperations.FixedTimeEquals(given, stored) && decoded;
    }

    /// <summary>The mask, never the hash.</summary>
    /// <returns><c>"••••"</c>.</returns>
    public sealed override string ToString() => Secret.Masked;

    /// <summary>Whether <paramref name="other" /> is the hash of the same key, compared in constant time.</summary>
    /// <param name="other">The other hash.</param>
    /// <returns><see langword="true" /> when they are equal.</returns>
    public virtual bool Equals(SecretHash? other) =>
        other is not null && base.Equals(other) &&
        CryptographicOperations.FixedTimeEquals(MemoryMarshal.AsBytes(Hash.AsSpan()), MemoryMarshal.AsBytes(other.Hash.AsSpan()));

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(EqualityContract, StringComparer.Ordinal.GetHashCode(Hash));

    /// <summary>
    ///     What is wrong with the key, if anything — a prefix it must carry, the characters it may hold:
    ///     <c>protected override IEnumerable&lt;Problem&gt; Rules(string key) { if (!key.StartsWith("ta_")) yield return Problem.Whole("…"); }</c>
    /// </summary>
    /// <param name="text">The key as given, trimmed, filled and long enough.</param>
    /// <returns>Each rule it breaks; none when it may be kept.</returns>
    /// <remarks>Asked as the value is made, never when it is loaded from a row. A problem's message never holds the key.</remarks>
    protected virtual IEnumerable<Problem> Rules(string text) => [];

    /// <summary>The record's own <see cref="Rules(string)" />, asked of a key long enough.</summary>
    /// <returns>What they say.</returns>
    protected sealed override IEnumerable<Problem> Rules() =>
        _given is { Length: >= MinimumLength } given ? Rules(given) : [];

    /// <summary>What it converts as: the mask.</summary>
    private protected sealed override IConvertible Held => Secret.Masked;

    /// <summary>The hash a key is stored as: SHA-256 of its UTF-8 text, in lowercase hex.</summary>
    /// <param name="key">The key, trimmed.</param>
    /// <returns>Its 64 hex characters.</returns>
    internal static string HashOf(string key)
    {
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        Digest(key, digest);
        return Convert.ToHexStringLower(digest);
    }

    private static void Digest(string key, Span<byte> digest) => SHA256.HashData(Encoding.UTF8.GetBytes(key), digest);

    private static List<Problem>? Refusal(string key)
    {
        if (key.Length == 0)
        {
            return [Problem.Whole(ValueWords.Say(new ValueProblem(ValueProblemKind.Required)))];
        }

        return key.Length < MinimumLength
            ? [Problem.Whole(ValueWords.Say(new ValueProblem(ValueProblemKind.TooShort, MinimumLength)))]
            : null;
    }
}
