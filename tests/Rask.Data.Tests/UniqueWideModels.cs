using System.Linq.Expressions;

namespace Rask.Data.Tests.Uniques;

// The models of UniqueWideTests: a value object of several members that says Unique<…> (a pump's record, its columns
// one each), and entities that say Unique<…> of themselves — one row per what they name, a reference written twice, the
// parent with a condition. Nothing in a Configure.

/// <summary>A tenant's pump.</summary>
public sealed class Dispenser : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Dispenser() { }

    public string Name { get; private set; } = "";

    public static Dispenser Named(string name) => new() { Name = name };
}

/// <summary>The moment a pump says a fueling was made.</summary>
public sealed partial record DispensedAt(DateTime Value) : Moment(Value);

/// <summary>A delivery note's number, as the pump writes it.</summary>
public sealed partial record DispensedNote(int Value) : Integer(Value);

/// <summary>What a pump records of one fueling, once: its number, moment, chip and note, within the pump and the tenant.</summary>
public sealed partial record PumpRecord(int Number, DispensedAt At, string Chip, DispensedNote? Note) : Value, Unique<Dispenser, GuidShop>;

/// <summary>A fueling a pump recorded: what the pump said, held once per pump.</summary>
public sealed class Dispensing : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Dispensing() { }

    public BelongsTo<Dispenser> Dispenser { get; private set; }

    public PumpRecord Recorded { get; private set; } = null!;

    public static Dispensing Of(Dispenser dispenser, int number, DateTime at, string chip, int? note = null) => new()
    {
        Dispenser = dispenser,
        Recorded = PumpRecord.Create(number, DispensedAt.Create(at), chip, note is null ? null : DispensedNote.Create(note.Value)),
    };
}

/// <summary>A tenant's tank.</summary>
public sealed class Cistern : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Cistern() { }

    public string Name { get; private set; } = "";

    public static Cistern Named(string name) => new() { Name = name };
}

/// <summary>A delivery, its parts the shares it gave from one tank to another, and the filings of it.</summary>
public sealed class Shipment : Aggregate<Guid>, IUpdatable, IBelongsTo<GuidShop>
{
    private readonly List<Transfer> _transfers = [];
    private readonly List<ShipmentFiling> _filings = [];

    private Shipment() { }

    public string Name { get; private set; } = "";

    public IReadOnlyList<Transfer> Transfers => _transfers;

    public IReadOnlyList<ShipmentFiling> Filings => _filings;

    public static Shipment Named(string name) => new() { Name = name };

    public Shipment Moving(Cistern from, Cistern to)
    {
        _transfers.Add(Transfer.Between(from, to));
        return this;
    }

    public Shipment Filed(bool inForce)
    {
        _filings.Add(ShipmentFiling.Of(inForce));
        return this;
    }
}

/// <summary>A share from one tank to another: one per tank given from, tank given to and shipment — the tank written twice.</summary>
public sealed class Transfer : Entity<int>, Unique<Cistern, Cistern, Shipment>
{
    private Transfer() { }

    public BelongsTo<Cistern> From { get; private set; }

    public BelongsTo<Cistern> To { get; private set; }

    internal static Transfer Between(Cistern from, Cistern to) => new() { From = from, To = to };
}

/// <summary>A filing of a shipment: one in force per shipment, any number withdrawn.</summary>
public sealed class ShipmentFiling : Entity<int>, Unique<Shipment>, UniqueWhen<ShipmentFiling>
{
    private ShipmentFiling() { }

    public bool InForce { get; private set; }

    public static Expression<Func<ShipmentFiling, bool>> When => f => f.InForce;

    internal static ShipmentFiling Of(bool inForce) => new() { InForce = inForce };
}

/// <summary>A claim on a tank: one per tank, whichever claimant's.</summary>
public sealed class CisternClaim : Aggregate<Guid>, IBelongsTo<GuidShop>, Unique<Cistern>
{
    private CisternClaim() { }

    public BelongsTo<Cistern> Cistern { get; private set; }

    public static CisternClaim On(Cistern cistern) => new() { Cistern = cistern };
}
