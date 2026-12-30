using Rask.Cli.Commands;
using Rask.Cli.Scaffolding;

namespace Rask.Cli;

/// <summary>
///     The command line of Rask: it writes a new project, runs it with hot reload, looks after its database and ships it to a server.
/// </summary>
/// <remarks>
///     <commands />
///     <para><b>Help and typing mistakes</b></para>
///     <para>
///         <c>rask new --help</c> shows a command's options and examples. <c>rask</c> alone, on a terminal, asks what to create. A mistyped
///         command or option is answered with the one you probably meant, and a wrong value with the ones there are.
///     </para>
///     <para><b>See it first: --dry-run</b></para>
///     <para>
///         <c>--dry-run</c> prints what a command would do and changes nothing. <c>--json</c> prints a document and nothing else, for a
///         script; a value nobody knows is left out of it.
///     </para>
///     <para><b>In a script</b></para>
///     <list type="table">
///         <listheader><term>Exit code</term><description>Meaning</description></listheader>
///         <item><term><c>0</c></term><description>It is done.</description></item>
///         <item><term><c>1</c></term><description>What you asked for failed: a build error, a server out of reach, a refused deploy.</description></item>
///         <item><term><c>2</c></term><description>The command line was wrong: an unknown option, a missing value.</description></item>
///         <item><term><c>130</c></term><description>Stopped with Ctrl+C.</description></item>
///     </list>
///     <para>
///         A command that asks before it destroys something refuses when nobody can answer. <c>--yes</c> answers for you.
///         <c>--force</c> on <c>rask new</c> is another thing: it overwrites files.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Looking for a command that writes a page or an aggregate. There is none: that is C# you write, and every guide shows it as code
///         you can copy. <see href="https://rask.sh/docs/guides/00-overview/">The tutorial</see> builds a whole app that way.
///     </para>
/// </remarks>
/// <example>
///     <code lang="bash">
/// curl -sSL https://rask.sh/rask.sh | sh
/// rask new Shop
/// cd Shop
/// rask dev
///     </code>
/// </example>
/// <page address="cli" title="The rask CLI" group="Command line" order="1" search="The rask CLI: create, run, migrate, deploy" description="Every command of the rask tool with its options and examples: create a C# web app, run it with hot reload, migrate its database and deploy it to a server." />
internal sealed class CliApplication
{
    private readonly IConsole _console;
    private readonly IReadOnlyList<CliCommand> _commands;

    public CliApplication(IConsole console, IReadOnlyList<CliCommand> commands)
    {
        _console = console;
        _commands = commands;
    }

    /// <summary>The commands this application routes to — the source for help, completion, and contract tests.</summary>
    public IReadOnlyList<CliCommand> Commands => _commands;

    /// <summary>Wire the real command set with production collaborators.</summary>
    public static CliApplication CreateDefault(IConsole console, IProcessRunner process, IFileSystem fileSystem)
    {
        var commands = new List<CliCommand>
        {
            new NewCommand(console, fileSystem, process, Environment.CurrentDirectory) { Feed = PackageFeed.NuGetOrg },
            new DevCommand(console, process, fileSystem, new BrowserLauncher(process), Environment.CurrentDirectory),
            new DbCommand(console, fileSystem, process, Environment.CurrentDirectory),
            new DeployCommand(console, fileSystem, process, Environment.CurrentDirectory) { ShareSshConnection = true, ReadEnvironment = Environment.GetEnvironmentVariable },
            new HostCommand(console, fileSystem, process, Environment.CurrentDirectory),
            new CiCommand(console, fileSystem, process, Environment.CurrentDirectory),
            new InfoCommand(console, process),
            new DoctorCommand(console, fileSystem, process, Environment.CurrentDirectory),
        };

        // Completion reflects the live command set (names + option schemas), so it is added last with a
        // reference to the same list it will introspect.
        commands.Add(new CompletionCommand(console, commands));
        return new(console, commands);
    }

    public async Task<int> RunAsync(IReadOnlyList<string> args, CancellationToken cancellationToken)
    {
        if (args.Count == 0)
        {
            // Bare `rask` on a terminal is someone with nothing yet, so start the thing they came for: the
            // new-project wizard asks its way to a scaffolded app. Off a terminal it stays a help page —
            // `rask | head`, a Dockerfile line, and CI all expect text and an exit code, not a question.
            if (!_console.IsInputRedirected && TryGetCommand("new", out var wizard))
            {
                return await wizard.ExecuteAsync([], cancellationToken).ConfigureAwait(false);
            }

            CommandHelp.RenderTopLevel(_console, _commands, toError: false);
            return 0;
        }

        var first = args[0];

        if (first is "-h" or "--help" or "help")
        {
            if (args.Count > 1 && TryGetCommand(args[1], out var helpTarget))
            {
                CommandHelp.RenderCommand(_console, helpTarget);
            }
            else
            {
                CommandHelp.RenderTopLevel(_console, _commands, toError: false);
            }

            return 0;
        }

        if (first is "-v" or "--version" or "version")
        {
            await _console.Out.WriteLineAsync(CliMetadata.Version, cancellationToken).ConfigureAwait(false);
            return 0;
        }

        if (!TryGetCommand(first, out var command))
        {
            var near = Suggest.Closest(first, _commands.SelectMany(c => c.Aliases.Prepend(c.Name)));
            var resolved = near is not null && TryGetCommand(near, out var suggested) ? suggested.Name : near;
            _console.WriteErrorLine(
                resolved is null ? $"Unknown command '{first}'." : $"Unknown command '{first}'. Did you mean '{resolved}'?",
                ConsoleStyle.Error);
            CommandHelp.RenderTopLevel(_console, _commands, toError: true);

            // A command that doesn't exist is a wrong command line, not a command that ran and failed.
            return CliCommand.UsageExitCode;
        }

        var rest = args.Skip(1).ToArray();
        if (RequestsHelp(rest))
        {
            CommandHelp.RenderCommand(_console, command);
            return 0;
        }

        return await command.ExecuteAsync(rest, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// True if a top-level <c>--help</c>/<c>-h</c> precedes any <c>--</c> passthrough separator. Tokens
    /// after <c>--</c> belong to the user's app (e.g. <c>rask dev -- --help</c>), not to the CLI.
    /// <para>
    /// This scan is why <c>-h</c> is reserved CLI-wide and no command may declare it as a short name: it
    /// runs before the command's own parser, so a command that spelled <c>--host</c> as <c>-h</c> would
    /// silently print help instead of running (<c>CliApplicationTests</c> guards the reservation).
    /// </para>
    /// </summary>
    private static bool RequestsHelp(IReadOnlyList<string> args)
    {
        foreach (var token in args)
        {
            if (string.Equals(token, "--", StringComparison.Ordinal))
            {
                break;
            }

            if (token is "--help" or "-h")
            {
                return true;
            }
        }

        return false;
    }

    private bool TryGetCommand(string name, out CliCommand command)
    {
        var match = _commands.FirstOrDefault(candidate =>
            candidate.Name.Equals(name, StringComparison.Ordinal) || candidate.Aliases.Contains(name, StringComparer.Ordinal));
        command = match!;
        return match is not null;
    }
}
