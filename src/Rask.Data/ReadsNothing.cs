namespace Rask.Data;

/// <summary>
///     Whether a query's SQL reads nothing by construction: one <c>SELECT</c> whose own <c>WHERE</c> is the false literal
///     a provider folds a predicate that cannot hold to — <c>Contains</c> over an empty list among them.
/// </summary>
/// <remarks>
///     <para>
///         EF Core folds <c>tenant = @p AND 0 = 1</c> to <c>0 = 1</c> and binds no tenant: a read of a tenant table that
///         names no tenant, which the read guard took for a leak. It is none: a <c>SELECT</c> whose outermost
///         <c>WHERE</c> is false returns no row of any table it reads — a join, a nested read, a column's subquery — and
///         an aggregate over nothing is about nothing.
///     </para>
///     <para>
///         Only that shape: the false literal as the WHOLE predicate of the outermost query, one statement, no
///         <c>UNION</c>, <c>INTERSECT</c> or <c>EXCEPT</c> beside it. A false predicate anywhere else — inside a
///         subquery, one side of an <c>OR</c> — proves nothing about the rest of the read, and is not looked at.
///     </para>
/// </remarks>
internal static class ReadsNothing
{
    // What SQL Server, PostgreSQL and SQLite write for a predicate EF Core folded to false.
    private static readonly string[] False = ["0 = 1", "1 = 0", "FALSE", "0", "CAST(0 AS bit) = CAST(1 AS bit)"];

    // What may follow a WHERE in the outermost query, and ends its predicate.
    private static readonly string[] After = ["ORDER BY", "GROUP BY", "HAVING", "LIMIT", "OFFSET", "FETCH", "FOR "];

    /// <summary>Whether <paramref name="sql" /> is one query whose outermost <c>WHERE</c> is false.</summary>
    internal static bool Is(string sql)
    {
        // The outermost query's words: the SQL with everything inside parentheses, quotes and brackets blanked out.
        var top = TopLevel(sql);
        if (top is null || Word(top, "UNION") >= 0 || Word(top, "INTERSECT") >= 0 || Word(top, "EXCEPT") >= 0 ||
            top.AsSpan().TrimEnd().TrimEnd(';').Contains(';'))
        {
            return false;
        }

        var where = Word(top, "WHERE");
        if (where < 0 || Word(top, "WHERE", where + 5) >= 0)
        {
            return false;
        }

        // The predicate runs to the first clause after it, found in the outermost words, and is read from the SQL itself.
        var end = sql.Length;
        foreach (var next in After)
        {
            var at = Word(top, next.TrimEnd(), where + 5);
            if (at >= 0 && at < end)
            {
                end = at;
            }
        }

        var said = Normalized(sql[(where + 5)..end].TrimEnd().TrimEnd(';'));
        return Array.Exists(False, f => string.Equals(said, f, StringComparison.OrdinalIgnoreCase));
    }

    // The SQL, same length, with what is inside parentheses, quotes and brackets blanked out; null when it does not close
    // what it opens.
    private static string? TopLevel(string sql)
    {
        var top = new char[sql.Length];
        var depth = 0;
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            if (c is '\'' or '"' or '`' or '[')
            {
                var end = sql.IndexOf(c == '[' ? ']' : c, i + 1);
                if (end < 0)
                {
                    return null;
                }

                Array.Fill(top, ' ', i, end - i + 1);
                i = end + 1;
                continue;
            }

            depth += c switch { '(' => 1, ')' => -1, _ => 0 };
            if (depth < 0)
            {
                return null;
            }

            top[i] = depth == 0 && c != ')' ? c : ' ';
            i++;
        }

        return depth == 0 ? new string(top) : null;
    }

    // The predicate as one line, any parentheses that wrap all of it taken off: "(0 = 1)" reads as "0 = 1".
    private static string Normalized(string predicate)
    {
        var said = string.Join(' ', predicate.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        while (said.Length > 1 && said[0] == '(' && said[^1] == ')' && Wraps(said))
        {
            said = said[1..^1].Trim();
        }

        return said;
    }

    // Whether the first parenthesis of `said` closes at its last character.
    private static bool Wraps(string said)
    {
        var depth = 0;
        for (var i = 0; i < said.Length; i++)
        {
            depth += said[i] switch { '(' => 1, ')' => -1, _ => 0 };
            if (depth == 0)
            {
                return i == said.Length - 1;
            }
        }

        return false;
    }

    // Where `word` stands in `text` as a word of its own, case aside; -1 for nowhere.
    private static int Word(string text, string word, int from = 0)
    {
        for (var at = text.IndexOf(word, from, StringComparison.OrdinalIgnoreCase); at >= 0;
             at = text.IndexOf(word, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            var before = at == 0 ? ' ' : text[at - 1];
            var after = at + word.Length >= text.Length ? ' ' : text[at + word.Length];
            if (!char.IsLetterOrDigit(before) && before != '_' && !char.IsLetterOrDigit(after) && after != '_')
            {
                return at;
            }
        }

        return -1;
    }
}
