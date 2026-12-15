using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Rask.Values;

/// <summary>
///     The base of a value object that holds a password — typed in, or stored as its hash:
///     <c>public sealed partial record UserPassword(string Value) : Password(Value, MaxLength: 64, New: true);</c>
/// </summary>
/// <remarks>
///     <para>
///         Its rules are its lengths, its pattern and its own <c>Rules()</c>; it is never trimmed unless declared
///         <c>Trim: true</c>, since a blank is part of a password. A control bound to it is an
///         <c>&lt;input type="password" autocomplete="current-password"&gt;</c>, or <c>autocomplete="new-password"</c>
///         for one declared <c>New: true</c> — the password a reader chooses rather than the one they sign in with.
///     </para>
///     <para>
///         <b>Stored as its hash.</b> An aggregate holds one as it holds any value —
///         <c>public UserPassword Password { get; private set; }</c> — and Rask.Data writes the hash to the column, never
///         the password: the host's hasher (Rask.Auth's — PBKDF2, reading bcrypt and ASP.NET Core Identity's hashes too).
///         One read back holds the hash alone, so <see cref="Matches" /> is the one question to ask of it:
///         <c>public bool Accepts(string typed) =&gt; Password.Matches(typed);</c>. A form over an operation that takes one
///         draws an empty password input; left empty it keeps the stored hash.
///     </para>
///     <para>
///         It never shows what it holds: <see cref="Text.ToString" /> and the debugger say <c>"••••"</c>, so a log line
///         or an interpolation does not leak it, and the read face leaves it out. A query's or a command's result, or an
///         event, that carries one is RASK176. Read <see cref="Text.Value" /> only where it is checked or hashed by
///         hand — of one read back from the store it is the hash.
///     </para>
/// </remarks>
[DebuggerDisplay("••••")]
[DebuggerTypeProxy(typeof(PasswordView))]
public abstract record Password : Text
{
    /// <summary>What a password shows in place of its text.</summary>
    internal const string Masked = "••••";

    /// <summary>Keeps <paramref name="Value" /> once the rules the other arguments declare accept it.</summary>
    /// <param name="Value">The password as typed; the derived record's own positional parameter.</param>
    /// <param name="MaxLength">The most characters it may hold; 0 for no limit.</param>
    /// <param name="MinLength">The fewest characters it must hold; 0 for none beyond being filled.</param>
    /// <param name="Pattern">A regular expression it must match, or null.</param>
    /// <param name="Message">
    ///     What a password that breaks a rule declared here — its lengths, its <paramref name="Pattern" /> — is told,
    ///     said once; or null for the framework's words for each.
    /// </param>
    /// <param name="Trim">Whether surrounding blanks are cut off: not unless declared, since they are part of it.</param>
    /// <param name="Upper">Whether it is kept in capitals.</param>
    /// <param name="Lower">Whether it is kept in small letters; never with <paramref name="Upper" />.</param>
    /// <param name="Required">Whether it must be filled.</param>
    /// <param name="New">
    ///     Whether it is a password the reader chooses (sign-up, change) rather than the one they sign in with: its input
    ///     says <c>autocomplete="new-password"</c>, so a password manager offers to make one.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">A length is negative, the fewest exceed the most, or it is declared both <c>Upper</c> and <c>Lower</c>.</exception>
    /// <exception cref="UnprocessableContent">A rule refuses the password.</exception>
#pragma warning disable IDE1006 // PascalCase on purpose: the declaration reads `Password(Value, MinLength: 8, New: true)`, like an attribute's named argument
    protected Password(
        string Value, int MaxLength = 0, int MinLength = 0, string? Pattern = null, string? Message = null, bool Trim = false, bool Upper = false,
        bool Lower = false, bool Required = true, bool New = false)
#pragma warning restore IDE1006
        : base(Value, new TextDeclared(MaxLength, MinLength, Pattern, Message, Trim, Upper, Lower, Required, New ? TextKind.NewPassword : TextKind.Password))
    {
    }

    // The hash the store holds, for a password read back from it; null for one as it was typed.
    private string? _hash;

    /// <summary>
    ///     How a stored hash is checked against what was typed. Set by Rask.Data's column converter, the one maker of a
    ///     password read back from the store, before it makes the first.
    /// </summary>
    internal static Func<string, string, bool>? Verifier { get; set; }

    /// <summary>The hash a password read back from the store holds; null for one as it was typed, which is hashed when saved.</summary>
    internal string? StoredHash => _hash;

    /// <summary>
    ///     Whether <paramref name="typed" /> is this password: checked against the stored hash for one read back from the
    ///     store, compared in constant time for one as it was typed.
    /// </summary>
    /// <param name="typed">What was typed, as it was typed.</param>
    /// <returns><see langword="true" /> when it is the password.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="typed" /> is null.</exception>
    /// <exception cref="InvalidOperationException">A stored password is asked where no hasher was set up.</exception>
    public bool Matches(string typed)
    {
        ArgumentNullException.ThrowIfNull(typed);
        if (_hash is { } hash)
        {
            var verify = Verifier ?? throw new InvalidOperationException(
                "A stored password was asked whether it matches, but no hasher is set up to check it: Rask.Data sets one as it reads the column.");
            return verify(hash, typed);
        }

        return CryptographicOperations.FixedTimeEquals(MemoryMarshal.AsBytes(Value.AsSpan()), MemoryMarshal.AsBytes(typed.AsSpan()));
    }

    /// <summary>Marks this password, just made from the column, as the hash it is.</summary>
    /// <param name="hash">The hash, as stored.</param>
    internal void Keep(string hash) => _hash = hash;

    private protected sealed override string Shown() => Masked;

    // What the debugger expands a password into: the mask, never the text.
    private sealed class PasswordView(Password password)
    {
        public string Value { get; } = password is null ? "" : Masked;
    }
}
