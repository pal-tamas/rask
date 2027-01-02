using Rask.Core.Forms;
using Rask.Values;

namespace Rask.Core.Live;

/// <summary>An aggregate a page loaded by hand: its type, its id, the version it was read at, and when (a Stopwatch timestamp).</summary>
/// <param name="Aggregate">The aggregate's type.</param>
/// <param name="Key">Its id, boxed as the writes hold it.</param>
/// <param name="Version">The version it was read at.</param>
/// <param name="At">When it was read.</param>
/// <param name="Read">What could be shown of it, as it was read; null when the version alone is known.</param>
internal readonly record struct ShownNote(Type Aggregate, object Key, RowVersion Version, long At, StoredFields? Read = null)
{
    /// <summary>Whether it is the aggregate keyed <paramref name="key" />.</summary>
    internal bool Is(Type aggregate, object key) => Aggregate == aggregate && Equals(Key, key);
}
