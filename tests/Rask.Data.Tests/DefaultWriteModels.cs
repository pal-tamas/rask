using System.ComponentModel.DataAnnotations;

namespace Rask.Data.Tests;

// An aggregate that writes no Create and no Update of its own (DefaultWriteTests): both are generated from what it
// stores — its values, a reference to another aggregate as that one's id, and its cargo as rows synced by id.
public sealed class Schooner : Aggregate<Guid>, IVersioned, IUpdatable
{
    private Schooner() { } // EF materialization

    [Required, StringLength(10)]
    public string Name { get; private set; } = "";

    public int Masts { get; }

    public string? Motto { get; private set; }

    public BelongsTo<Roadstead>? Roadstead { get; private set; }

    public HasMany<Hogshead> Hogsheads { get; } = [];
}

public sealed class Hogshead : Entity<Guid>
{
    private Hogshead() { } // EF materialization

    [Range(1, 500)]
    public int Litres { get; private set; }

    public string? Contents { get; private set; }
}

public sealed class Roadstead : Aggregate<Guid>
{
    private Roadstead() { } // EF materialization

    public string Name { get; private set; } = "";
}
