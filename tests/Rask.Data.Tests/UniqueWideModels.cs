using System.Linq.Expressions;

namespace Rask.Data.Tests.Uniques;

// The models of UniqueWideTests: a value object of several members that says Unique<…> (a pump's record, its columns
// one each), and entities that say Unique<…> of themselves — one row per what they name, a reference written twice, the
// parent with a condition. Nothing in a Configure.

/// <summary>A tenant's pump.</summary>
public sealed class UwDispenser : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private UwDispenser() { }

    public string Name { get; private set; } = "";

    public static UwDispenser Named(string name) => new() { Name = name };
}

/// <summary>The moment a pump says a fueling was made.</summary>
public sealed partial record DispensedAt(DateTime Value) : Moment(Value);

/// <summary>A delivery note's number, as the pump writes it.</summary>
public sealed partial record DispensedNote(int Value) : Integer(Value);

/// <summary>What a pump records of one fueling, once: its number, moment, chip and note, within the pump and the tenant.</summary>
public sealed partial record PumpRecord(int Number, DispensedAt At, string Chip, DispensedNote? Note) : Value, Unique<UwDispenser, GuidShop>;

/// <summary>A fueling a pump recorded: what the pump said, held once per pump.</summary>
public sealed class Dispensing : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Dispensing() { }

    public BelongsTo<UwDispenser> Dispenser { get; private set; }

    public PumpRecord Recorded { get; private set; }

    public static Dispensing Of(UwDispenser dispenser, int number, DateTime at, string chip, int? note = null) => new()
    {
        UwDispenser = dispenser,
        Recorded = PumpRecord.Create(number, DispensedAt.Create(at), chip, note is null ? null : DispensedNote.Create(note.Value)),
    };
}

/// <summary>A tenant's tank.</summary>
public sealed class UwCistern : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private UwCistern() { }

    public string Name { get; private set; } = "";

    public static UwCistern Named(string name) => new() { Name = name };
}

/// <summary>A delivery, its parts the shares it gave from one tank to another, and the filings of it.</summary>
public sealed class UwShipment : Aggregate<Guid>, IUpdatable, IBelongsTo<GuidShop>
{
    private readonly List<UwTransfer> _transfers = [];
    private readonly List<ShipmentFiling> _filings = [];

    private UwShipment() { }

    public string Name { get; private set; } = "";

    public IReadOnlyList<UwTransfer> Transfers => _transfers;

    public IReadOnlyList<ShipmentFiling> Filings => _filings;

    public static UwShipment Named(string name) => new() { Name = name };

    public UwShipment Moving(UwCistern from, UwCistern to)
    {
        _transfers.Add(UwTransfer.Between(from, to));
        return this;
    }

    public UwShipment Filed(bool inForce)
    {
        _filings.Add(ShipmentFiling.Of(inForce));
        return this;
    }
}

/// <summary>A share from one tank to another: one per tank given from, tank given to and shipment — the tank written twice.</summary>
public sealed class UwTransfer : Entity<int>, Unique<UwCistern, UwCistern, UwShipment>
{
    private UwTransfer() { }

    public BelongsTo<UwCistern> From { get; private set; }

    public BelongsTo<UwCistern> To { get; private set; }

    internal static UwTransfer Between(UwCistern from, UwCistern to) => new() { From = from, To = to };
}

/// <summary>A filing of a shipment: one in force per shipment, any number withdrawn.</summary>
public sealed class ShipmentFiling : Entity<int>, Unique<UwShipment>, UniqueWhen<ShipmentFiling>
{
    private ShipmentFiling() { }

    public bool InForce { get; private set; }

    public static Expression<Func<ShipmentFiling, bool>> When => f => f.InForce;

    internal static ShipmentFiling Of(bool inForce) => new() { InForce = inForce };
}

/// <summary>A claim on a tank: one per tank, whichever claimant's.</summary>
public sealed class CisternClaim : Aggregate<Guid>, IBelongsTo<GuidShop>, Unique<UwCistern>
{
    private CisternClaim() { }

    public BelongsTo<UwCistern> Cistern { get; private set; }

    public static CisternClaim On(UwCistern cistern) => new() { UwCistern = cistern };
}
