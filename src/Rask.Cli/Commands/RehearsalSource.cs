using System.Text;
using System.Text.RegularExpressions;
using Rask.Cli.Scaffolding;

namespace Rask.Cli.Commands;

/// <summary>
/// What the release's checkout says to rehearse: its migrations (the <c>[Migration("…")]</c> ids of its <c>*.Designer.cs</c>
/// files, and the <c>// Rehearsal:</c> lines of their sources), the app's checks, and the query's SQL.
/// </summary>
internal static partial class RehearsalSource
{
    /// <summary>Where the app's checks live, from the repository's root.</summary>
    internal const string ChecksDirectory = ".rask/rehearsal/checks";

    private static readonly char[] PathSeparators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    /// <summary>The release's migrations in the order they apply, from <paramref name="directory"/> or the whole checkout.</summary>
    internal static IReadOnlyList<RehearsalMigration> Migrations(IFileSystem fileSystem, string root, string? directory)
    {
        var where = directory is null ? root : Path.Combine(root, directory);
        if (!fileSystem.DirectoryExists(where))
        {
            return [];
        }

        var designers = (directory is null ? fileSystem.ListFilesRecursive(where, "*.Designer.cs") : fileSystem.ListFiles(where, "*.Designer.cs"))
            .Where(static file => !IsBuildOutput(file));
        var found = new SortedDictionary<string, RehearsalMigration>(StringComparer.Ordinal);
        foreach (var designer in designers)
        {
            if (MigrationAttribute().Match(fileSystem.ReadAllText(designer)) is not { Success: true } match)
            {
                continue;
            }

            var id = match.Groups["id"].Value;
            var source = Path.Combine(Path.GetDirectoryName(designer)!, id + ".cs");
            var text = fileSystem.FileExists(source) ? fileSystem.ReadAllText(source) : string.Empty;
            found[id] = new RehearsalMigration(id, Declared(text), RunsAgainLine().IsMatch(text));
        }

        return [.. found.Values];
    }

    /// <summary>
    /// The provider the release's migrations are for: PostgreSQL when a <c>*.Designer.cs</c> under <paramref name="directory"/>
    /// (or the whole checkout) builds its model with Npgsql's extensions, else SQL Server — what every release was before.
    /// </summary>
    internal static RehearsalProvider Provider(IFileSystem fileSystem, string root, string? directory)
    {
        var where = directory is null ? root : Path.Combine(root, directory);
        if (!fileSystem.DirectoryExists(where))
        {
            return RehearsalProvider.SqlServer;
        }

        var designers = (directory is null ? fileSystem.ListFilesRecursive(where, "*.Designer.cs") : fileSystem.ListFiles(where, "*.Designer.cs"))
            .Where(static file => !IsBuildOutput(file));
        return designers.Any(designer => NpgsqlModel().IsMatch(fileSystem.ReadAllText(designer)))
            ? RehearsalProvider.Postgres
            : RehearsalProvider.SqlServer;
    }

    /// <summary>The tables a <c>// Rehearsal: rows change in dbo.X dbo.Y</c> line names; a name that is none is left out.</summary>
    internal static IReadOnlyList<string> Declared(string source) =>
    [
        .. RowsChangeLine().Matches(source)
            .SelectMany(static m => m.Groups["tables"].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Where(static table => RehearsalBox.TableName().IsMatch(table))
            .Distinct(StringComparer.Ordinal),
    ];

    /// <summary>The app's checks, by name; a file named otherwise than <c>[a-z0-9-]</c> is reported and skipped.</summary>
    internal static IReadOnlyList<RehearsalCheck> Checks(IFileSystem fileSystem, string root, Action<string> skipped)
    {
        var where = Path.Combine(root, ChecksDirectory);
        if (!fileSystem.DirectoryExists(where))
        {
            return [];
        }

        var checks = new List<RehearsalCheck>();
        foreach (var file in fileSystem.ListFiles(where, "*.sql").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (!CheckName().IsMatch(name))
            {
                skipped($"{ChecksDirectory}/{Path.GetFileName(file)}: a check's name is a-z, 0-9 and -; skipped.");
                continue;
            }

            var sql = fileSystem.ReadAllText(file);
            checks.Add(new RehearsalCheck(name, Base64(sql), Rule(sql)));
        }

        return checks;
    }

    /// <summary>
    /// The check's rule from its <c>-- rehearsal: …</c> line: <c>same</c> (the default: the answer may not change),
    /// <c>same or &lt;value&gt;</c> (or it becomes that), <c>show</c> (shown before → after, held only on a rerun).
    /// </summary>
    internal static string Rule(string sql) =>
        RuleLine().Match(sql) is { Success: true } match ? match.Groups["rule"].Value.Trim() switch
        {
            "show" => "show",
            var rule when rule.StartsWith("same or ", StringComparison.Ordinal) => "same or " + rule["same or ".Length..].Replace(" ", string.Empty, StringComparison.Ordinal),
            _ => "same",
        } : "same";

    /// <summary>The text as base64: how SQL travels inside the script, whatever it holds.</summary>
    internal static string Base64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    private static bool IsBuildOutput(string path) =>
        path.Split(PathSeparators).Any(static part => part is "bin" or "obj" or ".git");

    [GeneratedRegex("""\[Migration\("(?<id>[0-9]{14}_[A-Za-z0-9_]+)"\)\]""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MigrationAttribute();

    [GeneratedRegex(@"\bNpgsql(?:ModelBuilderExtensions|PropertyBuilderExtensions|EntityTypeBuilderExtensions)\.|""Npgsql:", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NpgsqlModel();

    [GeneratedRegex(@"^\s*//\s*Rehearsal:\s*rows change in (?<tables>[^\r\n]+)\r?$", RegexOptions.Multiline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RowsChangeLine();

    [GeneratedRegex(@"^\s*//\s*Rehearsal:\s*runs again\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RunsAgainLine();

    [GeneratedRegex(@"^\s*--\s*rehearsal:\s*(?<rule>[^\r\n]+)\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex RuleLine();

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,40}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CheckName();
}
