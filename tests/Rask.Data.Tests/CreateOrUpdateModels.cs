using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

// Where a puncheon was taken over from: the first column of its key.
public enum PuncheonSource
{
    Depot,
    Port,
}

// A puncheon a shop takes over from another system, keyed by where it came from and that system's id — a key only a puncheon with
// an id still in service holds: what the generated CreateOrUpdate and FindOrCreate find by (CreateOrUpdateTests).
public sealed class Puncheon : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    public global::Rask.Values.Moment CreatedAt { get; }
    public global::Rask.Values.Moment UpdatedAt { get; }

    private Puncheon() { } // EF materialization

    public PuncheonSource Source { get; private set; }

    public string? ExternalId { get; private set; }

    public string Name { get; private set; } = "";

    public int Litres { get; private set; }

    public bool Retired { get; private set; }

    // Archived, it keeps its key: the unique index still holds it, so CreateOrUpdate and FindOrCreate still find it.
    public global::Rask.Values.Moment? ArchivedAt { get; }

    public new void Archive() => base.Archive();

    public new void Restore() => base.Restore();

    public static Puncheon Taken(PuncheonSource source, string? externalId, string name) =>
        new() { Source = source, ExternalId = externalId, Name = name };

    public void Refill(int litres) => Litres = litres;

    public void Retire() => Retired = true;

    public static void Configure(EntityTypeBuilder<Puncheon> builder) =>
        builder.HasIndex("TenantId", nameof(Source), nameof(ExternalId)).IsUnique().Where(c => c.ExternalId != null && !c.Retired);

    public new void Delete() => base.Delete();
}
