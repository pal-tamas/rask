using System.Globalization;
using System.Text.RegularExpressions;
using Rask.Cli.Scaffolding;

namespace Rask.Cli.Commands;

/// <summary>
/// The rehearsal's settings on the box, resolved from <c>.rask/deploy.json</c> (<see cref="RehearsalSettings"/>) and
/// validated: every value reaches a root shell on the box, so none is taken that is not plainly what it says it is.
/// </summary>
internal sealed partial record RehearsalBox(
    string Database,
    string Server,
    string Home,
    IReadOnlyDictionary<string, string> Env,
    string SigningKeyEnv,
    string Memory,
    int Cpus,
    IReadOnlyList<string> Moving,
    IReadOnlyList<string> AwaitOutbox,
    RehearsalNewest? Newest,
    RehearsalQuery? Query,
    int ContainerPort)
{
    /// <summary>The tables a running Rask host writes itself, whose counts a rehearsal lets move.</summary>
    internal static readonly string[] HostTables =
        ["dbo.Job", "dbo.OutboxMessage", "dbo.RecurringJobState", "dbo.LoginSession", "dbo.CacheEntry", "dbo.__EFMigrationsHistory", "dbo.__RaskDataSteps"];

    /// <summary>The settings for the app named <paramref name="name"/>, or the reason they cannot be used.</summary>
    internal static bool TryResolve(DeployConfig config, string name, out RehearsalBox box, out string? error)
    {
        var settings = config.Rehearsal ?? new RehearsalSettings();
        box = new RehearsalBox(
            settings.Database ?? name.Replace('-', '_'),
            settings.Server ?? "mssql-" + name,
            settings.Home ?? "/srv/mssql/" + name,
            settings.Env ?? new Dictionary<string, string>(StringComparer.Ordinal),
            settings.SigningKeyEnv ?? string.Empty,
            settings.Memory ?? "3g",
            settings.Cpus ?? 4,
            [.. HostTables, .. settings.Moving ?? []],
            settings.AwaitOutbox ?? [],
            settings.Newest,
            settings.Query,
            config.ContainerPort ?? DeployCommand.DefaultContainerPort);
        error = box.Problem();
        return error is null;
    }

    private string? Problem()
    {
        if (!DatabaseName().IsMatch(Database))
        {
            return $"rehearsal.database '{Database}' is no database name (a-z, 0-9, _).";
        }

        if (!Word().IsMatch(Server) || !HomePath().IsMatch(Home) || !Word().IsMatch(Memory) || Cpus is < 1 or > 64)
        {
            return "rehearsal.server, home, memory or cpus is not plainly a container, a directory, a size and a count.";
        }

        if (Env.Keys.FirstOrDefault(key => !Setting().IsMatch(key)) is { } badKey)
        {
            return $"rehearsal.env: '{badKey}' is no setting's name.";
        }

        if (Env.Values.Any(value => value.Contains('\n', StringComparison.Ordinal)))
        {
            return "rehearsal.env: a value spans lines.";
        }

        if (SigningKeyEnv.Length > 0 && !Setting().IsMatch(SigningKeyEnv))
        {
            return $"rehearsal.signingKeyEnv '{SigningKeyEnv}' is no setting's name.";
        }

        if (AwaitOutbox.FirstOrDefault(static p => !LikePattern().IsMatch(p)) is { } pattern)
        {
            return $"rehearsal.awaitOutbox '{pattern}' is no plain LIKE pattern (letters, digits, . _ % - [ ]).";
        }

        if (Moving.FirstOrDefault(t => !TableName().IsMatch(t)) is { } table)
        {
            return $"rehearsal.moving '{table}' is no table's name (dbo.Name).";
        }

        if (Newest is not null && (Newest.Table is null || !TableName().IsMatch(Newest.Table) || Newest.Column is null || !Identifier().IsMatch(Newest.Column)
            || Newest.TimeZone is { } zone && !ZoneName().IsMatch(zone)))
        {
            return "rehearsal.newest needs a table (dbo.Name), a column, and a zone named like 'Central Europe Standard Time' if any.";
        }

        return Query is null ? null : QueryProblem(Query);
    }

    private static string? QueryProblem(RehearsalQuery query)
    {
        if (query.Path is null || !QueryPath().IsMatch(query.Path))
        {
            return "rehearsal.query.path must be a path starting with / (no quotes or spaces).";
        }

        if (query.Token is not (null or "none" or "key" or "jwt"))
        {
            return $"rehearsal.query.token '{query.Token}' is none of key, jwt, none.";
        }

        if (query.Token is "key" or "jwt" && query.Sql is null)
        {
            return $"rehearsal.query.token '{query.Token}' needs its sql file.";
        }

        if (query.KeyPrefix is { } prefix && !Identifier().IsMatch(prefix))
        {
            return $"rehearsal.query.keyPrefix '{prefix}' is no plain prefix.";
        }

        var wrong = (query.Expect ?? []).Where(static code => code is < 100 or > 599).ToArray();
        return wrong.Length > 0
            ? $"rehearsal.query.expect holds {wrong[0].ToString(CultureInfo.InvariantCulture)}, no HTTP status."
            : null;
    }

    /// <summary><c>dbo.Transaction</c> as SQL names it: <c>[dbo].[Transaction]</c>.</summary>
    internal static string Bracketed(string table) => string.Join('.', table.Split('.').Select(part => "[" + part + "]"));

    /// <summary>A table's name as the regex the box matches counts against: <c>dbo\.Job</c>.</summary>
    internal static string Pattern(string table) => table.Replace(".", "\\.", StringComparison.Ordinal);

    [GeneratedRegex("^[a-z][a-z0-9_]{0,40}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    internal static partial Regex DatabaseName();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_.-]{0,63}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Word();

    [GeneratedRegex("^/[A-Za-z0-9_./-]{1,200}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HomePath();

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]{0,127}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Setting();

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]{0,127}\\.[A-Za-z_][A-Za-z0-9_]{0,127}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    internal static partial Regex TableName();

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]{0,127}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Identifier();

    [GeneratedRegex("^[A-Za-z][A-Za-z .+()-]{0,63}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ZoneName();

    [GeneratedRegex("^[A-Za-z0-9_.%\\[\\]-]{1,128}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LikePattern();

    [GeneratedRegex("^/[A-Za-z0-9_./?&=%{}~-]{0,300}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex QueryPath();
}
