using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;

namespace Rask.Cli.Commands;

/// <summary>
/// Where a deployed app's database is, as the app itself said it (<c>rask db where</c>, Rask.Server's DatabaseWhere):
/// <c>provider=postgres server=pg-rask database=billing</c>. Every value is one plain token, or the line is no answer.
/// </summary>
/// <param name="Provider"><c>postgres</c>, <c>sqlserver</c> or <c>sqlite</c>.</param>
/// <param name="Server">The server's container on the box's network.</param>
/// <param name="Database">The database's name.</param>
internal sealed partial record BoxDatabase(string Provider, string Server, string Database)
{
    /// <summary>Whether the box takes this database's backups (PostgreSQL).</summary>
    public bool OnTheBox => string.Equals(Provider, "postgres", StringComparison.Ordinal);

    /// <summary>The answer in <paramref name="output"/> (the first line that is one), or false.</summary>
    public static bool TryParse(string output, [NotNullWhen(true)] out BoxDatabase? where)
    {
        ArgumentNullException.ThrowIfNull(output);
        foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var match = Line().Match(line);
            if (match.Success)
            {
                where = new BoxDatabase(match.Groups["provider"].Value, match.Groups["server"].Value, match.Groups["database"].Value);
                return true;
            }
        }

        where = null;
        return false;
    }

    [GeneratedRegex(
        "^provider=(?<provider>postgres|sqlserver|sqlite) server=(?<server>[A-Za-z0-9][A-Za-z0-9_.-]{0,99}) database=(?<database>[A-Za-z_][A-Za-z0-9_]{0,99})$",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Line();
}
