using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Rask.Values;

/// <summary>
///     The base of a value object the app stores and uses but never shows — a partner's API key, a token it sends on:
///     <c>public sealed partial record TaApiKey : Secret;</c>, made with <c>TaApiKey.Create(typed)</c> and read with
///     <see cref="Reveal" />.
/// </summary>
/// <remarks>
///     <para>
///         <b>Encrypted at rest.</b> Rask.Data stores it as its ciphertext, through the host's ASP.NET Core Data Protection
///         key ring under a purpose of its own type's name, so the column — and a JSON column that holds one inside a value
///         object — holds nothing usable in a dump, a backup or a log of the SQL parameters. A ciphertext is different every
///         time it is written, so a query can never filter on one (RASK168).
///     </para>
///     <para>
///         <b>Never shown.</b> <see cref="ToString" />, an interpolation, <c>Convert.ToString</c>, the debugger and
///         System.Text.Json say <c>"••••"</c>, and JSON is never read into one. The read face leaves it out, and a form never
///         prefills it: an operation that takes <c>Change&lt;TaApiKey&gt;</c> gives the form an empty password field that
///         keeps the stored key unless something is typed. Read <see cref="Reveal" /> where the value is used — the request
///         to the partner — and nowhere else.
///     </para>
///     <para>
///         The generated half adds <c>Create</c>, <c>TryCreate</c>, <c>CreateOptional</c> and <c>Check</c>, as for every
///         value object. Its rules are a filled text, trimmed, and the record's own <see cref="Rules(string)" />.
///     </para>
/// </remarks>
[DebuggerDisplay("••••")]
[DebuggerTypeProxy(typeof(SecretView))]
public abstract record Secret : Value
{
    /// <summary>What a secret shows in place of what it holds.</summary>
    internal const string Masked = "••••";

    private readonly string _text;

    /// <summary>Keeps <paramref name="text" />, trimmed, once it is filled and the record's own rules accept it.</summary>
    /// <param name="text">What the secret holds; the generated constructor hands it on.</param>
    /// <exception cref="Rask.Cqrs.RaskValidationException">It is blank, or a rule refuses it.</exception>
    protected Secret(string text)
        : base(checkNow: false)
    {
        if (RowLoading.IsOn)
        {
            _text = text ?? "";
            return;
        }

        _text = (text ?? "").Trim();
        Check(_text.Length == 0 ? [Problem.Whole(ValueWords.Say(new ValueProblem(ValueProblemKind.Required)))] : null);
    }

    /// <summary>What it holds, for the one place that uses it.</summary>
    /// <returns>The text it was made from.</returns>
    public string Reveal() => _text;

    /// <summary>The mask, never what it holds — so a log line, an interpolation or an exception message does not leak it.</summary>
    /// <returns><c>"••••"</c>.</returns>
    public sealed override string ToString() => Masked;

    /// <summary>Whether <paramref name="other" /> is a secret of the same type holding the same text, compared in constant time.</summary>
    /// <param name="other">The other secret.</param>
    /// <returns><see langword="true" /> when both hold the same text.</returns>
    public virtual bool Equals(Secret? other) =>
        other is not null && base.Equals(other) &&
        CryptographicOperations.FixedTimeEquals(MemoryMarshal.AsBytes(_text.AsSpan()), MemoryMarshal.AsBytes(other._text.AsSpan()));

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(EqualityContract, StringComparer.Ordinal.GetHashCode(_text));

    /// <summary>
    ///     What is wrong with the text, if anything — its length, the characters it may hold:
    ///     <c>protected override IEnumerable&lt;Problem&gt; Rules(string key) { if (key.Length &lt; 20) yield return Problem.Whole("…"); }</c>
    /// </summary>
    /// <param name="text">The text as it is kept: trimmed, and filled.</param>
    /// <returns>Each rule it breaks; none when it may be kept.</returns>
    /// <remarks>Asked as the value is made, never when it is loaded from a row. A problem's message never holds the text.</remarks>
    protected virtual IEnumerable<Problem> Rules(string text) => [];

    /// <summary>The record's own <see cref="Rules(string)" />, asked of a filled text.</summary>
    /// <returns>What they say.</returns>
    protected sealed override IEnumerable<Problem> Rules() => _text.Length == 0 ? [] : Rules(_text);

    /// <summary>What it converts as: the mask.</summary>
    private protected sealed override IConvertible Held => Masked;

    // What the debugger expands a secret into: the mask, never the text.
    private sealed class SecretView(Secret secret)
    {
        public string Value { get; } = secret is null ? "" : Masked;
    }
}
