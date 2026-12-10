namespace Rask.Cqrs.Codecs.Tests;

// What a domain holds, sent as it is: value objects declared from Rask.Data's bases, typed ids and a record struct.
public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 10);

public sealed partial record Litres(decimal Value) : Number(Value, Min: 1, Scale: 2);

public sealed partial record KmRange(int Start, int End) : Range(Start, End, Strict: true);

public readonly partial record struct VehicleId(int Value);

public readonly record struct TripKey(Guid Value);

public readonly record struct Odometer(int Km, int Metres);

public sealed record AssignDriver(
    VehicleId Vehicle,
    VehicleId? Spare,
    TripKey Trip,
    DriverName Driver,
    DriverName? CoDriver,
    Litres Fuel,
    KmRange Km,
    Odometer Reading,
    List<VehicleId> Fleet) : ICommand<VehicleId>;

public sealed record Seat(DriverName Driver);

// A crew read field by field: a refusal deep inside is named by where it sits, Seats[1].Driver.
public sealed record SeatCrew(List<Seat> Seats, Dictionary<string, DriverName> Reserves) : ICommand;

public sealed record GetDriver(VehicleId Vehicle) : IQuery<DriverName>;

public sealed record GetCrew(VehicleId Vehicle) : IQuery<SeatCrew>;

public sealed record DriverRenamed(DriverName Name) : IEvent;

public sealed partial record Contact(string Value) : Email(Value);

public sealed partial record Pieces(long Value) : Integer(Value, Min: 0);

public sealed partial record DueOn(DateOnly Value) : Day(Value);

public sealed partial record Refund : DateRange;

// A plain class with setters: no constructor to match, its properties are set.
public sealed class CrewMember
{
    public string Name { get; set; } = "";

    public int Age { get; init; }
}

public sealed record Quote(
    Money Price,
    Money? Discount,
    Currency Currency,
    Country Country,
    Pricing Total,
    DateRange Period,
    Refund Refund,
    Contact Contact,
    Pieces Pieces,
    DueOn Due,
    CrewMember Member) : ICommand;

public sealed record Charge(Pricing Total) : ICommand;

public sealed record Itinerary(
    (int Stop, string Name) Start,
    List<(int, int)> Legs,
    Dictionary<string, (int, int)> Windows,
    (DriverName Who, int Seat) Crew,
    (int, int)? Spare) : ICommand;

public enum Gear
{
    Low,
    High,
}

public sealed record Grid(
    Dictionary<(int, int), string> ByTuple,
    Dictionary<int, string> ByInt,
    IReadOnlyDictionary<VehicleId, DriverName> ByVehicle,
    System.Collections.Concurrent.ConcurrentDictionary<DriverName, int> ByName,
    Dictionary<Gear, string> ByGear,
    Dictionary<string, int> ByString) : ICommand;
