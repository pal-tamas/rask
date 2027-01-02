using System.Data.Common;
using System.Text.RegularExpressions;
using static Rask.Cli.Commands.DockerCommands;

namespace Rask.Cli.Commands;

/// <summary>
/// What a deploy does before it migrates an app on a database server, while the running version still serves: a backup
/// to come back to (<c>rask db backup --label pre-deploy</c>, COPY_ONLY, sent off the box), then the new image's
/// migrations REHEARSED on a fresh copy of the database (<c>rask db copy</c>, on the same server) — production is migrated
/// only once they passed there, and the copy is dropped either way. Both run inside the running app (<see cref="AppExec"/>),
/// with its own connection string and backup settings, so they need nothing the deploy does not already have.
/// </summary>
/// <remarks>
/// An app on SQLite, or one whose Rask predates these commands, answers that it has none: the deploy says so and goes on
/// as before. An app on PostgreSQL answers only where its database is: the box takes its backups, so the same two steps
/// run there (<see cref="PostgresBox"/>: a checked dump labelled <c>pre-deploy</c>, sent off the box, then a fresh copy by
/// <c>pg_dump | pg_restore</c> beside the database). A backup or a rehearsal that FAILS stops the deploy with nothing of
/// the running version touched.
/// </remarks>
internal sealed partial class DeployCommand
{
    private const string ConnectionStringKey = "Rask__ConnectionStrings__App";

    // The label of the backup a deploy takes before it migrates.
    private const string PreDeploy = "pre-deploy";

    // What a connection string names its database by: SQL Server's two spellings, PostgreSQL's one.
    private static readonly string[] DatabaseKeys = ["Database", "Initial Catalog"];

