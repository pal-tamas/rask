using Rask.Values;

namespace Rask.Data;

/// <summary>
///     The row can be archived: kept, read-only, and out of the way. It gets an <c>ArchivedAt</c> column; an aggregate gets
///     the generated <c>X.Archive(id, version)</c> / <c>X.Restore(id, version)</c>, which only an administrator runs, and a
///     child is archived by its aggregate: <c>part.Archive()</c>, <c>part.Restore()</c>.
/// </summary>
/// <remarks>
///     <para>
///         An archived row is left out of every list (<c>X.Where(…)</c>, <c>X.All</c>, totals) and of every picker, so
///         nothing new can pick it; <c>X.Where(…).Archived()</c> lists the archived rows alone and
///         <c>X.Where(…).WithArchived()</c> both. A row that already points at it still reads it, name and all, and a
///         picker still names the row a form holds.
///     </para>
///     <para>
///         Every write to an archived aggregate is refused with <see cref="Archived" /> — an operation, an update, a
///         delete — but <c>X.Restore</c>, which brings it back as it was. A child stays its aggregate's to change; its
///         collection still holds it, and <c>tank.VirtualTanks.InUse</c> / <c>.Archived</c> tell the two apart.
///     </para>
///     <para>
///         On the app's tenant aggregate (the one that says <see cref="ITenant" />) archiving closes the whole tenant:
///         its users cannot sign in, and every write in it is refused, whichever way it comes.
///     </para>
/// </remarks>
public interface IArchivable
{
    /// <summary>When the row was archived, or <see langword="null" /> while it is in use.</summary>
    Timestamp? ArchivedAt { get; }
}
