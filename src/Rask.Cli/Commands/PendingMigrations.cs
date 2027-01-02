namespace Rask.Cli.Commands;

/// <summary>
/// What the new image's <c>rask db pending</c> answered: every migration the database has not had, in the order they
/// apply, and which of them are exclusive — ones no older version of the app may run beside (a rewrite of what the rows
/// hold), each a line ending in <see cref="ExclusiveMark"/>.
/// </summary>
internal sealed record PendingMigrations(IReadOnlyList<string> All, IReadOnlyList<string> Exclusive)
{
    /// <summary>What ends the line of an exclusive migration in <c>rask db pending</c>'s answer (Rask.Server's AppCommand).</summary>
    internal const string ExclusiveMark = " exclusive";

    /// <summary>Nothing pending — and nothing asked: a first deploy, or a rollback.</summary>
    public static PendingMigrations None { get; } = new([], []);

    /// <summary>Whether there is anything to migrate.</summary>
    public bool Any => All.Count > 0;

    /// <summary>Whether a migration must run with the running version stopped.</summary>
    public bool HasExclusive => Exclusive.Count > 0;

    /// <summary>Whether every one of <paramref name="ids"/> is still pending — none of them committed.</summary>
    public bool StillPending(IReadOnlyList<string> ids) => ids.All(id => All.Contains(id, StringComparer.Ordinal));

    /// <summary>The answer, one migration a line; blank lines are skipped.</summary>
    public static PendingMigrations Parse(string answer)
    {
        var lines = answer.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var exclusive = lines.Where(static line => line.EndsWith(ExclusiveMark, StringComparison.Ordinal))
            .Select(static line => line[..^ExclusiveMark.Length])
            .ToArray();
        var all = lines.Select(static line => line.EndsWith(ExclusiveMark, StringComparison.Ordinal) ? line[..^ExclusiveMark.Length] : line)
            .ToArray();
        return new PendingMigrations(all, exclusive);
    }
}
