namespace Rask.Cli.Commands;

/// <summary>
/// <c>rask db backup|restore|backups|verify-backup --remote</c> for an app on a database server: the app's own commands
/// (Rask.Server's BackupCommands) run inside its running container (<see cref="AppExec"/>), with its own connection
/// string and backup settings. The backup goes where the app sends its scheduled ones; a restore reads them back with the
/// read SAS given here as <c>RASK_BACKUP_READ_SAS</c> — the box never holds it — restores beside the database, checks
/// it, and swaps it in, keeping the database it replaces.
/// </summary>
internal sealed partial class DbCommand
{
    /// <summary>The environment variable a restore, a listing and a verification read the backups with.</summary>
    internal const string ReadSasVariable = "RASK_BACKUP_READ_SAS";

    /// <summary>Reads this machine's environment; a test swaps it.</summary>
    internal Func<string, string?> ReadEnvironment { get; set; } = Environment.GetEnvironmentVariable;

    /// <summary>
    /// The exit code, when the deployed app answered as one on a database server; null when it is on SQLite or its Rask
    /// predates these commands — then the file copy (<see cref="ExecuteFileActionAsync"/>) is what backs it up.
    /// </summary>
    private async Task<int?> ServerBackupsAsync(
        string subcommand, string host, string slug, string? file, string? at, bool force, CancellationToken cancellationToken)
    {
        if (subcommand is "restore" && file is not null)
        {
            return null; // a file to restore is SQLite's
        }

        var exec = new AppExec(_process, _fileSystem, _workingDirectory);
        if (await exec.FindAsync(host, slug, cancellationToken).ConfigureAwait(false) is not { } running)
        {
            return null;
        }

        var secrets = ReadEnvironment(ReadSasVariable) is { Length: > 0 } sas ? new[] { "Rask__Backups__ReadSas=" + sas } : [];
        var when = at is null ? Array.Empty<string>() : ["--at", at];
        if (subcommand is not "restore")
        {
            var answer = await exec.CaptureAsync(host, running, ["db", subcommand], subcommand is "backup" ? [] : secrets, cancellationToken).ConfigureAwait(false);
            return Answered(answer) ? Relay(answer) : null;
        }

        // The plan first — what would be restored, to which moment — then the question, then the restore.
        var plan = await exec.CaptureAsync(host, running, ["db", "restore", "--dry-run", .. when], secrets, cancellationToken).ConfigureAwait(false);
        if (!Answered(plan))
        {
            return null;
        }

        if (Relay(plan) != 0)
        {
            return 1;
        }

        if (!TryConfirm($"Restore {slug}'s database on {host} to the plan above? It is restored beside the database, checked, and swapped in; the database it replaces is kept.", force, out var declined))
        {
            return declined;
        }

        var restored = await exec.CaptureAsync(host, running, ["db", "restore", .. when], secrets, cancellationToken).ConfigureAwait(false);
        return Relay(restored);
    }

    /// <summary>
    /// Why <paramref name="subcommand"/> cannot go on once the app answered it has no server backups (SQLite), or null
    /// when the file copy is what it does there.
    /// </summary>
    private static string? NoServerBackups(string subcommand, string host, string slug, string? file) => subcommand switch
    {
        "backups" or "verify-backup" =>
            $"'rask db {subcommand}' is for an app on a database server; {slug} on {host} is not one (or runs no Rask that has it). Its backups are the files 'rask db backup --remote' writes.",
        "restore" when file is null =>
            $"'rask db restore' needs the backup file to restore: {slug} on {host} keeps its database in SQLite, e.g. rask db restore {slug}-20260805-081500.db --remote.",
        _ => null,
    };

    // Whether the app answered as one with server backups — not SQLite's "not here", nor an older Rask's usage.
    private static bool Answered(ProcessResult answer) => answer.ExitCode != AppExec.NotHere && !AppExec.Predates(answer);

    // The app's answer, said here: its output as it is, its errors as errors; its exit code.
    private int Relay(ProcessResult answer)
    {
        foreach (var line in answer.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            Console.Out.WriteLine(line.TrimEnd('\r'));
        }

        foreach (var line in answer.StandardError.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            Console.WriteErrorLine(line.TrimEnd('\r'), answer.ExitCode == 0 ? ConsoleStyle.Warning : ConsoleStyle.Error);
        }

        return answer.ExitCode;
    }
}
