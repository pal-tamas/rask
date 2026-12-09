namespace Rask.Data;

/// <summary>Which rows of an <see cref="IArchivable" /> aggregate a read hands back.</summary>
internal enum ArchivedRows
{
    /// <summary>The rows in use: what every read is, unless it says otherwise.</summary>
    Hidden,

    /// <summary>The archived rows alone: <c>X.Where(…).Archived()</c>, the list's "Archiváltak".</summary>
    Only,

    /// <summary>Both: <c>X.Where(…).WithArchived()</c>, and a picker's held rows.</summary>
    Shown,
}