    /// <summary>True to go on with the migration; false, said, when the backup or the rehearsal failed.</summary>
    private async Task<bool> ProtectMigrationsAsync(
        string host, string slug, string? domain, IReadOnlyList<string> env, string tag, PendingMigrations pending, CancellationToken cancellationToken)
    {
        var exec = new AppExec(_process, _fileSystem, _workingDirectory);
        if (await exec.FindAsync(host, slug, cancellationToken).ConfigureAwait(false) is not { } running)
        {
            return true; // nothing serves yet: there is nothing to back up or copy
        }

        var backup = await exec.CaptureAsync(host, running, ["db", "backup", "--label", PreDeploy], [], cancellationToken).ConfigureAwait(false);
        if (backup.ExitCode == AppExec.OnTheBox && BoxDatabase.TryParse(backup.StandardOutput, out var where) && where.OnTheBox)
        {
            return await ProtectOnTheBoxAsync(new PostgresBox(Console, _process, _fileSystem, host, where, static _ => null), host, slug, domain, env, tag, pending, cancellationToken)
                .ConfigureAwait(false);
        }

        if (backup.ExitCode == AppExec.NotHere || AppExec.Predates(backup))
        {
            if (AppExec.Predates(backup))
            {
                Console.WriteErrorLine($"  ! The running {slug}'s Rask has no `rask db backup`: migrating without a backup taken first, or a rehearsal.", ConsoleStyle.Warning);
            }

            return true;
        }

        if (backup.ExitCode != 0)
        {
            Console.WriteErrorLine($"Could not back {slug} up before migrating — nothing was changed: {LastLine(backup)}", ConsoleStyle.Error);
            return false;
        }

        Console.WriteLine($"  {LastLine(backup)}", ConsoleStyle.Dim);
        var copies = new Copies(
            token => exec.CaptureAsync(host, running, ["db", "copy"], [], token),
            (copy, token) => exec.CaptureAsync(host, running, ["db", "drop-copy", copy], [], token));
        return await RehearseAsync(copies, host, slug, domain, env, tag, pending, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// <see cref="ProtectMigrationsAsync"/> for an app on PostgreSQL: the box's checked dump, then the rehearsal on the box's
    /// fresh copy. Its output streams into the deploy's; a box not set up for backups fails it, as a backup that fails does.
    /// </summary>
    private async Task<bool> ProtectOnTheBoxAsync(
        PostgresBox box, string host, string slug, string? domain, IReadOnlyList<string> env, string tag, PendingMigrations pending, CancellationToken cancellationToken)
    {
        if (await box.BackUpAsync(PreDeploy, cancellationToken).ConfigureAwait(false) != 0)
        {
            Console.WriteErrorLine(
                $"Could not back {slug} up before migrating — nothing was changed (the box said why above; a box not set up yet: rask db backup --remote --setup).",
                ConsoleStyle.Error);
            return false;
        }

        var copies = new Copies(box.CopyAsync, box.DropCopyAsync);
        return await RehearseAsync(copies, host, slug, domain, env, tag, pending, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The new image's migrations run against a fresh copy of the database; true when they passed there.</summary>
    private async Task<bool> RehearseAsync(
        Copies copies, string host, string slug, string? domain, IReadOnlyList<string> env, string tag, PendingMigrations pending, CancellationToken cancellationToken)
    {
        if (!env.Any(static entry => entry.StartsWith(ConnectionStringKey + "=", StringComparison.Ordinal)))
        {
            Console.WriteErrorLine($"  ! Not rehearsing the migrations on a copy: the deploy is not given {ConnectionStringKey} (--env), so it cannot point the new image at one.", ConsoleStyle.Warning);
            return true;
        }

        await Console.Out.WriteLineAsync($"Rehearsing {string.Join(", ", pending.All)} on a fresh copy of {slug}'s database…".AsMemory(), cancellationToken).ConfigureAwait(false);
        var copied = await copies.Copy(cancellationToken).ConfigureAwait(false);
        var copy = copied.ExitCode == 0 ? LastLine(copied) : null;
        if (copy is null || !CopyName().IsMatch(copy))
        {
            Console.WriteErrorLine($"Could not copy {slug}'s database to rehearse its migrations on — nothing was changed: {LastLine(copied)}", ConsoleStyle.Error);
            return false;
        }

        try
        {
            if (PointedAt(env, copy) is not { } rehearsal)
            {
                Console.WriteErrorLine($"{ConnectionStringKey} names no database that {copy} is a copy of — not rehearsing on a guess; nothing was changed.", ConsoleStyle.Error);
                return false;
            }

            if (!await RunMigrationAsync(host, slug, domain, rehearsal, tag, pending, RehearsalContainer(slug), cancellationToken).ConfigureAwait(false))
            {
                Console.WriteErrorLine($"The migrations failed on a copy of the database ({copy}) — the running {slug} and its database are untouched. Fix them and deploy again.", ConsoleStyle.Error);
                return false;
            }

            Console.WriteLine($"  Rehearsed on {copy}: the migrations apply. Migrating {slug} itself.", ConsoleStyle.Dim);
            return true;
        }
        finally
        {
            var dropped = await copies.Drop(copy, CancellationToken.None).ConfigureAwait(false);
            if (dropped.ExitCode != 0)
            {
                Console.WriteErrorLine($"  ! Could not drop the rehearsal copy {copy}: {LastLine(dropped)}", ConsoleStyle.Warning);
            }
        }
    }

    /// <summary>
    /// <paramref name="env"/> with the app's connection string pointed at <paramref name="copy"/> — or null unless the copy
    /// is named after the database the connection string names, so a rehearsal can never be pointed at another.
    /// </summary>
    internal static IReadOnlyList<string>? PointedAt(IReadOnlyList<string> env, string copy)
    {
        var pointed = new List<string>(env.Count);
        var found = false;
        foreach (var entry in env)
        {
            if (!entry.StartsWith(ConnectionStringKey + "=", StringComparison.Ordinal))
            {
                pointed.Add(entry);
                continue;
            }

            var builder = new DbConnectionStringBuilder { ConnectionString = entry[(ConnectionStringKey.Length + 1)..] };
            var key = DatabaseKeys.FirstOrDefault(builder.ContainsKey);
            if (key is null || builder[key] is not string database || !copy.StartsWith(database + "_rehearsal_", StringComparison.Ordinal))
            {
                return null;
            }

            pointed.Add($"{ConnectionStringKey}={Renamed(entry[(ConnectionStringKey.Length + 1)..], key, copy)}");
            found = true;
        }

        return found ? pointed : null;
    }

    // The connection string as it was written — its other keys, their spelling and order — with only the database's value
    // replaced: a builder would rewrite every key in lower case.
    private static string Renamed(string connectionString, string key, string database) =>
        string.Join(';', connectionString.Split(';').Select(part =>
            part.Split('=', 2) is [var name, _] && string.Equals(name.Trim(), key, StringComparison.OrdinalIgnoreCase)
                ? $"{name}={database}"
                : part));

    private static string LastLine(ProcessResult result)
    {
        var text = string.IsNullOrWhiteSpace(result.StandardOutput) || result.ExitCode != 0 ? result.StandardError : result.StandardOutput;
        return text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? $"exit {result.ExitCode}";
    }

    /// <summary>Who makes and drops the rehearsal's copy: the running app (SQL Server) or the box (PostgreSQL).</summary>
    private sealed record Copies(Func<CancellationToken, Task<ProcessResult>> Copy, Func<string, CancellationToken, Task<ProcessResult>> Drop);

    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]*_rehearsal_[0-9]{14}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CopyName();
}
