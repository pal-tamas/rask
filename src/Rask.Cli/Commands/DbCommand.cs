using System.Text.Json;
using Rask.Cli.Scaffolding;

namespace Rask.Cli.Commands;

/// <summary>
///     Makes the migrations of the app's database, and copies a database out or back in, here or on the server the app is deployed to.
/// </summary>
/// <remarks>
///     <para><b>Migrations</b></para>
///     <para>
///         After a change to an aggregate, <c>rask db add</c> with a name for the change. The app applies what is new when it starts, so
///         <c>rask db update</c> is for going back: <c>rask db update InitialCreate</c> leaves the database as that migration made it.
///         <see href="https://rask.sh/docs/guides/migrations/">Databases and migrations</see> has the rules. What stands after <c>--</c> goes
///         to <c>dotnet ef</c>, which does the work.
///     </para>
///     <para><b>A copy</b></para>
///     <para>
///         <c>rask db backup</c> writes a whole copy of a running SQLite database. With <c>--remote</c> it is the deployed one, brought to
///         this machine. Files the app keeps on disk come as an archive beside the copy, and <c>restore</c> puts both back.
///     </para>
///     <para>
///         <c>rask db restore</c> replaces the database. It asks first; with <c>--remote</c> it stops the app, and starts it again after.
///     </para>
///     <para>
///         An app on SQL Server or PostgreSQL keeps its backups at a place of its own, and <c>--at</c> goes back to a moment:
///         <see href="https://rask.sh/docs/guides/database-backups/">database backups</see>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Copying <c>app.db</c> by hand while the app runs. What was saved last is still in <c>app.db-wal</c> beside it, and the copy is
///         without it, or broken.
///     </para>
/// </remarks>
/// <page address="rask-db" title="rask db" group="Command line" order="4" search="Migrations and database copies with rask db" />
internal sealed partial class DbCommand(
    IConsole console,
    IFileSystem fileSystem,
    IProcessRunner process,
    string workingDirectory,
    IReadOnlyDictionary<string, string>? buildEnvironment = null)
    : CliCommand(console)
{
    private readonly IReadOnlyDictionary<string, string>? _buildEnvironment = buildEnvironment;

    // These two never touch EF: they copy a file through SQLite (locally) or through a container on
    // the host, so they must not pay for a dotnet-ef install, and must work on an app that has none.
    // backups and verify-backup act on a deployed app on a database server, inside it (DbCommand.Server.cs).
    private static readonly string[] FileSubcommands = ["backup", "restore", "backups", "verify-backup"];

    private readonly IFileSystem _fileSystem = fileSystem;
    private readonly IProcessRunner _process = process;
    private readonly string _workingDirectory = workingDirectory;

    public override string Name => "db";

    public override string Summary => "Manage EF Core migrations, and back the database up or restore it.";

    // The actions and options are listed in full below; spelling them out here too only gave them a
    // second place to drift from.
    public override string Usage => "rask db <action> [<name|file>] [options] [-- <ef args>]";

    public override IReadOnlyList<(string Name, string Description)> Arguments =>
    [
        ("[<name|file>]", "Migration name for 'add' (e.g. InitialCreate), or the backup file for 'restore'."),
    ];

    public override IReadOnlyList<string> Examples =>
    [
        "rask db add InitialCreate",
        "rask db update",
        "rask db list",
        "rask db drop --yes",
        "rask db backup",
        "rask db backup --remote --output backups/",
        "rask db restore backups/shop-20260805-081500.db --remote",
        "rask db restore --remote --at 2026-12-03T09:15:00Z",
        "rask db backups --remote",
        "rask db verify-backup --remote",
        "rask db backup --remote --setup --yes",
        "rask db rehearse",
        "rask db rehearse --pending",
    ];

    public override ArgumentSchema? OptionSchema => CreateSchema();

    private static ArgumentSchema CreateSchema() =>
        new ArgumentSchema()
            .Verb("add", "Create a migration from the current model.")
            .Verb("remove", "Delete the most recent migration.")
            .Verb("list", "List the migrations and which are applied.")
            // `migrate` is an alias, not a
            // second verb, so it dispatches to `update` and shares every option and check with it.
            .Verb("update", "Apply pending migrations to the database.", "migrate")
            .Verb("drop", "Delete the database and everything in it.")
            .Verb("backup", "Copy the database, and any uploaded files kept on disk, to a backup.")
            .Verb("restore", "Replace the database, and its files when their archive is beside it, from a backup (on a database server: from its backups, to a moment with --at).")
            .Verb("backups", "List a deployed app's backups at its destination (SQL Server, PostgreSQL; --remote).")
            .Verb("verify-backup", "Restore a deployed app's newest backup into a throwaway database and check it (SQL Server, PostgreSQL; --remote).")
            .Verb("rehearse", "Rehearse the release's migrations on a fresh copy of production on its server, before it deploys (SQL Server, PostgreSQL).")
            .Option("project", 'p', "path", "Project containing the DbContext (default: found from the current directory).")
            .Option("startup-project", 's', "path", "Startup project (default: same as --project).")
            .Option("context", 'c', "Name", "DbContext to use when the project defines more than one.")
            .Option("output", 'o', "path", "Migration output directory (add), or the backup file or directory to write (backup).")
            .Flag("remote", null, "Act on the deployed database instead of the local one (backup, restore).")
            .Option("host", null, "user@host", "Deployment host for --remote (default: the one in .rask/deploy.json).")
            .Option("app", null, "name", "Deployed app name for --remote (default: the one in .rask/deploy.json).")
            .Flag("pending", null, "Only print the migrations production has not applied (rehearse).")
            .Option("run", null, "run[-attempt]", "Name the rehearsal's copy (rehearse; default: GITHUB_RUN_ID and GITHUB_RUN_ATTEMPT).")
            .Option("at", null, "time", "Restore to this moment (UTC unless it says otherwise) through the log backups or the archived WAL (restore --remote on SQL Server, PostgreSQL).")
            // Renamed from --force. On new/generate that word means "overwrite files"; here it meant
            // "don't ask me" — one spelling for two unrelated powers, and the one that destroys a
            // database was the one you could reach by muscle memory from the one that overwrites a file.
            // --yes/-y is what every other tool calls this (#601).
            .Flag("setup", null, "Set the box up to back a PostgreSQL app up: the server's WAL archiving, the cron file, the destination (backup --remote).")
            .Flag("yes", 'y', "Skip the confirmation prompt (drop, restore), or allow the server's restart (backup --remote --setup).")
            .Flag("dry-run", description: "Print what would run without touching the database.")
            .WithJson();

    public override async Task<int> ExecuteAsync(IReadOnlyList<string> args, CancellationToken cancellationToken)
    {
        var schema = CreateSchema();
        var verb = args.Count > 0 ? args[0] : null;
        if (!schema.TryResolveVerb(verb, out var subcommand))
        {
            return FailUnknownVerb(verb, schema);
        }

        var parsed = schema.Parse(args.Skip(1).ToArray());
        if (parsed.HasErrors)
        {
            return Fail(parsed.Errors);
        }

        if (RehearseScopeError(subcommand, parsed) is { } rehearseError)
        {
            return Fail(rehearseError);
        }

        if (subcommand is "rehearse")
        {
            return await RehearseAsync(parsed, cancellationToken).ConfigureAwait(false);
        }

        if (parsed.Positionals.Count > 1)
        {
            return Fail($"Unexpected argument '{parsed.Positionals[1]}'.");
        }

        var name = parsed.FirstPositional;
        if (!ValidatePositional(subcommand, name, parsed.HasFlag("remote"), out var positionalError))
        {
            return Fail(positionalError!);
        }

        if (OptionScopeError(subcommand, parsed) is { } scopeError)
        {
            return Fail(scopeError);
        }

        var remote = parsed.HasFlag("remote");
        var project = ResolveProject(subcommand, parsed, remote);
        if (project is null)
        {
            return 1;
        }

        // backup/restore branch off before the EF tooling: they copy a database, they don't migrate one, so
        // they must not install dotnet-ef or require the project to reference EF's design package.
        if (FileSubcommands.Contains(subcommand))
        {
            return await FileSubcommandAsync(subcommand, parsed, name, project, remote, cancellationToken).ConfigureAwait(false);
        }

        return await EfSubcommandAsync(subcommand, parsed, name, project, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Why an option on this command line does not apply to <paramref name="subcommand" />, or null.</summary>
    private static string? OptionScopeError(string subcommand, ParsedArguments parsed)
    {
        if (parsed.Option("output") is not null && subcommand is not ("add" or "backup"))
        {
            return "--output only applies to 'rask db add' and 'rask db backup'.";
        }

        // The only verb with a JSON shape. Taken by the others, it ran them — `update`, `drop` — and then failed to
        // find a listing in what they printed.
        if (parsed.HasFlag("json") && subcommand is not "list")
        {
            return "--json only applies to 'rask db list'.";
        }

        if (parsed.HasFlag("setup") && !(subcommand is "backup" && parsed.HasFlag("remote")))
        {
            return "--setup only applies to 'rask db backup --remote' (a deployed app on PostgreSQL).";
        }

        if (parsed.HasFlag("yes") && subcommand is not ("drop" or "restore") && !parsed.HasFlag("setup"))
        {
            return "--yes only applies to 'rask db drop', 'rask db restore' and 'rask db backup --remote --setup'.";
        }

        if (parsed.Option("at") is not null && !(subcommand is "restore" && parsed.HasFlag("remote")))
        {
            return "--at only applies to 'rask db restore --remote' (a deployed app on a database server).";
        }

        if (subcommand is "backups" or "verify-backup" && !parsed.HasFlag("remote"))
        {
            return $"'rask db {subcommand}' acts on a deployed app: add --remote. Locally, ask the app itself: dotnet run -- rask db {subcommand}";
        }

        var remote = parsed.HasFlag("remote");
        foreach (var option in new[] { "remote", "host", "app" })
        {
            var supplied = string.Equals(option, "remote", StringComparison.Ordinal) ? remote : parsed.Option(option) is not null;
            if (supplied && !FileSubcommands.Contains(subcommand))
            {
                return $"--{option} only applies to 'rask db backup', 'restore', 'backups' and 'verify-backup'.";
            }
        }

        if (!remote && (parsed.Option("host") is not null || parsed.Option("app") is not null))
        {
            return "--host and --app only apply with --remote.";
        }

        return null;
    }

    /// <summary>The project to act on, or null (after saying why) when there is none.</summary>
    private string? ResolveProject(string subcommand, ParsedArguments parsed, bool remote)
    {
        // An explicit --project wins; otherwise fall back to the single .csproj at or above the CWD. EF
        // accepts a directory here and finds the project inside it, so the located directory is enough.
        //
        // A remote backup/restore is the one case that needs no project at all: it acts on a container on
        // another machine, identified by host and app name. Requiring a .csproj would stop you taking a
        // copy of production from a scratch directory, or from CI.
        if (parsed.Option("project") is { } project)
        {
            return project;
        }

        var located = ProjectLocator.Locate(_fileSystem, _workingDirectory);

        // A wasm-hosted solution's root holds no csproj of its own; its Server project owns the database, which
        // is also the project `rask dev` runs from there.
        if (located is null && ProjectLocator.ServerProjectOneLevelDown(_fileSystem, _workingDirectory) is { } server)
        {
            return Path.GetDirectoryName(server);
        }

        if (located is null && !(remote && FileSubcommands.Contains(subcommand)))
        {
            Console.WriteErrorLine(
                $"{ProjectLocator.DescribeMissing(_fileSystem, _workingDirectory)} Run this inside a project, or pass --project.",
                ConsoleStyle.Error);
            return null;
        }

        return located?.ProjectDirectory ?? _workingDirectory;
    }

    private async Task<int> FileSubcommandAsync(
        string subcommand, ParsedArguments parsed, string? name, string project, bool remote, CancellationToken cancellationToken)
    {
        var output = parsed.Option("output");

        // Both of these copy a database *file* — locally through SQLite's Online Backup API, remotely
        // with VACUUM INTO in a sidecar.
        //
        // Restore replaces a database and, when remote, stops the app to do it — so "what exactly
        // would this touch" is worth being able to ask without finding out (#600).
        if (parsed.HasFlag("dry-run"))
        {
            var where = remote
                ? $"the deployed database on {parsed.Option("host") ?? "the remembered host"}"
                : $"the local database of {project}";
            WriteDryRun(subcommand, where);
            if (output is not null)
            {
                WriteDryRun("write to", output);
            }

            if (name is not null)
            {
                WriteDryRun("read from", name);
            }

            return 0;
        }

        return await ExecuteFileActionAsync(
            subcommand,
            name,
            project,
            output,
            remote,
            parsed.Option("host"),
            parsed.Option("app"),
            parsed.HasFlag("yes"),
            cancellationToken,
            parsed.Option("at"),
            parsed.HasFlag("setup")).ConfigureAwait(false);
    }

    private async Task<int> EfSubcommandAsync(
        string subcommand, ParsedArguments parsed, string? name, string project, CancellationToken cancellationToken)
    {
        var output = parsed.Option("output");

        // The startup project configures the DbContext (DI); in a typical single-project Rask app it's the
        // same project that owns the migrations, so it defaults to --project.
        var startupProject = parsed.Option("startup-project") ?? project;

        // Before the confirmation and before the dotnet-ef install: a dry run changes nothing, so asking
        // permission for it — or refusing it outright for want of a terminal, which is what happened —
        // makes the one safe way to inspect a destructive command the hardest to reach. `drop` and
        // `update` are the destructive and the slow one, and neither told you what it was about to do
        // against which project (#600).
        if (parsed.HasFlag("dry-run"))
        {
            WriteEfDryRun(subcommand, parsed, name, project, startupProject);
            return 0;
        }

        // `--yes`'s own help has always said it "skips the confirmation prompt" — and there was no
        // prompt. `dotnet ef database drop` does its own, but only when it has a terminal, so a drop run
        // from a script destroyed the database with nothing asked. Ask here, where we know the answer
        // matters, and refuse rather than guess when there's nobody to ask.
        if (string.Equals(subcommand, "drop", StringComparison.Ordinal)
            && !parsed.HasFlag("yes")
            && await ConfirmDropAsync(startupProject).ConfigureAwait(false) is { } declined)
        {
            return declined;
        }

        if (!await EfToolProbe.EnsureAsync(_process, Console, cancellationToken).ConfigureAwait(false))
        {
            return 1;
        }

        await EnsureDesignPackageAsync(startupProject, cancellationToken).ConfigureAwait(false);

        // A drop that got here was confirmed — by --yes, or by the question above — so EF is not asked to ask again.
        var confirmed = parsed.HasFlag("yes") || string.Equals(subcommand, "drop", StringComparison.Ordinal);
        var efArgs = BuildEfArguments(subcommand, name, project, startupProject, parsed.Option("context"), output, confirmed, parsed.Passthrough);

        if (parsed.HasFlag("json"))
        {
            return await ListAsJsonAsync(efArgs, cancellationToken).ConfigureAwait(false);
        }

        var exit = await _process.RunAsync("dotnet", efArgs, _workingDirectory, cancellationToken, _buildEnvironment)
            .ConfigureAwait(false);
        if (exit != 0 || !RunsDataSteps(subcommand, name, parsed, startupProject))
        {
            return exit;
        }

        // `dotnet ef` applies the schema and runs no C#; the app runs its migrations' data steps itself.
        return await _process.RunAsync("dotnet", DataStepArguments(startupProject), _workingDirectory, cancellationToken, _buildEnvironment)
            .ConfigureAwait(false);
    }

    private void WriteEfDryRun(string subcommand, ParsedArguments parsed, string? name, string project, string startupProject)
    {
        var efArgs = BuildEfArguments(
            subcommand, name, project, startupProject, parsed.Option("context"), parsed.Option("output"), parsed.HasFlag("yes"), parsed.Passthrough);
        WriteDryRun("run", "dotnet " + string.Join(' ', efArgs));
        WriteDryRun("run it in", _workingDirectory);
        if (RunsDataSteps(subcommand, name, parsed, startupProject))
        {
            WriteDryRun("then run", "dotnet " + string.Join(' ', DataStepArguments(startupProject)));
        }
    }

    /// <summary>
    ///     Whether an update is followed by the app's own <c>rask db migrate</c>, which runs the data steps
    ///     (<c>b.Data(…)</c>) of its migrations: only a whole update — not one to a target, which may be a step back —
    ///     of the one context of a RaskApp whose migrations declare a data step. Anything else has none to run, and a
    ///     host wired by hand would serve rather than answer the command.
    /// </summary>
    private bool RunsDataSteps(string subcommand, string? target, ParsedArguments parsed, string startupProject)
    {
        if (!string.Equals(subcommand, "update", StringComparison.Ordinal) || target is not null || parsed.Option("context") is not null)
        {
            return false;
        }

        var directory = startupProject.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)
            ? Path.GetDirectoryName(startupProject) ?? startupProject
            : startupProject;
        var program = Path.Combine(directory, "Program.cs");
        return _fileSystem.FileExists(program) &&
               _fileSystem.ReadAllText(program).Contains("RaskApp.Create", StringComparison.Ordinal) &&
               _fileSystem.ListFilesRecursive(directory, "*.cs").Any(DeclaresDataStep);
    }

    // A migration's Up that calls the data-step extension: `b.Data(async () => …)`.
    private bool DeclaresDataStep(string file)
    {
        var text = _fileSystem.ReadAllText(file);
        return text.Contains("MigrationBuilder", StringComparison.Ordinal) && text.Contains(".Data(", StringComparison.Ordinal);
    }

    /// <summary>The <c>dotnet run</c> that has the app run its migrations' data steps, after <c>dotnet ef</c> built it.</summary>
    internal static IReadOnlyList<string> DataStepArguments(string startupProject) =>
        ["run", "--project", startupProject, "--no-build", "--", "rask", "db", "migrate"];

    /// <summary>Asks before a drop; the exit code to stop with when the answer is no (or cannot be asked), else null.</summary>
    private async Task<int?> ConfirmDropAsync(string startupProject)
    {
        if (Console.IsInputRedirected)
        {
            Console.WriteErrorLine("`rask db drop` deletes the database. Pass --yes to confirm — there's no terminal to ask on.", ConsoleStyle.Error);
            return 1;
        }

        if (!new Prompt(Console).Confirm($"Drop the database for '{Path.GetFileName(startupProject)}'? This deletes it and everything in it.", @default: false))
        {
            await Console.Out.WriteLineAsync("Left it alone.").ConfigureAwait(false);
            return 0;
        }

        return null;
    }

    /// <summary>
    ///     <c>rask db list --json</c>. Asks <c>dotnet ef</c> for JSON rather than parsing its human
    ///     listing, then re-emits it in this CLI's shape.
    /// </summary>
    /// <remarks>
    ///     EF prints a preamble to stdout before the document — "Build started...", "Build succeeded.",
    ///     and sometimes a tools-version warning — so the payload has to be found rather than assumed to
    ///     start at byte zero. It is not delimited by markers; the array simply begins at the first line
    ///     that is <c>[</c>. Verified against real <c>dotnet ef migrations list --json</c> output, and
    ///     pinned by a fixture test using a captured copy of it.
    /// </remarks>
    private async Task<int> ListAsJsonAsync(IReadOnlyList<string> efArgs, CancellationToken cancellationToken)
    {
        var result = await _process
            .CaptureAsync("dotnet", [.. efArgs, "--json"], _workingDirectory, cancellationToken, _buildEnvironment)
            .ConfigureAwait(false);

        if (result.ExitCode != 0)
        {
            // EF already explained itself on stderr; repeating it here in a different voice would only
            // make the real message harder to find.
            Console.WriteErrorLine(result.StandardError.Trim(), ConsoleStyle.Error);
            return 1;
        }

        if (ExtractJsonArray(result.StandardOutput) is not { } payload)
        {
            return Fail(
                "Could not find the migration list in `dotnet ef`'s output. Run `rask db list` without "
                + "--json to see what it printed.");
        }

        var migrations = JsonSerializer.Deserialize(payload, CliJsonContext.Default.EfMigrationArray) ?? [];
        JsonOutput.Write(
            Console,
            new MigrationListReport([.. migrations.Select(m => new MigrationEntry(m.Id, m.Name, m.Applied))]),
            CliJsonContext.Default.MigrationListReport);
        return 0;
    }

    /// <summary>The JSON document inside EF's output, or null when there isn't one.</summary>
    internal static string? ExtractJsonArray(string stdout)
    {
        var lines = stdout.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (string.Equals(lines[i].Trim(), "[", StringComparison.Ordinal))
            {
                return string.Join('\n', lines.Skip(i));
            }
        }

        return null;
    }

    // The EF Core tools need the startup project to reference Microsoft.EntityFrameworkCore.Design:
    // without it `dotnet ef` fails with a terse message. A scaffold with the data battery already
    // references it, but a hand-built one (or a demo that uses EnsureCreated) may not — so add it for the
    // user (like the dotnet-ef tool install above), at the EF version Rask itself is built against: left
    // unversioned, `dotnet add` takes the newest on nuget.org, one patch ahead of the EF that Rask.Server
    // restores, and the app's test project then fails to load EF at all. `dotnet add package` restores too, so the subsequent `dotnet ef` build picks it up. This
    // never blocks: if we can't confidently read the startup project's csproj we stay quiet rather than
    // touch a setup we can't see (e.g. the ref comes from imported props), and a failed add still lets
    // `dotnet ef` run so the user sees EF's own guidance.
    private async Task EnsureDesignPackageAsync(string startupProject, CancellationToken cancellationToken)
    {
        string csproj;
        try
        {
            var resolved = ProjectLocator.ResolveCsproj(_fileSystem, startupProject);
            if (resolved is null || _fileSystem.ReadAllText(resolved).Contains("Microsoft.EntityFrameworkCore.Design", StringComparison.Ordinal))
            {
                return;
            }

            csproj = resolved;
        }
        catch (IOException)
        {
            // Unreadable project file — leave it to `dotnet ef` rather than fail the command over it.
            return;
        }

        Console.WriteLine("Adding Microsoft.EntityFrameworkCore.Design to the startup project (required by the EF Core tools)…", ConsoleStyle.Dim);
        var exit = await _process.RunAsync("dotnet", ["add", csproj, "package", "Microsoft.EntityFrameworkCore.Design", "--version", EfCorePin.Version], _workingDirectory, cancellationToken).ConfigureAwait(false);
        if (exit != 0)
        {
            WriteWarning($"  Couldn't add it automatically — add it manually: dotnet add \"{csproj}\" package Microsoft.EntityFrameworkCore.Design --version {EfCorePin.Version}");
        }
    }

    private static bool ValidatePositional(string subcommand, string? name, bool remote, out string? error)
    {
        error = null;
        switch (subcommand)
        {
            case "add" when string.IsNullOrWhiteSpace(name):
                error = "'rask db add' needs a migration name, e.g. rask db add InitialCreate.";
                return false;
            // On a database server a deployed app restores from its own backups, so --remote needs no file; SQLite's
            // remote restore without one is refused once the app says it is on SQLite (DbCommand.Server.cs).
            case "restore" when string.IsNullOrWhiteSpace(name) && !remote:
                error = "'rask db restore' needs the backup file to restore, e.g. rask db restore app-20260805-081500.db.";
                return false;
            case "remove" or "list" or "drop" or "backup" or "backups" or "verify-backup" when name is not null:
                error = $"'rask db {subcommand}' takes no name argument.";
                return false;
            default:
                // 'update' accepts an optional target migration; the others are already covered above.
                return true;
        }
    }

    /// <summary>
    /// Build the <c>dotnet ef …</c> argument list. Pure and deterministic, so it is unit-tested directly
    /// (like <see cref="DotnetWatchInvocation.BuildDotnetArguments"/>).
    /// </summary>
    internal static IReadOnlyList<string> BuildEfArguments(
        string subcommand,
        string? name,
        string project,
        string startupProject,
        string? context,
        string? output,
        // Named for EF's flag, not ours: this is what becomes `dotnet ef database drop --force`. It is
        // fed from rask's --yes, which is a different question (skip MY prompt) that happens to imply
        // the same answer downstream (skip EF's).
        bool force,
        IReadOnlyList<string> passthrough)
    {
        var args = new List<string> { "ef" };
        AddEfVerb(args, subcommand, name, output, force);

        args.Add("--project");
        args.Add(project);
        args.Add("--startup-project");
        args.Add(startupProject);

        if (!string.IsNullOrWhiteSpace(context))
        {
            args.Add("--context");
            args.Add(context);
        }

        // Forwarded verbatim (e.g. --verbose, --connection). These are dotnet-ef options, so they are
        // appended as ordinary arguments rather than after a '--' separator (which ef reserves for the app).
        args.AddRange(passthrough);

        return args;
    }

    private static void AddEfVerb(List<string> args, string subcommand, string? name, string? output, bool force)
    {
        switch (subcommand)
        {
            case "add":
                args.Add("migrations");
                args.Add("add");
                args.Add(name!);
                if (!string.IsNullOrWhiteSpace(output))
                {
                    args.Add("--output-dir");
                    args.Add(output);
                }

                break;

            case "remove":
                args.Add("migrations");
                args.Add("remove");
                break;

            case "list":
                args.Add("migrations");
                args.Add("list");
                break;

            case "update":
                args.Add("database");
                args.Add("update");
                if (!string.IsNullOrWhiteSpace(name))
                {
                    args.Add(name);
                }

                break;

            case "drop":
                args.Add("database");
                args.Add("drop");
                if (force)
                {
                    args.Add("--force");
                }

                break;
        }
    }
}
