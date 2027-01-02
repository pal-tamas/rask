using Rask.Data;

namespace Rask.Testing.Fixture.Stands;

/// <summary>A stand: the one aggregate of this assembly, registered by its module initializer.</summary>
public sealed class Stand : Aggregate<Guid>
{
    private Stand() { } // EF materialization

    public string Name { get; private set; } = "";
}
