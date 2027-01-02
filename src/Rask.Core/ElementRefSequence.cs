using System.Globalization;

namespace Rask.Core;

/// <summary>One prerendered page's element-ref ids, in the order its refs were constructed (<see cref="ElementRefIds" />).</summary>
internal sealed class ElementRefSequence(uint seed)
{
    private int _last;

    /// <summary>The hash of the page's address the ids carry.</summary>
    internal uint Seed { get; } = seed;

    /// <summary>The page's next id: <c>p{seed:x8}-{n}</c>, counting from 1.</summary>
    internal string Next() =>
        string.Create(CultureInfo.InvariantCulture, $"p{Seed:x8}-{Interlocked.Increment(ref _last)}");
}
