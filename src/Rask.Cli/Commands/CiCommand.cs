using Rask.Cli.Scaffolding;

namespace Rask.Cli.Commands;

/// <summary>
///     Steps for a workflow that runs on the app's own server: they free its disk, stop a job before the disk is full, and hold the
///     tests' coverage to a floor.
/// </summary>
/// <remarks>
///     <para>
///         Each is one step of a workflow. The server and the app's name come from <c>.rask/deploy.json</c>, and GitHub is reached with the
///         job's token, <c>GH_TOKEN</c> or <c>GITHUB_TOKEN</c>.
///     </para>
///     <para><b>The disk</b></para>
///     <para>
///         Run <c>rask ci sweep</c> once a week and <c>rask ci disk check</c> once a day. Over 80% the check opens an issue, for which the job
///         needs <c>issues: write</c>. <c>rask ci disk guard</c> is the first step of a job that writes much: over 70% it clears what
///         earlier runs left, and over 85% the job fails before the app's own server is full.
///     </para>
///     <para><b>Coverage</b></para>
///     <para>
///         The baseline is a file of two lines, <c>line=80.0</c> and <c>branch=70.0</c>. <c>coverage check</c> fails under it, and
///         <c>coverage raise</c> lifts it to what a run reached. It never goes down.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Cleaning the server with <c>docker image prune -a</c> in a step of your own. It deletes the image <c>rask deploy rollback</c>
///         goes back to; <c>rask ci sweep</c> and <c>rask host clean</c> leave it.
///     </para>
/// </remarks>
/// <page address="rask-ci" title="rask ci" group="Command line" order="7" search="CI steps for an app on its own server" />
internal sealed partial class CiCommand(IConsole console, IFileSystem fileSystem, IProcessRunner process, string workingDirectory)
    : CliCommand(console)
{
    private readonly IFileSystem _fileSystem = fileSystem;
    private readonly IProcessRunner _process = process;
    private readonly string _workingDirectory = workingDirectory;

    /// <summary>Reads this machine's environment; a test swaps it.</summary>
    internal Func<string, string?> ReadEnvironment { get; set; } = Environment.GetEnvironmentVariable;

    /// <summary>Makes the HTTP client GitHub is reached with; a test swaps it.</summary>
    internal Func<HttpClient> CreateHttpClient { get; set; } = static () => new HttpClient { Timeout = TimeSpan.FromSeconds(60) };

    public override string Name => "ci";

    public override string Summary => "CI housekeeping on the app's box: sweep what runs left, guard the disk, hold the coverage floor.";

    public override string Usage => "rask ci <action> [check|guard|raise] [<args>] [options]";

    public override IReadOnlyList<(string Name, string Description)> Arguments =>
    [
        ("disk check|guard", "check: warn (and raise an issue) over 80%. guard: over 70% clear CI's leftovers, over 85% fail."),
        ("coverage check <results> <baseline>", "Merge the test run's Cobertura files, report, and fail under the baseline's floor."),
        ("coverage raise <run-id> <baseline>", "Raise the baseline to a CI run's coverage artifact (never lowers it)."),
    ];

    public override IReadOnlyList<string> Examples =>
    [
        "rask ci sweep",
        "rask ci disk check",
        "rask ci disk guard --sweep",
        "rask ci coverage check TestResults Shop.Tests/coverage.baseline",
        "rask ci coverage raise 46581178757 Shop.Tests/coverage.baseline",
    ];

    public override ArgumentSchema? OptionSchema => CreateSchema();

    private static ArgumentSchema CreateSchema() =>
        new ArgumentSchema()
            .Verb("sweep", "Remove stale rehearsal copies, dangling images and old build cache on the box, and GitHub artifacts and caches past --keep-days.")
            .Verb("disk", "The box's disk: 'check' daily, 'guard' at the start of a job.")
            .Verb("coverage", "The tests' coverage: 'check' a run against the baseline, 'raise' the baseline.")
            .Option("host", null, "user@host", "The box (default: the one in .rask/deploy.json).")
            .Option("cache-age", null, "hours", "Build cache older than this goes (sweep: default 168h; guard --sweep: 72h).")
            .Option("keep-days", null, "days", "GitHub artifacts and caches older than this go (sweep; default 7).")
            .Flag("sweep", description: "With 'disk guard': also sweep the box over ssh when it is over 70%.");

    public override async Task<int> ExecuteAsync(IReadOnlyList<string> args, CancellationToken cancellationToken)
    {
        var schema = CreateSchema();
        var verb = args.Count > 0 ? args[0] : null;
        if (!schema.TryResolveVerb(verb, out var action))
        {
            return FailUnknownVerb(verb, schema);
        }

        var parsed = schema.Parse(args.Skip(1).ToArray());
        if (parsed.HasErrors)
        {
            return Fail(parsed.Errors);
        }

        return action switch
        {
            "sweep" when parsed.Positionals.Count == 0 => await SweepAsync(parsed, cancellationToken).ConfigureAwait(false),
            "disk" when parsed.Positionals is ["check" or "guard"] => await DiskAsync(parsed.Positionals[0], parsed.HasFlag("sweep"), cancellationToken).ConfigureAwait(false),
            "coverage" when parsed.Positionals is ["check" or "raise", _, _] => await CoverageAsync(parsed.Positionals, cancellationToken).ConfigureAwait(false),
            "sweep" => Fail("'rask ci sweep' takes no argument."),
            "disk" => Fail("'rask ci disk' needs check or guard."),
            _ => Fail("'rask ci coverage' needs check <results> <baseline>, or raise <run-id> <baseline>."),
        };
    }

    /// <summary>The box and the app's settings for it, from <c>--host</c> and <c>.rask/deploy.json</c>; null (said why) when there are none.</summary>
    private (string Host, RehearsalBox Box)? ReadBox(string? givenHost)
    {
        var config = DeployConfig.Load(_fileSystem, _workingDirectory, Console);
        var host = (givenHost ?? config.Host)?.Trim();
        string? error = null;
        RehearsalBox? box = null;
        if (string.IsNullOrEmpty(host))
        {
            error = "No box. Pass --host user@host, or run it where .rask/deploy.json remembers one.";
        }
        else if (!SshTarget.TryParse(host, out _, out var hostError))
        {
            error = hostError;
        }
        else if (string.IsNullOrWhiteSpace(config.Name))
        {
            error = ".rask/deploy.json names no app (\"name\").";
        }
        else if (!RehearsalBox.TryResolve(config, config.Name, out var resolved, out var boxError))
        {
            error = $"{Path.Combine(".rask", "deploy.json")}: {boxError}";
        }
        else
        {
            box = resolved;
        }

        if (box is null)
        {
            Console.WriteErrorLine(error!, ConsoleStyle.Error);
            return null;
        }

        return (host!, box);
    }

    /// <summary>Appends <paramref name="markdown"/> to the job's summary, or prints it when there is none.</summary>
    private void Summarize(string markdown)
    {
        if (ReadEnvironment("GITHUB_STEP_SUMMARY") is { Length: > 0 } summary)
        {
            var before = _fileSystem.FileExists(summary) ? _fileSystem.ReadAllText(summary) : string.Empty;
            _fileSystem.WriteAllText(summary, before + markdown);
            return;
        }

        Console.Out.Write(markdown);
    }
}
