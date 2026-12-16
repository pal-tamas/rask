using System.Globalization;

namespace Rask.Cli.Commands;

/// <summary>
/// <c>rask db backup|restore|backups|verify-backup --remote</c> for an app on a database server: the app's own commands
/// (Rask.Server's BackupCommands) run inside its running container (<see cref="AppExec"/>), with its own connection
/// string and backup settings. The backup goes where the app sends its scheduled ones; a restore reads them back with the
/// read SAS given here as <c>RASK_BACKUP_READ_SAS</c> — the box never holds it — restores beside the database, checks
/// it, and swaps it in, keeping the database it replaces. On PostgreSQL the app answers only where its database is
/// (<see cref="AppExec.OnTheBox"/>): the box takes its backups and restores them, through <see cref="PostgresBox"/>.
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
        string subcommand, string host, string slug, string? file, string? at, bool force, bool setup, CancellationToken cancellationToken)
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

        var readSas = ReadEnvironment(ReadSasVariable);
        var secrets = readSas is { Length: > 0 } sas ? new[] { "Rask__Backups__ReadSas=" + sas } : [];
        var when = at is null ? Array.Empty<string>() : ["--at", at];

        if (setup)
        {
            return await SetupAsync(exec, running, host, subcommand, force, readSas, cancellationToken).ConfigureAwait(false);
        }

        if (subcommand is not "restore")
        {
            // The app's own secrets only where it reads backups back; on PostgreSQL it answers where it is and does nothing.
            var answer = await exec.CaptureAsync(host, running, ["db", subcommand], subcommand is "backup" ? [] : secrets, cancellationToken).ConfigureAwait(false);
            if (OnTheBox(answer) is { } box)
            {
                return await Box(host, box).RunAsync(subcommand, setup: false, force, readSas, cancellationToken).ConfigureAwait(false);
            }

            return Answered(answer) ? Relay(answer) : null;
        }

        // The plan first — what would be restored, to which moment — then the question, then the restore.
        var plan = await exec.CaptureAsync(host, running, ["db", "restore", "--dry-run", .. when], secrets, cancellationToken).ConfigureAwait(false);
        if (OnTheBox(plan) is { } onBox)
        {
            return await RestoreOnTheBoxAsync(Box(host, onBox), host, slug, at, force, cancellationToken).ConfigureAwait(false);
        }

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
    /// A restore on PostgreSQL, as SQL Server's goes: the plan said, the question asked, then the box restores the moment
    /// beside the database from its base backup and archived WAL, checks it, swaps it in and keeps the one it replaced.
    /// </summary>
    private async Task<int> RestoreOnTheBoxAsync(PostgresBox box, string host, string slug, string? at, bool force, CancellationToken cancellationToken)
    {
        DateTimeOffset? moment = null;
        if (at is not null)
        {
            if (!DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsed))
            {
                Console.WriteErrorLine($"--at '{at}' is not a moment: 2026-12-03T09:15:00Z (UTC unless it says otherwise).", ConsoleStyle.Error);
                return 2;
            }

            moment = parsed;
        }

        var plan = await box.RestoreAsync(moment, plan: true, cancellationToken).ConfigureAwait(false);
        if (plan != 0)
        {
            return plan;
        }

        if (!TryConfirm($"Restore {slug}'s database on {host} to the plan above? It is restored beside the database, checked, and swapped in; the database it replaces is kept.", force, out var declined))
        {
            return declined;
        }

        return await box.RestoreAsync(moment, plan: false, cancellationToken).ConfigureAwait(false);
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

    // --setup asks where first and takes nothing: on SQL Server `db backup` would take a backup. Null when the app is on
    // no PostgreSQL (or its Rask cannot say), for the caller to refuse.
    private async Task<int?> SetupAsync(
        AppExec exec, AppExec.Target running, string host, string subcommand, bool force, string? readSas, CancellationToken cancellationToken)
    {
        var asked = await exec.CaptureAsync(host, running, ["db", "where"], [], cancellationToken).ConfigureAwait(false);
        return asked.ExitCode == 0 && BoxDatabase.TryParse(asked.StandardOutput, out var where) && where.OnTheBox
            ? await Box(host, where).RunAsync(subcommand, setup: true, force, readSas, cancellationToken).ConfigureAwait(false)
            : null;
    }

    // Where the database is, when the app answered that the box takes its backups (PostgreSQL); else null.
    private static BoxDatabase? OnTheBox(ProcessResult answer) =>
        answer.ExitCode == AppExec.OnTheBox && BoxDatabase.TryParse(answer.StandardOutput, out var where) && where.OnTheBox ? where : null;

    private PostgresBox Box(string host, BoxDatabase where) => new(Console, _process, _fileSystem, host, where, ReadEnvironment);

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
