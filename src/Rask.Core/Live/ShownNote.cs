using Rask.Values;

namespace Rask.Core.Live;

/// <summary>An aggregate a page loaded by hand: its type, its id, the version it was read at, and when (a Stopwatch timestamp).</summary>
/// <param name="Aggregate">The aggregate's type.</param>
/// <param name="Key">Its id, boxed as the writes hold it.</param>
/// <param name="Version">The version it was read at.</param>
/// <param name="At">When it was read.</param>
internal readonly record struct ShownNote(Type Aggregate, object Key, RowVersion Version, long At)
{
    /// <summary>Whether it is the aggregate keyed <paramref name="key" />.</summary>
    internal bool Is(Type aggregate, object key) => Aggregate == aggregate && Equals(Key, key);
}
