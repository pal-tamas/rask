using System.Linq;
using System.Text;

namespace Rask.Generators.Shared;

// The other way, tag to member, which only the analyzers ask (RASK377: `culture: "hu"` is `Culture.Hu`) — kept out of
// the assemblies that only read a member back (Rask.Batteries.Generators' design-time factory).
internal static partial class CultureMembers
{
    private static readonly char[] Separators = ['-', '_'];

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

    private static string Capitalised(string part) =>
        char.ToUpperInvariant(part[0]) + part.Substring(1).ToLowerInvariant();

    private static bool IsLetter(char c) => IsLower(c) || IsUpper(c);

    private static bool IsLetterOrDigit(char c) => IsLetter(c) || IsDigit(c);
}
