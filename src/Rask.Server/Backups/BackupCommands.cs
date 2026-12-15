using System.Globalization;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Backups;

/// <summary>
/// The app's own backup commands (<c>dotnet App.dll rask db …</c>, see <c>AppCommand</c>): what <c>rask db backup|backups|
/// restore|verify-backup --remote</c> runs inside the deployed app — with its own connection string and settings, so the
/// CLI needs neither — and what <c>rask deploy</c> runs for its pre-deploy backup and its migration rehearsal.
/// </summary>
internal static class BackupCommands
{
    /// <summary>What a command exits with on an app whose database has no server backups: SQLite's are the CLI's file copy.</summary>
    internal const int NotHere = 4;

    /// <summary>
    /// What a command exits with on an app on PostgreSQL: the box takes its backups (the cluster's WAL archive, the server's
    /// own tools), so the app did nothing and answered only where its database is (<see cref="DatabaseWhere.Line"/>), for
    /// <c>rask db … --remote</c> to go to the box with.
    /// </summary>
    internal const int OnTheBox = 5;

    internal const string Help =
        "  rask db where               Where the database is: provider=… server=… database=… (never a password).\n"
        + "  rask db backup [--label L]  Take a backup now (COPY_ONLY: the schedule's chain goes on) and send it.\n"
        + "  rask db backups             List the backups at the destination (needs Rask__Backups__ReadSas on Azure Blob).\n"
        + "  rask db restore [--at T]    Restore the newest backup, or the moment T (UTC), beside the database, check it, swap\n"
        + "                              it in and keep the one it replaces. --dry-run says the plan and stops.\n"
        + "  rask db verify-backup       Restore the newest backup into a throwaway database, check it, drop it.\n"
        + "  rask db copy                A copy of the database on the same server, for a migration rehearsal; prints its name.\n"
        + "  rask db drop-copy <name>    Drop a copy rask db copy (or a restore) made.";

    /// <summary>Whether <paramref name="command"/> (past <c>rask</c>) is one of these.</summary>
    internal static bool Names(IReadOnlyList<string> command) =>
        command.Count >= 2 && string.Equals(command[0], "db", StringComparison.Ordinal)
        && command[1] is "where" or "backup" or "backups" or "restore" or "verify-backup" or "copy" or "drop-copy";

    /// <summary>Runs <paramref name="command"/> (past <c>rask</c>); the exit code.</summary>
    internal static async Task<int> RunAsync(
        IServiceProvider services, IReadOnlyList<string> command, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        if (await Where(services, command, output, error, cancellationToken).ConfigureAwait(false) is { } answered)
        {
            return answered;
        }

        if (services.GetService<BackupRestorer>() is not { } restorer || services.GetService<BackupRunner>() is not { } runner)
        {
            await Say(
                error,
                "This app's database has no server backups here: on SQLite, rask db backup (the CLI) copies the file; "
                + "a database battery that is off has nothing to back up.",
                cancellationToken).ConfigureAwait(false);
            return NotHere;
        }

        var options = Options.Parse(command.Skip(2).ToList());
        if (options.Error is { } wrong)
        {
            await error.WriteLineAsync(wrong.AsMemory(), cancellationToken).ConfigureAwait(false);
            return 2;
        }

        try
        {
            return command[1] switch
            {
                "backup" => await BackUp(runner, options, output, error, cancellationToken).ConfigureAwait(false),
                "backups" => await List(restorer, output, cancellationToken).ConfigureAwait(false),
                "restore" => await Restore(restorer, options, output, error, cancellationToken).ConfigureAwait(false),
                "verify-backup" => await Verify(restorer, output, cancellationToken).ConfigureAwait(false),
                "copy" => await Copy(restorer, output, cancellationToken).ConfigureAwait(false),
                _ => await DropCopy(restorer, options, output, error, cancellationToken).ConfigureAwait(false),
            };
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            await error.WriteLineAsync($"rask db {command[1]} failed: {e.Message}".AsMemory(), cancellationToken).ConfigureAwait(false);
            return 1;
        }
    }

    /// <summary>
    /// <c>rask db where</c>, and any backup command on an app on PostgreSQL (<see cref="OnTheBox"/>); null for a command
    /// the app's own backups run.
    /// </summary>
    private static async Task<int?> Where(
        IServiceProvider services, IReadOnlyList<string> command, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var asked = command[1] is "where";
        var onTheBox = services.GetService<BackupRunner>() is null;
        if (!asked && !onTheBox)
        {
            return null;
        }

        DatabaseWhere? where;
        try
        {
            where = services.GetService<DatabaseWhere>();
        }
        catch (InvalidOperationException e)
        {
            await Say(error, $"rask db {command[1]} failed: {e.Message}", cancellationToken).ConfigureAwait(false);
            return 1;
        }

        if (where is null)
        {
            return asked ? await NoServer(error, cancellationToken).ConfigureAwait(false) : null;
        }

        // The line alone on stdout: the CLI parses it. On PostgreSQL the command itself is the box's, so nothing was done.
        await Say(output, where.Line, cancellationToken).ConfigureAwait(false);
        if (asked)
        {
            return 0;
        }

        await Say(error, $"On PostgreSQL the box takes this database's backups: run 'rask db {command[1]} --remote' from the app's directory.", cancellationToken)
            .ConfigureAwait(false);
        return OnTheBox;
    }

    private static async Task<int> NoServer(TextWriter error, CancellationToken cancellationToken)
    {
        await Say(error, "This app's database is no database server's (SQLite, or the database battery is off): there is no server to name.", cancellationToken)
            .ConfigureAwait(false);
        return NotHere;
    }

