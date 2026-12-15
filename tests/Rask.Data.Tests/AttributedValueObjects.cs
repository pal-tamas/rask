using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>Value objects whose columns their own declaration shapes, or EF's [Precision] on the property over it.</summary>
public sealed class Granary : Aggregate<int>, IUpdatable
{
    private Granary() { }

    public RigDriver Keeper { get; private set; }

#pragma warning disable RASK128 // the attribute disagrees with RigLitres' own facets on purpose — it is what is tested
    [Precision(12, 3)]
    public RigLitres Stock { get; private set; }
#pragma warning restore RASK128

    public RigChip Badge { get; private set; }
}
