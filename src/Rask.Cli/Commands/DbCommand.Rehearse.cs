using System.Globalization;
using Rask.Cli.Scaffolding;

namespace Rask.Cli.Commands;

/// <summary>
/// <c>rask db rehearse</c> — the release in the current directory rehearsed on a fresh copy of production before it may
/// deploy (<see cref="MigrationRehearsal"/>); <c>--pending</c> only says which migrations production lacks. Configured by
/// <c>.rask/deploy.json</c> (<c>host</c>, <c>name</c>, <c>"rehearsal"</c>), so a workflow step is the bare command.
/// </summary>
internal sealed partial class DbCommand
{
    /// <summary>The options <c>rask db rehearse</c> takes; any other is refused.</summary>
    private static readonly string[] RehearseOptions = ["host", "run"];

    private static string? RehearseScopeError(string subcommand, ParsedArguments parsed)
    {
        if (subcommand is not "rehearse")
        {
            return parsed.HasFlag("pending") || parsed.Option("run") is not null
                ? "--pending and --run only apply to 'rask db rehearse'."
                : null;
        }

        if (parsed.Positionals.Count > 0)
        {
            return "'rask db rehearse' takes no argument: it rehearses the release in the current directory.";
        }

        var other = parsed.Options.Keys.Where(static o => !RehearseOptions.Contains(o, StringComparer.Ordinal))
            .Concat(parsed.Flags.Where(static f => f is not ("pending" or "dry-run")))
            .FirstOrDefault();
        return other is null ? null : $"--{other} does not apply to 'rask db rehearse'.";
    }

