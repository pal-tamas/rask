using System;
using System.IO;

namespace Rask.Generators.Globalization;

/// <summary>
///     The CLDR files <c>Rask.Core.targets</c> hands the compiler as <c>AdditionalFiles</c>: <c>build/cldr/hu.json</c> (a
///     language's money) and <c>build/cldr/hu.text.json</c> (its text), the files <c>scripts/upstream/cldr-money.py</c> and
///     <c>cldr-text.py</c> write.
/// </summary>
internal static class CldrFiles
{
    /// <summary>Whether <paramref name="path" /> is one of them: a file of a <c>cldr</c> folder named for a language.</summary>
    public static bool Is(string path) => Describe(path) is not null;

    /// <summary>The language and whether it is the text file, or null where <paramref name="path" /> is no CLDR file.</summary>
    public static (string Language, bool Text)? Describe(string path)
    {
        var folder = Path.GetFileName(Path.GetDirectoryName(path) ?? string.Empty);
        if (!string.Equals(folder, "cldr", StringComparison.Ordinal))
        {
            return null;
        }

        var name = Path.GetFileName(path);
        if (!name.EndsWith(".json", StringComparison.Ordinal))
        {
            return null;
        }

        var stem = name.Substring(0, name.Length - ".json".Length);
        var text = stem.EndsWith(".text", StringComparison.Ordinal);
        var language = text ? stem.Substring(0, stem.Length - ".text".Length) : stem;
        return language.Length is >= 2 and <= 8 && IsLower(language) ? (language, text) : null;
    }

    private static bool IsLower(string language)
    {
        foreach (var c in language)
        {
            if (c is not (>= 'a' and <= 'z'))
            {
                return false;
            }
        }

        return true;
    }
}
