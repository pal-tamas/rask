using System.Globalization;
using System.Text;
using Rask.Cli.Scaffolding;

namespace Rask.Cli.Commands;

/// <summary>
/// <c>rask db backup|backups|verify-backup --remote</c> for an app on PostgreSQL: the box takes its backups, not the app —
/// the WAL is the whole server's (one server holds every app's database) and the tools must be the server's own version —
/// so each one is a step of the CLI's <c>pg-backup.sh</c> run as root on the box over ssh (as <c>rehearse.sh</c> is), the
/// tools inside the server's container. <c>--setup</c> sets the server's archiving up and installs the script and its cron
/// file once; a secret (the destination's SAS, a read SAS) reaches the box only in an owner-only file copied with scp and
/// removed there, never on a command line.
/// </summary>
internal sealed class PostgresBox(
    IConsole console, IProcessRunner process, IFileSystem fileSystem, string host, BoxDatabase where, Func<string, string?> environment)
{
    /// <summary>The script's name on the box's command line.</summary>
    internal const string ScriptName = "pg-backup";

    /// <summary>Where the box's backups go (<c>--setup</c>): an Azure Blob container URL or a directory.</summary>
    internal const string DestinationVariable = "RASK_BACKUP_DESTINATION";

    /// <summary>The create-only SAS the box writes with (<c>--setup</c>).</summary>
    internal const string SasVariable = "RASK_BACKUP_SAS";

    /// <summary>The URL pinged after every run that left nothing unsent (<c>--setup</c>).</summary>
    internal const string HeartbeatVariable = "RASK_BACKUP_HEARTBEAT";

    private readonly SshTarget _target = SshTarget.Parse(host);

    /// <summary>Runs <paramref name="subcommand"/>; the exit code.</summary>
    public async Task<int> RunAsync(string subcommand, bool setup, bool yes, string? readSas, CancellationToken cancellationToken)
    {
        if (setup)
        {
            return await SetupAsync(yes, cancellationToken).ConfigureAwait(false);
        }

        return subcommand switch
        {
            "backup" => await StepAsync("dump", [where.Database, "copy", "-"], secrets: null, withScript: false, cancellationToken).ConfigureAwait(false),
            "backups" => await StepAsync("list", [where.Database], ReadSecrets(readSas), withScript: false, cancellationToken).ConfigureAwait(false),
            "verify-backup" => await StepAsync("verify", [where.Database], ReadSecrets(readSas), withScript: false, cancellationToken).ConfigureAwait(false),
            _ => NotYet(subcommand),
        };
    }

    private int NotYet(string subcommand)
    {
        console.WriteErrorLine(
            $"'rask db {subcommand} --remote' on PostgreSQL is not in this Rask yet: restore by hand from the dumps 'rask db backups --remote' lists (pg_restore into a new database, then rename).",
            ConsoleStyle.Error);
        return 1;
    }

    private Task<int> SetupAsync(bool yes, CancellationToken cancellationToken)
    {
        var lines = new StringBuilder();
        Add(lines, "BACKUP_URL", DestinationVariable);
        Add(lines, "BACKUP_SAS", SasVariable);
        Add(lines, "HEARTBEAT_URL", HeartbeatVariable);
        return StepAsync("setup", [where.Database, yes ? "yes" : "no"], lines.Length == 0 ? null : lines.ToString(), withScript: true, cancellationToken);
    }

    private void Add(StringBuilder lines, string key, string variable)
    {
        if (environment(variable) is { Length: > 0 } value)
        {
            lines.Append(key).Append('=').Append(value.Trim()).Append('\n');
        }
    }

    private static string? ReadSecrets(string? readSas) => readSas is { Length: > 0 } sas ? "READ_SAS=" + sas.Trim() + "\n" : null;

    /// <summary>
    /// One step on the box, its output streamed here. <paramref name="secrets"/>, when given, go first in an owner-only file
    /// (scp), whose name is the step's last argument ("-" when there is none); it is removed on the box whatever happened.
    /// </summary>
    private async Task<int> StepAsync(
        string step, IReadOnlyList<string> arguments, string? secrets, bool withScript, CancellationToken cancellationToken)
    {
        var script = Render(withScript);
        string? uploaded = null;
        string? local = null;
        try
        {
            if (secrets is not null)
            {
                uploaded = $".rask-pg-backup-{Guid.NewGuid():N}.env";
                local = Path.Combine(Path.GetTempPath(), uploaded);
                fileSystem.WriteSecretText(local, secrets);
                if (await process.RunAsync("scp", ScpArguments(_target, local, uploaded), null, cancellationToken).ConfigureAwait(false) != 0)
                {
                    console.WriteErrorLine($"Could not copy the settings to {host} (scp): nothing was changed.", ConsoleStyle.Error);
                    return 1;
                }
            }

            // every step but a dump takes the uploaded file's name, or "-" for none
            List<string> line = [step, .. arguments];
            if (step is not "dump")
            {
                line.Add(uploaded ?? "-");
            }

            var args = BoxScript.SshArguments(_target, script, ScriptName, line);
            var exit = await process.RunAsync("ssh", args, null, cancellationToken).ConfigureAwait(false);
            return exit is 0 or 2 ? exit : 1; // a refusal (2) stays one; any other failure is 1
        }
        finally
        {
            if (local is not null)
            {
                fileSystem.TryDelete(local);
            }

            if (uploaded is not null)
            {
                // The step removes it as it reads it; this is for a step that stopped before.
                await process.CaptureAsync("ssh", [.. _target.ConnectionArguments(), "rm -f -- " + HostBootstrap.ShellQuote(uploaded)], null, CancellationToken.None)
                    .ConfigureAwait(false);
            }
        }
    }

    /// <summary>The scp arguments copying <paramref name="local"/> into the ssh user's home on the box as <paramref name="name"/>, mode kept (0600).</summary>
    internal static IReadOnlyList<string> ScpArguments(SshTarget target, string local, string name)
    {
        var args = new List<string> { "-q", "-p", "-o", "BatchMode=yes", "-o", "ConnectTimeout=10" };
        if (target.Port is { } port)
        {
            args.AddRange(["-P", port.ToString(CultureInfo.InvariantCulture)]);
        }

        args.AddRange(["--", local, target.Destination + ":" + name]);
        return args;
    }

    /// <summary>The box script with this server's settings; with the script itself (base64) for setup to install.</summary>
    internal string Render(bool withScript)
    {
        var script = BoxScript.Load("pg-backup.sh");
        List<KeyValuePair<string, object>> settings = [new("server", where.Server)];
        if (withScript)
        {
            settings.Add(new("script_b64", Convert.ToBase64String(Encoding.UTF8.GetBytes(script))));
        }

        return BoxScript.Render(script, settings);
    }
}
