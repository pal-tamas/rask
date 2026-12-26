using System;
using System.Text;
using System.Text.RegularExpressions;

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

    private static readonly Regex Member = new(
        "^(?<language>[A-Z][a-z]{1,7})(?<script>[A-Z][a-z]{3})?(?<region>[A-Z]{2}|[0-9]{3})?(?<variant>[A-Z][a-z0-9]{4,7})?$",
        RegexOptions.CultureInvariant);

    /// <summary>The language a member names — <c>"en"</c> for <c>EnGB</c> — or null where the name is no culture's.</summary>
    public static string? LanguageOf(string member)
    {
        var match = Member.Match(member);
        return match.Success ? match.Groups["language"].Value.ToLowerInvariant() : null;
    }

    /// <summary>The tag a member names — <c>"en-GB"</c> for <c>EnGB</c> — or null where the name is no culture's.</summary>
    public static string? TagOf(string member)
    {
        var match = Member.Match(member);
        if (!match.Success)
        {
            return null;
        }

        var tag = new StringBuilder(match.Groups["language"].Value.ToLowerInvariant());
        if (match.Groups["script"].Success)
        {
            tag.Append('-').Append(match.Groups["script"].Value);
        }

        if (match.Groups["region"].Success)
        {
            tag.Append('-').Append(match.Groups["region"].Value);
        }

        if (match.Groups["variant"].Success)
        {
            tag.Append('-').Append(match.Groups["variant"].Value.ToLowerInvariant());
        }

        return tag.ToString();
    }

    /// <summary>
    ///     The member a tag would be named by, in any letter case and with <c>_</c> or <c>-</c> between its subtags —
    ///     <c>"en-gb"</c> is <c>EnGB</c> — or null where it is no well-formed tag. Whether such a member exists is the
    ///     culture type's to say.
    /// </summary>
    public static string? MemberOf(string tag)
    {
        var parts = tag.Trim().Split('-', '_');
        if (parts.Length == 0 || parts[0].Length is < 2 or > 8 || !IsLetters(parts[0]))
        {
            return null;
        }

        var name = new StringBuilder(Capitalised(parts[0]));
        for (var i = 1; i < parts.Length; i++)
        {
            var part = parts[i];
            if (part.Length == 4 && IsLetters(part))
            {
                name.Append(Capitalised(part));
            }
            else if ((part.Length == 2 && IsLetters(part)) || (part.Length == 3 && IsDigits(part)))
            {
                name.Append(part.ToUpperInvariant());
            }
            else if (part.Length is >= 5 and <= 8)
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

    private static string Capitalised(string part) =>
        char.ToUpperInvariant(part[0]) + part.Substring(1).ToLowerInvariant();

    private static bool IsLetters(string part)
    {
        foreach (var c in part)
        {
            if (c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsDigits(string part)
    {
        foreach (var c in part)
        {
            if (c is not (>= '0' and <= '9'))
            {
                return false;
            }
        }

        return true;
    }
}
