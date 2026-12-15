using System.Globalization;

namespace Rask.Cli.Commands;

/// <summary>
/// <c>rask db rehearse</c>'s run: the release's migrations rehearsed IN FULL on a fresh copy of production, on the box —
/// a COPY_ONLY backup restored as <c>&lt;db&gt;_rehearsal_&lt;run&gt;_&lt;attempt&gt;</c>, the release's image built there and
/// started against the copy (it migrates it as it starts, as in production), then read-only checks, the data steps run
/// again, and one real query through the app. The copy, its backup, the container and the image are removed whatever
/// happened. Each step is <c>rehearse.sh</c> over ssh; the data never leaves the box.
/// </summary>
internal sealed class MigrationRehearsal(
    IConsole console,
    IProcessRunner process,
    string host,
    string workingDirectory,
    RehearsalBox box,
    RehearsalRelease release,
    bool githubActions)
{
    private const string ScriptName = "rehearse";

    private IReadOnlyList<RehearsalMigration> Migrations => release.Migrations;

    /// <summary>The copy's name for a run and its attempt.</summary>
    internal static string CopyName(string database, long run, int attempt) =>
        string.Create(CultureInfo.InvariantCulture, $"{database}_rehearsal_{run}_{attempt}");

    /// <summary>The image's name for a run and its attempt.</summary>
    internal static string ImageName(string database, long run, int attempt) =>
        string.Create(CultureInfo.InvariantCulture, $"{database.Replace('_', '-')}-rehearsal:{run}-{attempt}");

    /// <summary>The migrations production's history lacks (the box's answer), or null when the box could not say.</summary>
    public async Task<IReadOnlyList<string>?> PendingAsync(CancellationToken cancellationToken)
    {
        var answer = await process.CaptureAsync("ssh", Ssh(Render([]), "pending", Migrations.Select(static m => m.Id)), null, cancellationToken)
            .ConfigureAwait(false);
        if (answer.ExitCode != 0)
        {
            console.WriteErrorLine($"The box could not say which migrations production lacks: {answer.StandardError.Trim()}", ConsoleStyle.Error);
            return null;
        }

        var known = Migrations.Select(static m => m.Id).ToHashSet(StringComparer.Ordinal);
        return [.. answer.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(known.Contains)];
    }

    /// <summary>Every step in order, stopping at the first that fails; the clean-up always. 0 when the rehearsal passed.</summary>
    public async Task<int> RunAsync(IReadOnlyList<string> pending, string copy, string image, CancellationToken cancellationToken)
    {
        var due = Migrations.Where(m => pending.Contains(m.Id, StringComparer.Ordinal)).ToArray();
        var script = Render([.. due.SelectMany(static m => m.Declares).Distinct(StringComparer.Ordinal)]);
        if (Ssh(script, "verify", [copy, .. Migrations.Select(static m => m.Id)]).Sum(static a => a.Length) > BoxScript.MaxLength)
        {
            console.WriteErrorLine("The rehearsal's script and the app's checks are too long for one ssh command (120 KiB): shorten the checks.", ConsoleStyle.Error);
            return 1;
        }

        await console.Out.WriteLineAsync($"Rehearsing {Migrations.Count} migrations on a copy of production as [{copy}]: {(pending.Count == 0 ? "none pending — the release must still start on it" : string.Join(' ', pending))}.".AsMemory(), cancellationToken).ConfigureAwait(false);
        try
        {
            var passed =
                await BuildAsync(image, cancellationToken).ConfigureAwait(false)
                && await StepAsync("A fresh copy of production", script, "restore", [copy], cancellationToken).ConfigureAwait(false)
                && await StepAsync("Count before the migration", script, "snapshot", [copy, "before"], cancellationToken).ConfigureAwait(false)
                && await StepAsync("The release migrates the copy as it starts", script, "start", [copy, image], cancellationToken).ConfigureAwait(false)
                && await StepAsync("Check the copy", script, "verify", [copy, .. Migrations.Select(static m => m.Id)], cancellationToken).ConfigureAwait(false)
                && await StepAsync("The data steps run again and change nothing", script, "again", [copy, .. due.Where(static m => m.RunsAgain).Select(static m => m.Id)], cancellationToken).ConfigureAwait(false)
                && await StepAsync("A real query through the app", script, "query", [copy], cancellationToken).ConfigureAwait(false);
            if (passed)
            {
                console.WriteLine("The rehearsal passed: the release migrates a copy of production and serves on it.", ConsoleStyle.Success);
            }

            return passed ? 0 : 1;
        }
        finally
        {
            // Whatever happened — a failed step, a cancelled run — the copy and what was made for it go.
            await StepAsync("Remove the copy, its backup, the container and the image", script, "cleanup", [copy, image], CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>The release's image, built on the box as a deploy builds it: its Dockerfile, by the box's engine.</summary>
    internal static IReadOnlyList<string> BuildArguments(string host, string image) =>
        ["-H", $"ssh://{host}", "build", "--progress=plain", "-t", image, "."];

    private async Task<bool> BuildAsync(string image, CancellationToken cancellationToken)
    {
        Open($"Build the release's image on the box ({image})");
        var started = TimeProvider.System.GetTimestamp();
        var exit = await process.RunAsync("docker", BuildArguments(host, image), workingDirectory, cancellationToken).ConfigureAwait(false);
        Close();
        if (exit != 0)
        {
            console.WriteErrorLine("The release's image did not build: nothing was restored.", ConsoleStyle.Error);
            return false;
        }

        await console.Out.WriteLineAsync($"built {image} in {(int)TimeProvider.System.GetElapsedTime(started).TotalSeconds} s".AsMemory(), cancellationToken).ConfigureAwait(false);
        return true;
    }

    private async Task<bool> StepAsync(string title, string script, string step, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        Open(title);
        var exit = await process.RunAsync("ssh", Ssh(script, step, arguments), null, cancellationToken).ConfigureAwait(false);
        Close();
        if (exit != 0)
        {
            console.WriteErrorLine($"The rehearsal failed: {title} ({step}, exit {exit.ToString(CultureInfo.InvariantCulture)}).", ConsoleStyle.Error);
        }

        return exit == 0;
    }

    private void Open(string title)
    {
        if (githubActions)
        {
            console.Out.WriteLine("::group::" + title);
        }
        else
        {
            console.WriteLine(title, ConsoleStyle.Heading);
        }
    }

    private void Close()
    {
        if (githubActions)
        {
            console.Out.WriteLine("::endgroup::");
        }
    }

    private IReadOnlyList<string> Ssh(string script, string step, IEnumerable<string> arguments) =>
        BoxScript.SshArguments(SshTarget.Parse(host), script, ScriptName, [step, .. arguments]);

    /// <summary>The box script with this app's settings and the tables the pending migrations declare.</summary>
    internal string Render(IReadOnlyList<string> declared) =>
        BoxScript.Render(BoxScript.Load(ScriptFor(box.Provider)), Settings(box, release, declared));

    // The newest row's table as the server's SQL names it, or empty when no "newest" is set.
    private static string NewestTable(RehearsalBox box)
    {
        if (box.Newest?.Table is not { } table)
        {
            return string.Empty;
        }

        return box.Provider is RehearsalProvider.Postgres ? RehearsalBox.Quoted(table) : RehearsalBox.Bracketed(table);
    }

    /// <summary>The box script of <paramref name="provider"/>: the same steps, the server's own SQL.</summary>
    internal static string ScriptFor(RehearsalProvider provider) =>
        provider is RehearsalProvider.Postgres ? "rehearse-postgres.sh" : "rehearse.sh";

    internal static IReadOnlyList<KeyValuePair<string, object>> Settings(
        RehearsalBox box, RehearsalRelease release, IReadOnlyList<string> declared)
    {
        var query = box.Query;
        var checks = release.Checks;
        var querySql = release.QuerySql;
        var postgres = box.Provider is RehearsalProvider.Postgres;
        return
        [
            new("db", box.Database),
            new("home", box.Home),
            new("server", box.Server),
            new("network", DeployCommand.Network),
            new("port", box.ContainerPort),
            new("memory", box.Memory),
            new("cpus", box.Cpus),
            new("moving", string.Join('|', box.Moving.Select(RehearsalBox.Pattern))),
            new("newest_table", NewestTable(box)),
            new("newest_column", box.Newest?.Column ?? string.Empty),
            new("newest_zone", postgres ? RehearsalBox.IanaZone(box.Newest?.TimeZone) : box.Newest?.TimeZone ?? string.Empty),
            new("await_outbox", box.AwaitOutbox),
            new("env_lines", string.Join('\n', box.Env.OrderBy(static e => e.Key, StringComparer.Ordinal).Select(static e => e.Key + "=" + e.Value))),
            new("key_env", box.SigningKeyEnv),
            new("check_names", checks.Select(static c => c.Name)),
            new("check_sql", checks.Select(static c => c.Sql)),
            new("check_rule", checks.Select(static c => c.Rule)),
            new("query_path", query?.Path ?? string.Empty),
            new("query_sql", querySql.Length == 0 ? string.Empty : RehearsalSource.Base64(querySql)),
            new("query_token", query?.Token ?? "none"),
            new("query_prefix", query?.KeyPrefix ?? string.Empty),
            new("query_expect", string.Join(' ', (query?.Expect is { Count: > 0 } expect ? expect : [200]).Select(static c => c.ToString(CultureInfo.InvariantCulture)))),
            new("declared", declared),
        ];
    }
}
