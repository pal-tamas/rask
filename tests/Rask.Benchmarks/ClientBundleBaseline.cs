using System.Globalization;
using System.Text.RegularExpressions;

namespace Rask.Benchmarks;

/// <summary>Reads <c>Baselines/client-bundle-size.csv</c>, the sizes the browser bundles are held to.</summary>
internal static partial class ClientBundleBaseline
{
    /// <summary>The baseline for each bundle: its row in the newest-dated block of the file.</summary>
    /// <remarks>
    ///     <para>
    ///         The file is a log — each refresh appends a comment that opens with its date, then a
    ///         <c>bundle,bytes</c> block — and <c>.gitattributes</c> merges it with git's <c>union</c> driver, so
    ///         two branches that each append a block both land without a conflict, in whichever order the
    ///         merge happened to take them.
    ///     </para>
    ///     <para>
    ///         So a row is dated by the first <c>yyyy-MM-dd</c> of the comment above it (an undated comment
    ///         keeps the date before it), the newest date wins, and of two rows of one day the one further down.
    ///         After a merge that is one branch's row: where the tree has grown past it the gate says so, and a
    ///         block with what is measured then goes below.
    ///     </para>
    /// </remarks>
    internal static Dictionary<string, long> Parse(string path)
    {
        var rows = new Dictionary<string, (DateOnly Date, long Bytes)>(StringComparer.Ordinal);
        var date = DateOnly.MinValue;
        var inComment = false;
        var dated = false;

        foreach (var line in File.ReadAllLines(path))
        {
            if (line.StartsWith('#'))
            {
                dated &= inComment;
                inComment = true;
                if (!dated && FirstDate(line) is { } stamped)
                {
                    date = stamped;
                    dated = true;
                }

                continue;
            }

            inComment = false;
            if (line.Length == 0 || line.StartsWith("bundle,", StringComparison.Ordinal))
            {
                continue;
            }

            var parts = line.Split(',');
            if (parts.Length < 2
                || !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var bytes))
            {
                continue;
            }

            var name = parts[0].Trim();
            if (!rows.TryGetValue(name, out var kept) || date >= kept.Date)
            {
                rows[name] = (date, bytes);
            }
        }

        return rows.ToDictionary(row => row.Key, row => row.Value.Bytes, StringComparer.Ordinal);
    }

    private static DateOnly? FirstDate(string line)
    {
        var match = IsoDate().Match(line);
        return match.Success
            && DateOnly.TryParseExact(match.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;
    }

    // The committed baseline only, read once per run: no wall-clock budget to fail a slow machine on.
    [GeneratedRegex(@"\b\d{4}-\d{2}-\d{2}\b", RegexOptions.None, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex IsoDate();
}