    private static async Task<int> BackUp(BackupRunner runner, Options options, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var (taken, sent) = await runner.Take(BackupKind.Copy, options.Label, cancellationToken).ConfigureAwait(false);
        if (runner.Destination is null)
        {
            await Say(output, $"Backed up {runner.Database} to {runner.Staging.Local(taken.File)} — no Rask:Backups:Destination, so it stays on this box.", cancellationToken).ConfigureAwait(false);
            return 0;
        }

        if (!sent)
        {
            await Say(error, $"Backed up {runner.Database} as {taken.File}, but it could not be sent to {runner.Destination.Describe} (the app's log says why); it stays on the box and goes with the next run.", cancellationToken).ConfigureAwait(false);
            return 1;
        }

        await Say(output, $"Backed up {runner.Database} to {runner.Destination.Describe}/{taken.Path}.", cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> List(BackupRestorer restorer, TextWriter output, CancellationToken cancellationToken)
    {
        var all = await restorer.List(cancellationToken).ConfigureAwait(false);
        foreach (var backup in all)
        {
            var kind = backup.Kind.ToString().ToLowerInvariant();
            await Say(output, $"{BackupName.Say(backup.Taken)}  {kind,-4}  {backup.Label ?? "-",-12}  {backup.Path}", cancellationToken).ConfigureAwait(false);
        }

        return 0;
    }

    private static async Task<int> Restore(BackupRestorer restorer, Options options, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var (plan, why) = await restorer.Plan(options.At, cancellationToken).ConfigureAwait(false);
        if (plan is null)
        {
            await Say(error, why!, cancellationToken).ConfigureAwait(false);
            return 1;
        }

        await Say(output, $"Restore to {BackupName.Say(plan.Reaches)}: {string.Join(", ", plan.All.Select(static b => b.File))}", cancellationToken).ConfigureAwait(false);
        if (options.At is { } at && plan.Reaches < at)
        {
            await Say(output, $"The newest backup is from {BackupName.Say(plan.Reaches)}: what happened after it is not in any backup.", cancellationToken).ConfigureAwait(false);
        }

        if (options.DryRun)
        {
            return 0;
        }

        var (check, keptAs) = await restorer.Restore(plan, line => output.WriteLine(line), cancellationToken).ConfigureAwait(false);
        foreach (var line in check.Lines())
        {
            await Say(check.Whole ? output : error, line, cancellationToken).ConfigureAwait(false);
        }

        if (keptAs is null)
        {
            await Say(error, "The restored database failed its check, so it was dropped and the database was left as it was.", cancellationToken).ConfigureAwait(false);
            return 1;
        }

        await Say(output, $"Restored. The database it replaced is kept as {keptAs}; drop it when you no longer need it: rask db drop-copy {keptAs}", cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> Verify(BackupRestorer restorer, TextWriter output, CancellationToken cancellationToken)
    {
        var check = await restorer.Verify(line => output.WriteLine(line), cancellationToken).ConfigureAwait(false);
        foreach (var line in check.Lines())
        {
            await Say(output, line, cancellationToken).ConfigureAwait(false);
        }

        await Say(output, check.Whole ? "The newest backup restores whole." : "The newest backup does NOT restore whole.", cancellationToken).ConfigureAwait(false);
        return check.Whole ? 0 : 1;
    }

    private static async Task<int> Copy(BackupRestorer restorer, TextWriter output, CancellationToken cancellationToken)
    {
        // The name alone, on a line of its own: rask deploy reads it.
        await Say(output, await restorer.Copy(cancellationToken).ConfigureAwait(false), cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private static async Task<int> DropCopy(BackupRestorer restorer, Options options, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        if (options.Name is not { } name)
        {
            await Say(error, "rask db drop-copy needs the copy's name.", cancellationToken).ConfigureAwait(false);
            return 2;
        }

        await restorer.Drop(name, cancellationToken).ConfigureAwait(false);
        await Say(output, $"Dropped {name}.", cancellationToken).ConfigureAwait(false);
        return 0;
    }

    private static Task Say(TextWriter writer, string text, CancellationToken cancellationToken) =>
        writer.WriteLineAsync(text.AsMemory(), cancellationToken);

    /// <summary>The options a backup command takes: <c>--label L</c>, <c>--at T</c>, <c>--dry-run</c>, and one name.</summary>
    internal sealed record Options(string? Label, DateTimeOffset? At, bool DryRun, string? Name, string? Error)
    {
        public static Options Parse(IReadOnlyList<string> args)
        {
            string? label = null, name = null;
            DateTimeOffset? at = null;
            var dryRun = false;
            var rest = new Queue<string>(args);
            while (rest.TryDequeue(out var arg))
            {
                switch (arg)
                {
                    case "--label" when rest.TryDequeue(out var value):
                        label = value;
                        break;
                    case "--at" when rest.TryDequeue(out var value):
                        if (!DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var moment))
                        {
                            return new Options(null, null, false, null, $"--at '{value}' is not a moment: 2026-12-03T09:15:00Z (UTC unless it says otherwise).");
                        }

                        at = moment;
                        break;
                    case "--dry-run":
                        dryRun = true;
                        break;
                    case var other when !other.StartsWith('-') && name is null:
                        name = other;
                        break;
                    default:
                        return new Options(null, null, false, null, $"Unexpected '{arg}'.");
                }
            }

            return new Options(label, at, dryRun, name, null);
        }
    }
}
