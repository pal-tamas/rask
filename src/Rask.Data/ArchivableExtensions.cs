using Rask.Values;

namespace Rask.Data;

/// <summary>
///     A child's archive, run by its aggregate — <c>part.Archive()</c> inside <c>Tank.Share(…)</c> — and the rows of a
///     collection in use or archived: <c>tank.VirtualTanks.InUse</c>, <c>tank.VirtualTanks.Archived</c>.
/// </summary>
public static class ArchivableExtensions
{
    extension(IArchivable row)
    {
        /// <summary>Whether the row is archived.</summary>
        public bool IsArchived => row.ArchivedAt is not null;

        /// <summary>
        ///     Archives a child the aggregate holds, as of <see cref="Clock.Now" />; the aggregate's <c>Save()</c> writes it.
        ///     Archiving one already archived changes nothing.
        /// </summary>
        /// <exception cref="InvalidOperationException">The row is an aggregate, which an administrator archives: <c>X.Archive(id, version)</c>.</exception>
        public void Archive()
        {
            if (Child(row).ArchivedAt is null)
            {
                Child(row).ArchivedAt = Timestamp.Now;
            }
        }

        /// <summary>Brings an archived child back into use; the aggregate's <c>Save()</c> writes it.</summary>
        /// <exception cref="InvalidOperationException">The row is an aggregate, which an administrator restores: <c>X.Restore(id, version)</c>.</exception>
        public void Restore() => Child(row).ArchivedAt = null;
    }

    extension<T>(IEnumerable<T> rows)
        where T : IArchivable
    {
        /// <summary>The rows in use: every one that is not archived.</summary>
        public IEnumerable<T> InUse => rows.Where(static r => r.ArchivedAt is null);

        /// <summary>The archived rows.</summary>
        public IEnumerable<T> Archived => rows.Where(static r => r.ArchivedAt is not null);
    }

    // The base every child derives from, which holds the column; an aggregate is archived by its generated entry.
    private static IArchivedStamp Child(IArchivable row) =>
        row switch
        {
            IAggregate => throw new InvalidOperationException(
                $"{row.GetType().Name} is an aggregate: an administrator archives it with {row.GetType().Name}.Archive(id, version) " +
                $"and brings it back with {row.GetType().Name}.Restore(id, version)."),
            IArchivedStamp stamp => stamp,
            _ => throw new InvalidOperationException(
                $"{row.GetType().Name} says IArchivable but derives no Entity<TId>, so it has no ArchivedAt to set."),
        };
}
