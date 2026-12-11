using System.Text.RegularExpressions;

namespace Rask.Core.Phones;

/// <summary>
///     One of libphonenumber's patterns, made into a <see cref="Regex" /> the first time a number is held to it:
///     interpreted, never <see cref="RegexOptions.Compiled" />, which WebAssembly cannot run and which would cost
///     every region's patterns up front.
/// </summary>
/// <param name="source">The pattern as the metadata writes it.</param>
internal sealed class PhonePattern(string source)
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    private Regex? _whole;
    private Regex? _start;

    /// <summary>The pattern as the metadata writes it.</summary>
    public string Source => source;

    /// <summary>The pattern anchored at both ends, as libphonenumber's <c>matches()</c>.</summary>
    public Regex Whole => _whole ??= Create($"^(?:{source})\\z");

    /// <summary>The pattern anchored at the start only, as libphonenumber's <c>lookingAt()</c>.</summary>
    public Regex Start => _start ??= Create($"^(?:{source})");

    /// <summary>Whether all of <paramref name="digits" /> is the pattern.</summary>
    public bool Matches(string digits) => Whole.IsMatch(digits);

    /// <summary>Whether <paramref name="digits" /> begins with the pattern.</summary>
    public bool Begins(string digits) => Start.IsMatch(digits);

    /// <summary>A pattern, or none for an empty field.</summary>
    public static PhonePattern? Of(string source) => source.Length == 0 ? null : new PhonePattern(source);

    private static Regex Create(string pattern) => new(pattern, RegexOptions.CultureInvariant, Timeout);
}
