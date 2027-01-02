using Rask.Values;

namespace Rask.Wire;

/// <summary>
///     What a page knows of the aggregates it showed: the version of each that it showed or loaded, which an entry called
///     from one of its events checks when the call gave none.
/// </summary>
/// <remarks>
///     Machinery between the hosts and Rask.Data (<see cref="PageVersions" />): the page lives in Rask.Core, the writes in
///     Rask.Data, and neither knows the other's types. Keys are the aggregates' ids as the writes hold them, boxed.
/// </remarks>
internal interface IPageVersions
{
    /// <summary>
    ///     The version of the <paramref name="aggregate" /> keyed <paramref name="key" /> the page showed, for an entry its
    ///     event called with no version; null when none is open (a hook, a job) or the page never showed that id.
    /// </summary>
    /// <param name="aggregate">The aggregate's type.</param>
    /// <param name="face">Its generated read face, whose rows a query shows in its place; null when it has none.</param>
    /// <param name="key">Its id.</param>
    /// <returns>The version shown, or null for an unchecked write.</returns>
    RowVersion? Shown(Type aggregate, Type? face, object key);

    /// <summary>
    ///     What the page shows of the <paramref name="aggregate" /> keyed <paramref name="key" />, for a delete its event
    ///     called with no version; null when none is open or the page never showed that id.
    /// </summary>
    /// <param name="aggregate">The aggregate's type.</param>
    /// <param name="face">Its generated read face, or null.</param>
    /// <param name="key">Its id.</param>
    /// <param name="held">The version of the aggregate the delete was handed, or null when it was given an id.</param>
    /// <returns>What is shown, or null for an unchecked delete.</returns>
    IShownAggregate? ShownToDelete(Type aggregate, Type? face, object key, RowVersion? held);

    /// <summary>The page's code loaded the aggregate by hand — <c>Find</c>, <c>Load</c>, <c>UpdateRequest.Of</c> — at <paramref name="version" />.</summary>
    /// <param name="aggregate">The aggregate's type.</param>
    /// <param name="key">Its id.</param>
    /// <param name="version">The version it was read at.</param>
    /// <param name="read">The aggregate itself, whose values are kept as they were read; null keeps the version alone.</param>
    void Loaded(Type aggregate, object key, RowVersion version, object? read = null);

    /// <summary>The page's own write committed the aggregate at <paramref name="version" />: the page never refuses itself over it.</summary>
    /// <param name="aggregate">The aggregate's type.</param>
    /// <param name="key">Its id.</param>
    /// <param name="version">The version it was saved at.</param>
    void Saved(Type aggregate, object key, RowVersion version);

    /// <summary>
    ///     An entry checked against what the page showed was refused as stale: the page reads the aggregate again, and its
    ///     next try is checked against <paramref name="current" />.
    /// </summary>
    /// <param name="aggregate">The aggregate's type.</param>
    /// <param name="key">Its id.</param>
    /// <param name="current">The version stored now; null when the row is gone.</param>
    void Refused(Type aggregate, object key, RowVersion? current);
}
