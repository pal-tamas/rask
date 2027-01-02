using Rask.Values;

namespace Rask.Wire;

/// <summary>
///     An aggregate as a page shows it to its reader, for a delete its event calls: the version it is shown at, and whether
///     anything shown of it has changed since — which a version alone cannot say, as every save moves it.
/// </summary>
internal interface IShownAggregate
{
    /// <summary>The version the delete is checked at first: the oldest the reader has before them.</summary>
    RowVersion Version { get; }

    /// <summary>Whether everything the page shows of the aggregate is as it is in <paramref name="stored" />: read again, and compared.</summary>
    /// <param name="stored">The aggregate as it is stored now.</param>
    /// <param name="version">The version it is stored at.</param>
    /// <returns>False when the reader has something else before them, or when that cannot be told.</returns>
    Task<bool> StillShows(object stored, RowVersion version);

    /// <summary>
    ///     The reader is told that it changed: the page reads it again, and the next press is checked against
    ///     <paramref name="stored" />.
    /// </summary>
    /// <param name="stored">The aggregate as it is stored now.</param>
    /// <param name="version">The version it is stored at.</param>
    void Told(object stored, RowVersion version);
}
