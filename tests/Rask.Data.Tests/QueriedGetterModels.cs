using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests.Shapes.Getters;

// Expression-bodied getters a query reads as their bodies: over the row's columns, a sum over its children made into a
// value object, an EXISTS over them, and a getter reading another getter and a child's getter in a nested lambda.

/// <summary>Whether a refill counts, or was voided.</summary>
public enum RefillState
{
    /// <summary>It counts.</summary>
    Normal,

    /// <summary>It was voided.</summary>
    Voided,
}

/// <summary>A number of litres.</summary>
public sealed partial record RefillLitres(decimal Value) : Number(Value, Min: 0, Scale: 2);

/// <summary>A refill at a station, in parts, filed or not, maybe merged into another.</summary>
public sealed class Refill : Aggregate<Guid>
{
    private readonly List<RefillPart> _parts = [];
    private readonly List<RefillFiling> _filings = [];

    private Refill() { } // EF materialization

    public string Station { get; private set; } = "";

    public int? MergedInto { get; private set; }

    public RefillState State { get; private set; }

    public IReadOnlyCollection<RefillPart> Parts => _parts;

    public IReadOnlyCollection<RefillFiling> Filings => _filings;

    /// <summary>Whether it counts: neither merged nor voided.</summary>
    public bool Counts => MergedInto == null && State == RefillState.Normal;

    /// <summary>The litres of its parts.</summary>
    public RefillLitres Litres => new(Parts.Sum(part => part.Litres.Value));

    /// <summary>Whether a filing of it stands.</summary>
    public bool IsFiled => Filings.Any(filing => filing.UnfiledAt == null);

    /// <summary>Whether it counts and has a big part.</summary>
    public bool CountsBig => Counts && Parts.Any(part => part.IsBig);

    internal static Refill At(string station, params decimal[] litres)
    {
        var refill = new Refill { Station = station };
        refill._parts.AddRange(litres.Select(RefillPart.Of));
        return refill;
    }

    internal void Void() => State = RefillState.Voided;

    internal void Merge(int into) => MergedInto = into;

    internal void File() => _filings.Add(RefillFiling.Now());

    public static void Configure(EntityTypeBuilder<Refill> builder) =>
        builder.HasIndex(r => r.Station).Where(r => r.Counts);
}

/// <summary>A part of a refill.</summary>
public sealed class RefillPart : Entity<Guid>
{
    private RefillPart() { } // EF materialization

    public RefillLitres Litres { get; private set; } = null!;

    /// <summary>Whether it is a big part.</summary>
    public bool IsBig => Litres.Value >= 50m;

    internal static RefillPart Of(decimal litres) => new() { Litres = new RefillLitres(litres) };
}

/// <summary>A filing of a refill, unfiled or not.</summary>
public sealed class RefillFiling : Entity<Guid>
{
    private RefillFiling() { } // EF materialization

    public DateTime? UnfiledAt { get; private set; }

    internal static RefillFiling Now() => new();
}
