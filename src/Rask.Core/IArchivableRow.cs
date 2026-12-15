namespace Rask;

/// <summary>
///     A read face row of an archivable aggregate — one that declares <c>Timestamp? ArchivedAt</c> and opens
///     <c>Archive()</c> / <c>Restore()</c> — implemented by the generated read face — which a list
///     row's ⋯ menu archives and restores: <c>Ui.RowActions.Key(vehicle.Id).Row(vehicle)</c>.
/// </summary>
public interface IArchivableRow
{
    /// <summary>
    ///     Whether the signed-in user may archive and restore it: the roles of the aggregate's <c>Archive</c> — its
    ///     <c>Update</c>'s on a tenant's own aggregate, an administrator's on a shared one or the tenant.
    /// </summary>
    bool MayArchive { get; }

    /// <summary>Whether the row is archived.</summary>
    bool IsArchived { get; }

    /// <summary>Archives the row through the aggregate's generated <c>Archive(id, version)</c>.</summary>
    /// <returns>A task that completes once the archive has committed.</returns>
    Task Archive();

    /// <summary>Restores the row through the aggregate's generated <c>Restore(id, version)</c>.</summary>
    /// <returns>A task that completes once the restore has committed.</returns>
    Task Restore();
}
