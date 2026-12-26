using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Rask.Generators.Shared;

/// <summary>
///     How a <c>Rask.Values.Culture</c> member is named from its tag, and read back: the language capitalised, then each
///     subtag as BCP&#160;47 writes it (a script <c>Hant</c>, a region <c>GB</c> or <c>419</c>) with no dash, a variant
///     capitalised — <c>en-GB</c> is <c>EnGB</c>, <c>zh-Hant-TW</c> is <c>ZhHantTW</c>, <c>be-tarask</c> is <c>BeTarask</c>.
///     <c>scripts/upstream/cldr-money.py</c> writes the members by the same rule (<c>culture_member</c>).
/// </summary>
internal static class CultureMembers
{
    /// <summary>The culture type's metadata name.</summary>
    public const string TypeName = "Rask.Values.Culture";

    private static readonly char[] Separators = ['-', '_'];

    /// <summary>The language a member names — <c>"en"</c> for <c>EnGB</c> — or null where the name is no culture's.</summary>
    public static string? LanguageOf(string member) => Subtags(member) is { } subtags ? subtags[0] : null;

    /// <summary>The tag a member names — <c>"en-GB"</c> for <c>EnGB</c> — or null where the name is no culture's.</summary>
    public static string? TagOf(string member) => Subtags(member) is { } subtags ? string.Join("-", subtags) : null;

    /// <summary>
    ///     The member a tag would be named by, in any letter case and with <c>_</c> or <c>-</c> between its subtags —
    ///     <c>"en-gb"</c> is <c>EnGB</c> — or null where it is no well-formed tag. Whether such a member exists is the
    ///     culture type's to say.
    /// </summary>
    public static string? MemberOf(string tag)
    {
        var parts = tag.Trim().Split(Separators);
        if (parts[0].Length is < 2 or > 8 || !parts[0].All(IsLetter))
        {
            return null;
        }

        var name = new StringBuilder(Capitalised(parts[0]));
        foreach (var part in parts.Skip(1))
        {
            if (part.Length == 4 && part.All(IsLetter))
            {
                name.Append(Capitalised(part));
            }
            else if ((part.Length == 2 && part.All(IsLetter)) || (part.Length == 3 && part.All(IsDigit)))
            {
                name.Append(part.ToUpperInvariant());
            }
            else if (part.Length is >= 5 and <= 8 && part.All(IsLetterOrDigit))
            {
                name.Append(Capitalised(part));
            }
            else
            {
                return null;
            }
        }

        return name.ToString();
    }

    // The subtags a member spells, as the tag writes them: `ZhHantTW` is zh, Hant, TW; `CaESValencia` is ca, ES, valencia.
    // The language is a capital and its lower-case letters; then, in that order and each at most once, a script (a capital
    // and three lower-case letters), a region (two capitals, or three digits) and a variant (a capital and the four to
    // seven lower-case letters or digits that end the name).
    private static List<string>? Subtags(string member)
    {
        var length = member.Length;
        if (length < 2 || !IsUpper(member[0]))
        {
            return null;
        }

        var at = 1;
        while (at < length && IsLower(member[at]))
        {
            at++;
        }

        if (at is < 2 or > 8)
        {
            return null;
        }

        var subtags = new List<string> { member.Substring(0, at).ToLowerInvariant() };
        if (at + 4 <= length && IsUpper(member[at]) && member.Skip(at + 1).Take(3).All(IsLower)
            && (at + 4 == length || !(IsLower(member[at + 4]) || IsDigit(member[at + 4]))))
        {
            subtags.Add(member.Substring(at, 4));
            at += 4;
        }

        if (at + 2 <= length && IsUpper(member[at]) && IsUpper(member[at + 1]) && (at + 2 == length || !IsLower(member[at + 2])))
        {
            subtags.Add(member.Substring(at, 2));
            at += 2;
        }
        else if (at + 3 <= length && member.Skip(at).Take(3).All(IsDigit))
        {
            subtags.Add(member.Substring(at, 3));
            at += 3;
        }

        if (at < length && IsUpper(member[at]) && length - at is >= 5 and <= 8 && member.Skip(at + 1).All(static c => IsLower(c) || IsDigit(c)))
        {
            subtags.Add(member.Substring(at).ToLowerInvariant());
            at = length;
        }

        return at == length ? subtags : null;
    }

    private static string Capitalised(string part) =>
        char.ToUpperInvariant(part[0]) + part.Substring(1).ToLowerInvariant();

    private static bool IsLetter(char c) => IsLower(c) || IsUpper(c);

    private static bool IsLower(char c) => c is >= 'a' and <= 'z';

    private static bool IsUpper(char c) => c is >= 'A' and <= 'Z';

    private static bool IsDigit(char c) => c is >= '0' and <= '9';

    private static bool IsLetterOrDigit(char c) => IsLetter(c) || IsDigit(c);
}
