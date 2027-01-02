namespace Rask.Backups;

/// <summary>
/// The backups a restore replays, in order: one whole backup (full or copy) as the base, then every log backup after it up
/// to the moment asked for. Planned from names alone (<see cref="BackupName"/>), so it is decided — and said — before a
/// byte is downloaded.
/// </summary>
/// <param name="Base">The whole backup the restore starts from.</param>
/// <param name="Logs">The log backups replayed onto it, oldest first.</param>
/// <param name="StopAt">The moment the last log is replayed to, or null to replay it whole.</param>
internal sealed record RestorePlan(BackupName Base, IReadOnlyList<BackupName> Logs, DateTimeOffset? StopAt)
{
    /// <summary>Every backup of the plan, in the order they are restored.</summary>
    public IEnumerable<BackupName> All => Logs.Prepend(Base);

    /// <summary>
    /// The newest moment the plan reaches: <see cref="StopAt"/> when the logs cover it, else when the last backup was taken.
    /// </summary>
    public DateTimeOffset Reaches => StopAt is { } at && Covers(at) ? at : All.Last().Taken;

    private bool Covers(DateTimeOffset at) => All.Last().Taken >= at;

    /// <summary>
    /// The plan restoring <paramref name="database"/> to <paramref name="at"/> — or to its newest backup when null — from
    /// <paramref name="available"/>; null, with <paramref name="why"/>, when no whole backup is old enough to start from.
    /// </summary>
    /// <remarks>
    /// The base is the newest whole backup taken at or before the moment; the logs are every one taken after the base, up
    /// to and including the first taken at or after the moment (the one that holds it). A log backup holds what happened
    /// since the one before it, so the chain is replayed whole up to there — a gap is SQL Server's to refuse (it checks
    /// the log sequence numbers), not the planner's to guess at.
    /// </remarks>
    public static RestorePlan? For(IEnumerable<BackupName> available, string database, DateTimeOffset? at, out string? why)
    {
        ArgumentNullException.ThrowIfNull(available);
        var mine = available.Where(b => string.Equals(b.Database, database, StringComparison.Ordinal)).OrderBy(static b => b.Taken).ToList();
        var bases = mine.Where(static b => b.Kind is BackupKind.Full or BackupKind.Copy && (b.Extension is "bak" or "dump"));
        var start = (at is { } moment ? bases.Where(b => b.Taken <= moment) : bases).LastOrDefault();
        if (start is null)
        {
            why = (mine.Count, at) switch
            {
                (0, _) => $"There is no backup of {database} at the destination.",
                (_, { } asked) => $"There is no whole backup of {database} taken at or before {BackupName.Say(asked)} — the oldest backup is from {BackupName.Say(mine[0].Taken)}.",
                _ => $"There are only log backups of {database} at the destination, and a restore starts from a whole one.",
            };
            return null;
        }

        var logs = new List<BackupName>();
        foreach (var log in mine.Where(b => b.Kind == BackupKind.Log && b.Taken > start.Taken))
        {
            logs.Add(log);
            if (at is { } until && log.Taken >= until)
            {
                break;
            }
        }

        why = null;
        return new RestorePlan(start, logs, at);
    }
}
