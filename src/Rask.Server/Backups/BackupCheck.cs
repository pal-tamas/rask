namespace Rask.Backups;

/// <summary>What checking a restored database found: every table's exact row count, and what is broken.</summary>
/// <param name="Rows">Each table (<c>schema.table</c>) and its row count, by name.</param>
/// <param name="Problems">A foreign key a row breaks, a page that fails its check — each a sentence; none when it is whole.</param>
internal sealed record BackupCheck(IReadOnlyList<(string Table, long Rows)> Rows, IReadOnlyList<string> Problems)
{
    /// <summary>Whether nothing is broken.</summary>
    public bool Whole => Problems.Count == 0;

    /// <summary>The report, a line a fact: the totals, then each problem.</summary>
    public IEnumerable<string> Lines()
    {
        yield return $"{Rows.Count} tables, {Rows.Sum(static r => r.Rows)} rows.";
        foreach (var problem in Problems)
        {
            yield return "  ! " + problem;
        }
    }
}
