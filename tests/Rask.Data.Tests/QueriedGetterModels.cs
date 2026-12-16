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
public sealed class Topup : Aggregate<Guid>
{
    private readonly List<RefillPart> _parts = [];
    private readonly List<RefillFiling> _filings = [];

    private Topup() { } // EF materialization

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

    internal static Topup At(string station, params decimal[] litres)
    {
        var refill = new Topup { Station = station };
        refill._parts.AddRange(litres.Select(RefillPart.Of));
        return refill;
    }

    internal void Void() => State = RefillState.Voided;

    internal void Merge(int into) => MergedInto = into;

    internal void File() => _filings.Add(RefillFiling.Now());

    public static void Configure(EntityTypeBuilder<Topup> builder) =>
        builder.HasIndex(r => r.Station).Where(r => r.Counts);
}

/// <summary>A part of a refill.</summary>
public sealed class RefillPart : Entity<Guid>
{
    private RefillPart() { } // EF materialization

    public RefillLitres Litres { get; private set; }

    /// <summary>Whether it is a big part.</summary>
    public bool IsBig => Litres.Value >= 50m;

    internal static RefillPart Of(decimal litres) => new() { Litres = RefillLitres.Create(litres) };
}

/// <summary>A filing of a refill, unfiled or not.</summary>
public sealed class RefillFiling : Entity<Guid>
{
    private RefillFiling() { } // EF materialization

    public DateTime? UnfiledAt { get; private set; }

    internal static RefillFiling Now() => new();
}

/// <summary>
///     A pickup of a refill's litres, maybe naming the refill it came from: versioned, with getters over its reference and
///     its version that queries read as their bodies, and a rule of its save that reads a getter as C# does.
/// </summary>
public sealed partial class Pickup : Aggregate<Guid>
{
    private Pickup() { } // EF materialization

    public string Driver { get; private set; } = "";

    public References<Topup>? Source { get; private set; }

    /// <summary>Whether it names the refill it came from: a reference compared with null.</summary>
    public bool Sourced => Source != null;

    /// <summary>Whether a save changed it after it was made: its version moved on from the 1 a new row starts at.</summary>
    public bool Edited => Version != new RowVersion(1);

    /// <summary>Whether it was changed and still names its refill: a getter reading both.</summary>
    public bool EditedFromSource => Edited && Sourced;

    public void Rename(string driver) => Driver = driver;

    public void Detach() => Source = null;

    // A rule of the save over a getter: a pickup that names no refill names its driver.
    protected override async IAsyncEnumerable<Problem> Saving()
    {
        if (!Sourced && Driver.Length == 0)
        {
            yield return Problem.At(Driver, "A pickup that names no refill names its driver.");
        }
    }

    internal static Pickup Of(string driver, Topup? source) => new() { Driver = driver, Source = source };
}
