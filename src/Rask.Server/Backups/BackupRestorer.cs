namespace Rask.Backups;

/// <summary>
/// Everything that reads backups back, the same way for every provider: the listing, a restore (to a moment, through the
/// log chain), a verification, and the throwaway copies a deploy rehearses its migrations on. A restore never writes over
/// the app's database: it restores beside it, checks what it restored, and only then swaps it in — keeping the database it
/// replaces, under its own name, until someone drops it.
/// </summary>
internal sealed class BackupRestorer(IDatabaseBackups backups, BackupRunner runner, TimeProvider clock)
{
    /// <summary>Every backup of the app's database at the destination, oldest first.</summary>
    public async Task<IReadOnlyList<BackupName>> List(CancellationToken cancellationToken)
    {
        var destination = Destination();
        var paths = await destination.List(backups.Database + "/", cancellationToken).ConfigureAwait(false);
        return [.. paths.Select(BackupName.Parse).OfType<BackupName>()
            .Where(name => string.Equals(name.Database, backups.Database, StringComparison.Ordinal))
            .OrderBy(static name => name.Taken)];
    }

    /// <summary>The restore to <paramref name="at"/> (the newest backup when null), planned and not run; null with why.</summary>
    public async Task<(RestorePlan? Plan, string? Why)> Plan(DateTimeOffset? at, CancellationToken cancellationToken)
    {
        var available = await List(cancellationToken).ConfigureAwait(false);
        var plan = RestorePlan.For(available, backups.Database, at, out var why);
        return (plan, why);
    }

    /// <summary>
    /// Restores <paramref name="plan"/> beside the app's database, checks it, and swaps it in, keeping the replaced one;
    /// answers its name. Refuses — the app's database untouched, the restored one dropped — when the check finds it broken.
    /// </summary>
    public async Task<(BackupCheck Check, string? KeptAs)> Restore(RestorePlan plan, Action<string> say, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(say);
        using var held = await BackupState.Lock(runner.Staging, backups.Database, clock, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        var restored = CopyNames.For(backups.Database, "restore", now);
        var check = await RestoreAndCheck(plan, restored, say, cancellationToken).ConfigureAwait(false);
        if (!check.Whole)
        {
            await backups.Drop(restored, cancellationToken).ConfigureAwait(false);
            return (check, null);
        }

        var keptAs = CopyNames.For(backups.Database, "before", now);
        say($"Swapping it in; the database it replaces is kept as {keptAs}.");
        await backups.Swap(restored, keptAs, cancellationToken).ConfigureAwait(false);

        // The restored database's log chain is not the one the schedule kept: the next run takes a whole backup.
        var state = BackupState.Read(runner.Staging, backups.Database);
        state.Full = null;
        state.Write(runner.Staging, backups.Database);
        return (check, keptAs);
    }

    /// <summary>
    /// Restores the newest backup into a throwaway database, checks it — every table's rows, every foreign key, every page
    /// — and drops it: proof the backups restore, without touching the app's database.
    /// </summary>
    public async Task<BackupCheck> Verify(Action<string> say, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(say);
        var (plan, why) = await Plan(at: null, cancellationToken).ConfigureAwait(false);
        if (plan is null)
        {
            return new BackupCheck([], [why!]);
        }

        var verify = CopyNames.For(backups.Database, "verify", clock.GetUtcNow());
        try
        {
            var check = await RestoreAndCheck(plan, verify, say, cancellationToken).ConfigureAwait(false);
            var state = BackupState.Read(runner.Staging, backups.Database);
            state.Verified = clock.GetUtcNow();
            state.Write(runner.Staging, backups.Database);
            return check;
        }
        finally
        {
            await backups.Drop(verify, CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>A copy of the app's database as it is now, on the same server, for a deploy to rehearse its migrations on; its name.</summary>
    public async Task<string> Copy(CancellationToken cancellationToken)
    {
        var copy = CopyNames.For(backups.Database, "rehearsal", clock.GetUtcNow());
        await backups.Copy(copy, cancellationToken).ConfigureAwait(false);
        return copy;
    }

    /// <summary>Drops a copy this app made (<see cref="CopyNames"/>); anything else is refused.</summary>
    public Task Drop(string copy, CancellationToken cancellationToken) => backups.Drop(copy, cancellationToken);

    private async Task<BackupCheck> RestoreAndCheck(RestorePlan plan, string target, Action<string> say, CancellationToken cancellationToken)
    {
        var destination = Destination();
        var files = new List<string>();
        try
        {
            foreach (var backup in plan.All)
            {
                say($"Downloading {backup.File}…");
                files.Add(await runner.Staging.Receive(
                    backup, into => destination.Download(backup.Path, into, cancellationToken), cancellationToken).ConfigureAwait(false));
            }

            say($"Restoring {plan.Base.File}{(plan.Logs.Count == 0 ? "" : $" and {plan.Logs.Count} log backup(s)")} as {target}, to {BackupName.Say(plan.Reaches)}…");
            await backups.Restore(files, target, plan.StopAt, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await backups.Drop(target, CancellationToken.None).ConfigureAwait(false);
            throw;
        }
        finally
        {
            foreach (var file in files)
            {
                runner.Staging.Delete(file);
            }
        }

        say($"Checking {target}: every table's rows, every foreign key, every page…");
        return await backups.Check(target, cancellationToken).ConfigureAwait(false);
    }

    private IBackupDestination Destination() => runner.Destination ?? throw new InvalidOperationException(
        "No backup destination: set Rask:Backups:Destination to restore, list or verify backups.");
}
