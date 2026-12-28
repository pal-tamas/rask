using Rask.Core.Forms;
using Rask.Values;
using Rask.Wire;

namespace Rask.Core.Live;

/// <summary>The places one page shows an aggregate at, for a delete pressed on it (<see cref="ShownVersions.ToDelete" />).</summary>
internal sealed class ShownToDelete(
    ShownVersions page, Component on, Type aggregate, object key, RowVersion shownAt, IReadOnlyList<ShownPlace> places) : IShownAggregate
{
    /// <inheritdoc />
    public RowVersion Version => shownAt;

    /// <inheritdoc />
    public async Task<bool> StillShows(object stored, RowVersion version)
    {
        var still = true;
        foreach (var place in places.Where(place => place.Version < version))
        {
            still &= await place.Stands(stored, version).ConfigureAwait(false);
        }

        return still;
    }

    /// <inheritdoc />
    public void Told(object stored, RowVersion version)
    {
        SpawnedWork.OnceOver(_ =>
        {
            foreach (var place in places)
            {
                place.MovesOn?.Invoke();
            }
        });

        page.Refused(on, aggregate, key, version, StoredFields.OfRow(stored, whole: true));
    }
}