    private async Task<int> RehearseAsync(ParsedArguments parsed, CancellationToken cancellationToken)
    {
        var config = DeployConfig.Load(_fileSystem, _workingDirectory, Console);
        var host = (parsed.Option("host") ?? config.Host)?.Trim();
        if (RehearsalTargetError(config, host) is { } targetError)
        {
            return Fail(targetError);
        }

        // The release's own migrations say the provider; on PostgreSQL the running app says where production's database is.
        var provider = RehearsalSource.Provider(_fileSystem, _workingDirectory, config.Rehearsal?.Migrations);
        if (!RehearsalBox.TryResolve(config, config.Name!, provider, where: null, out var box, out var boxError))
        {
            return Fail($"{Path.Combine(".rask", "deploy.json")}: {boxError}");
        }

        if (ReadRelease(config) is not { } release)
        {
            return 1;
        }

        if (!TryRunName(parsed.Option("run"), out var run, out var attempt))
        {
            return Fail($"--run '{parsed.Option("run")}' is no run: a number, or <run>-<attempt> (default: GITHUB_RUN_ID and GITHUB_RUN_ATTEMPT).");
        }

        if (parsed.HasFlag("dry-run"))
        {
            return WriteRehearsalDryRun(host!, box, release, run, attempt, parsed.HasFlag("pending"));
        }

        if (provider is RehearsalProvider.Postgres)
        {
            if (await PostgresBoxAsync(config, host!, cancellationToken).ConfigureAwait(false) is not { } postgres)
            {
                return 1;
            }

            box = postgres;
        }

        var copy = MigrationRehearsal.CopyName(box.Database, run, attempt);
        var image = MigrationRehearsal.ImageName(box.Database, run, attempt);
        var githubActions = string.Equals(ReadEnvironment("GITHUB_ACTIONS"), "true", StringComparison.Ordinal);
        var rehearsal = new MigrationRehearsal(Console, _process, host!, _workingDirectory, box, release, githubActions);

        if (await rehearsal.PendingAsync(cancellationToken).ConfigureAwait(false) is not { } pending)
        {
            return 1;
        }

        if (parsed.HasFlag("pending"))
        {
            return WritePending(pending);
        }

        return await rehearsal.RunAsync(pending, copy, image, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Why <paramref name="host"/> or the app's name cannot be rehearsed on, or null.</summary>
    private static string? RehearsalTargetError(DeployConfig config, string? host)
    {
        if (string.IsNullOrEmpty(host))
        {
            return "No host to rehearse on. Pass --host user@host, or run it where .rask/deploy.json remembers one.";
        }

        if (!SshTarget.TryParse(host, out _, out var hostError))
        {
            return hostError!;
        }

        return string.IsNullOrWhiteSpace(config.Name)
            ? ".rask/deploy.json names no app (\"name\"): the rehearsal finds production's database by it."
            : null;
    }

    /// <summary>What a rehearsal would do, said; nothing connects.</summary>
    private int WriteRehearsalDryRun(string host, RehearsalBox box, RehearsalRelease release, long run, int attempt, bool pendingOnly)
    {
        WriteDryRun("ask", $"{host} which of the {release.Migrations.Count} migrations production's [{box.Database}] lacks");
        if (!pendingOnly)
        {
            var copy = MigrationRehearsal.CopyName(box.Database, run, attempt);
            var image = MigrationRehearsal.ImageName(box.Database, run, attempt);
            WriteDryRun("build", $"{image} on {host}, restore [{box.Database}] as [{copy}], start it, verify, run the data steps again, query, clean up");
        }

        return 0;
    }

    /// <summary>
    /// The box for a release on PostgreSQL: where production's database is, as the running app says it (<c>rask db where</c>),
    /// else as <c>rehearsal.server</c>/<c>database</c> say. Null, said why, when production is on another provider — a
    /// cutover is rehearsed by its runbook, not here — or nothing says where the server is.
    /// </summary>
    private async Task<RehearsalBox?> PostgresBoxAsync(DeployConfig config, string host, CancellationToken cancellationToken)
    {
        var exec = new AppExec(_process, _fileSystem, _workingDirectory);
        BoxDatabase? where = null;
        if (await exec.FindAsync(host, DeployCommand.ToContainerSlug(config.Name!), cancellationToken).ConfigureAwait(false) is { } running)
        {
            var answer = await exec.CaptureAsync(host, running, ["db", "where"], [], cancellationToken).ConfigureAwait(false);
            where = answer.ExitCode == 0 && BoxDatabase.TryParse(answer.StandardOutput, out var said) ? said : null;
        }

        if (where is { OnTheBox: false })
        {
            Console.WriteErrorLine(
                $"Production's database is on {where.Provider} ({where.Server}), and this release's migrations are PostgreSQL's: a provider cutover is not rehearsed here, but by its runbook.",
                ConsoleStyle.Error);
            return null;
        }

        if (where is null && config.Rehearsal?.Server is null)
        {
            Console.WriteErrorLine(
                "No running app said where production's PostgreSQL is (rask db where): name its container in .rask/deploy.json, \"rehearsal\": { \"server\": \"…\" }.",
                ConsoleStyle.Error);
            return null;
        }

        if (!RehearsalBox.TryResolve(config, config.Name!, RehearsalProvider.Postgres, where, out var box, out var error))
        {
            Console.WriteErrorLine($"{Path.Combine(".rask", "deploy.json")}: {error}", ConsoleStyle.Error);
            return null;
        }

        return box;
    }

    /// <summary>The release's migrations, checks and query SQL; null (said why) when there is nothing to rehearse.</summary>
    private RehearsalRelease? ReadRelease(DeployConfig config)
    {
        var migrations = RehearsalSource.Migrations(_fileSystem, _workingDirectory, config.Rehearsal?.Migrations);
        if (migrations.Count == 0)
        {
            Console.WriteErrorLine(
                $"No migration found ([Migration(\"…\")] in a *.Designer.cs under {config.Rehearsal?.Migrations ?? "the current directory"}): nothing to rehearse.",
                ConsoleStyle.Error);
            return null;
        }

        var querySql = string.Empty;
        if (config.Rehearsal?.Query?.Sql is { } sqlFile)
        {
            var path = Path.Combine(_workingDirectory, sqlFile);
            if (!_fileSystem.FileExists(path))
            {
                Console.WriteErrorLine($"rehearsal.query.sql: {sqlFile} is not there.", ConsoleStyle.Error);
                return null;
            }

            querySql = _fileSystem.ReadAllText(path);
        }

        return new RehearsalRelease(migrations, RehearsalSource.Checks(_fileSystem, _workingDirectory, WriteWarning), querySql);
    }

    /// <summary>The pending ids, one line; on GitHub Actions also the step's output <c>migrations</c>.</summary>
    private int WritePending(IReadOnlyList<string> pending)
    {
        var line = string.Join(' ', pending);
        Console.Out.WriteLine(line);
        if (ReadEnvironment("GITHUB_OUTPUT") is { Length: > 0 } output)
        {
            var before = _fileSystem.FileExists(output) ? _fileSystem.ReadAllText(output) : string.Empty;
            _fileSystem.WriteAllText(output, before + "migrations=" + line + "\n");
        }

        return 0;
    }

    /// <summary>The run naming the copy: <c>--run</c>, else GitHub's run id and attempt, else this second (attempt 1).</summary>
    private bool TryRunName(string? given, out long run, out int attempt)
    {
        run = 0;
        attempt = 1;
        if (given is null)
        {
            if (long.TryParse(ReadEnvironment("GITHUB_RUN_ID"), NumberStyles.None, CultureInfo.InvariantCulture, out run))
            {
                return int.TryParse(ReadEnvironment("GITHUB_RUN_ATTEMPT") ?? "1", NumberStyles.None, CultureInfo.InvariantCulture, out attempt);
            }

            run = long.Parse(TimeProvider.System.GetUtcNow().ToString("yyMMddHHmmss", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            return true;
        }

        var parts = given.Split('-');
        return parts.Length <= 2
            && long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out run)
            && (parts.Length == 1 || int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out attempt))
            && attempt is > 0 and < 10000;
    }
}
