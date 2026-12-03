using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Rask.Background;
using Rask.Backups;

namespace Rask;

/// <summary>
///     The commands a <see cref="RaskApp" /> runs instead of its server when started as <c>dotnet App.dll rask …</c> —
///     against its own database, with its own model and rules, so they need nothing but the published app:
///     <c>rask db migrate</c>, <c>rask jobs busy</c>, and the backup commands (<see cref="BackupCommands" />).
/// </summary>
/// <remarks>
///     <para>
///         The host is built and never started: no port is bound, no worker runs, so a command can run beside the app
///         serving the same database — or as a one-off container that migrates before a release starts. The exit code is
///         the answer — 0 done, 1 the command failed (the reason on standard error, nothing half-applied: each migration
///         is its own transaction), 2 the command line was wrong, 3 <c>rask jobs busy</c> found work running, 4 a backup
///         command on an app whose database has no server backups (SQLite's are the CLI's file copy).
///     </para>
/// </remarks>
internal static class AppCommand
{
    private const int Done = 0;
    private const int Failed = 1;
    private const int Usage = 2;

    /// <summary>What <c>rask jobs busy</c> exits with while uninterruptible work runs: never a failure's 1 or a usage's 2.</summary>
    internal const int Busy = 3;

    private const string Help =
        "Usage: dotnet <App>.dll rask <command>\n"
        + "  rask db migrate   Apply pending migrations, then their data steps.\n"
        + "  rask db pending   List the migrations the database has not had, one a line; an exclusive one —\n"
        + "                    which no older version of the app may run beside — ends in ' exclusive'.\n"
        + "  rask jobs busy    List the uninterruptible jobs running now, one a line; exits 3 while any runs, 0 when none.\n"
        + BackupCommands.Help;

    /// <summary>What ends the line of a pending migration no older version of the app may run beside.</summary>
    internal const string ExclusiveMark = " exclusive";

    /// <summary>Whether <paramref name="args" /> name a command rather than start the server.</summary>
    internal static bool Names(IReadOnlyList<string> args) =>
        args.Count > 0 && string.Equals(args[0], "rask", StringComparison.Ordinal);

    /// <summary>Runs the command <paramref name="args" /> name, through the built app's services.</summary>
    /// <param name="services">The built app's services; the host is not started.</param>
    /// <param name="args">The process arguments, <c>rask</c> first.</param>
    /// <param name="output">Where a command's answer is written.</param>
    /// <param name="error">Where a wrong command line, or a failure, is said.</param>
    /// <param name="cancellationToken">Cancels the command.</param>
    /// <returns>The exit code.</returns>
    internal static async Task<int> RunAsync(
        IServiceProvider services, IReadOnlyList<string> args, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        var command = args.Skip(1).ToList();
        if (BackupCommands.Names(command))
        {
            return await BackupCommands.RunAsync(services, command, output, error, cancellationToken).ConfigureAwait(false);
        }

        switch (command)
        {
            case ["db", "migrate" or "update"]:
                return await MigrateAsync(services, error, cancellationToken).ConfigureAwait(false);
            case ["db", "pending"]:
                return await PendingAsync(services, output, error, cancellationToken).ConfigureAwait(false);
            case ["jobs", "busy"]:
                return await BusyAsync(services, output, error, cancellationToken).ConfigureAwait(false);
            default:
                var said = command.Count == 0 ? "No command given." : $"Unknown command 'rask {string.Join(' ', command)}'.";
                await Say(error, said + "\n" + Help, cancellationToken).ConfigureAwait(false);
                return Usage;
        }
    }

    private static async Task<int> MigrateAsync(IServiceProvider services, TextWriter error, CancellationToken cancellationToken)
    {
        if (services.GetService<IAppMigration>() is not { } migration)
        {
            await Say(error, "rask db migrate needs the app's database: this app has the Data battery off.", cancellationToken).ConfigureAwait(false);
            return Usage;
        }

        try
        {
            await migration.MigrateAsync(cancellationToken).ConfigureAwait(false);
            return Done;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            await Say(error, "rask db migrate failed: " + e.Message, cancellationToken).ConfigureAwait(false);
            return Failed;
        }
    }

    // One line a migration, in the order they apply: what `rask deploy` reads off a new image before it starts it. An app
    // that applies no migrations of its own — no database (c.Data.Off()), or a hand-wired host whose schema is owned
    // elsewhere (no OwnsSchema) — has nothing pending for a deploy to order around. A database it cannot read is a
    // failure (1), never an empty answer: the deploy stops on it rather than guess.
    private static async Task<int> PendingAsync(
        IServiceProvider services, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        if (services.GetService<IAppMigration>() is not { } migration)
        {
            return Done;
        }

        IReadOnlyList<PendingMigration> pending;
        try
        {
            pending = await migration.PendingAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            await Say(error, "rask db pending could not read the database: " + e.Message, cancellationToken).ConfigureAwait(false);
            return Failed;
        }

        foreach (var each in pending)
        {
            await Say(output, each.Exclusive ? each.Id + ExclusiveMark : each.Id, cancellationToken).ConfigureAwait(false);
        }

        return Done;
    }

    // One line a running uninterruptible job: what `rask deploy` reads off the running version before it stops it. An app
    // without a database (c.Data.Off()) runs no job, so it is never busy.
    private static async Task<int> BusyAsync(
        IServiceProvider services, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        if (services.GetService<IUninterruptibleWork>() is not { } work)
        {
            return Done;
        }

        IReadOnlyList<UninterruptibleRun> running;
        try
        {
            running = await work.Running(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            await Say(error, "rask jobs busy could not read the jobs: " + e.Message, cancellationToken).ConfigureAwait(false);
            return Failed;
        }

        foreach (var run in running)
        {
            await Say(output, Line(run), cancellationToken).ConfigureAwait(false);
        }

        return running.Count == 0 ? Done : Busy;
    }

    /// <summary>A running job as <c>rask jobs busy</c> says it: <c>AtPump 0193… in lane pump-7, started 2026-11-28T09:14:03Z</c>.</summary>
    internal static string Line(UninterruptibleRun run)
    {
        var line = $"{run.Type} {run.Id}";
        if (run.Lane is { } lane)
        {
            line += $" in lane {lane}";
        }

        return run.StartedAt is { } started
            ? line + ", started " + started.Utc.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
            : line;
    }

    private static Task Say(TextWriter writer, string text, CancellationToken cancellationToken) =>
        writer.WriteLineAsync(text.AsMemory(), cancellationToken);
}
