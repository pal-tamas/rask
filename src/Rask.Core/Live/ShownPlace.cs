using Rask.Core.Forms;
using Rask.Values;

namespace Rask.Core.Live;

/// <summary>One place a page shows an aggregate at: a form, a row, a load made by hand.</summary>
/// <param name="Version">The version it shows.</param>
/// <param name="Stands">Whether it would show the same of the aggregate as stored now, at that version.</param>
internal sealed record ShownPlace(RowVersion Version, Func<object, RowVersion, Task<bool>> Stands)
{
    /// <summary>Moves the place on to what <see cref="Stands" /> read, once the reader has been told; null for one that is read again.</summary>
    internal Action? MovesOn { get; init; }

    /// <summary>A place whose values were kept as they were read; with none kept, any later version counts as a change.</summary>
    internal static ShownPlace Of(RowVersion version, StoredFields? read) =>
        new(version, (stored, _) => Task.FromResult(read is not null && StoredFields.OfRow(stored, whole: true).ShowsAs(read)));
}
