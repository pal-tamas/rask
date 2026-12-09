using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

// Where a cask was taken over from: the first column of its key.
public enum CaskSource
{
    Ta,
    Mol,
}

// A cask a shop takes over from another system, keyed by where it came from and that system's id — a key only a cask with
// an id still in service holds: what the generated CreateOrUpdate and FindOrCreate find by (CreateOrUpdateTests).
public sealed class Cask : Aggregate<Guid>, IHasTimestamps, IVersioned, IDeletable, IBelongsTo<GuidShop>
{
    private Cask() { } // EF materialization

    public CaskSource Source { get; private set; }

    public string? ExternalId { get; private set; }

    public string Name { get; private set; } = "";

    public int Litres { get; private set; }

    public bool Retired { get; private set; }

    public static Cask Taken(CaskSource source, string? externalId, string name) =>
        new() { Source = source, ExternalId = externalId, Name = name };

    public void Refill(int litres) => Litres = litres;

    public void Retire() => Retired = true;

    public static void Configure(EntityTypeBuilder<Cask> builder) =>
        builder.HasIndex("TenantId", nameof(Source), nameof(ExternalId)).IsUnique().Where(c => c.ExternalId != null && !c.Retired);
}
