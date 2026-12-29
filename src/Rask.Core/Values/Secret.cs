using System.Diagnostics;

namespace Rask.Values;

/// <summary>
///     The base of a value object the app stores and uses but never shows — an API key, a token a partner issued:
///     <c>public sealed partial record CarrierApiKey(string Value) : Secret;</c>
/// </summary>
/// <remarks>
///     <para>
///         <b>Stored encrypted.</b> An aggregate holds one as it holds any value —
///         <c>public CarrierApiKey? ApiKey { get; private set; }</c> — and Rask.Data writes its ciphertext, through the
///         host's ASP.NET Core Data Protection key ring, to the column and to a JSON column that holds one inside a value
///         object. A dump, a backup or a log of the SQL parameters shows nothing usable. Keep the key ring as long as the
///         data: a ciphertext is only readable with the keys that wrote it.
///     </para>
///     <para>
///         <b>Read where it is used.</b> <see cref="Reveal" /> hands the plain value to the one place that sends it — the
///         request to the partner: <c>var key = ApiKey?.Reveal();</c>.
///     </para>
///     <para>
///         <b>Never shown.</b> <see cref="ToString" />, the debugger and System.Text.Json say <c>"••••"</c>, so a log line,
///         an exception's text, a problem details body, an API response or an interpolation does not leak it, and JSON is
///         never read into one — a job's stored command or a cache entry cannot carry it; the read face leaves it out, and a result or
///         an event that carries one is RASK176. A form over an operation that takes one draws an empty password input:
///         left empty it keeps the stored value, a value typed in replaces it, and the × of a nullable member clears it on
///         save.
///     </para>
/// </remarks>
[DebuggerDisplay("••••")]
[DebuggerTypeProxy(typeof(SecretView))]
public abstract record Secret
{
    /// <summary>What a secret shows in place of what it holds.</summary>
    internal const string Masked = "••••";

    /// <summary>What it holds: the derived record's own positional <c>Value</c>. Read it through <see cref="Reveal" />.</summary>
    public abstract string Value { get; init; }

    /// <summary>What it holds, for the one place that uses it.</summary>
    /// <returns>The plain value.</returns>
    public string Reveal() => Value;

    /// <summary>The mask, never what it holds — so a log line or an interpolation does not leak it.</summary>
    /// <returns><c>"••••"</c>.</returns>
    public sealed override string ToString() => Masked;

    // What the debugger expands a secret into: the mask, never the text.
    private sealed class SecretView(Secret secret)
    {
        public string Value { get; } = secret is null ? "" : Masked;
    }
}
