namespace Rask.Cqrs.Codecs.Tests;

// A real aggregate, as the server holds it, and the copy of its data face a page reads.
public sealed partial record CarName(string Value) : Text(Value, MaxLength: 40);

public sealed class Car : Aggregate<Guid>, IHasTimestamps, IVersioned, IDeletable
{
    private readonly List<CarWheel> _wheels = [];

    private Car() { }

    public CarName Name { get; private set; } = null!;

    public Money Price { get; private set; } = null!;

    public string? Notes { get; private set; }

    public IReadOnlyCollection<CarWheel> Wheels => _wheels;

    public string Title => Name.Value;

    public static Car Built(string name, decimal price, params int[] wheels)
    {
        var car = new Car { Name = CarName.Create(name), Price = new Money(price, Currency.HUF), Notes = "kept" };
        foreach (var position in wheels)
        {
            car._wheels.Add(CarWheel.At(position));
        }

        return car;
    }

    public sealed class PlateTaken : Conflict
    {
        public override string Sentence => "The plate is taken.";
    }

    // A refusal that carries its data: a page catches the exact type and reads which name it was.
    public sealed class NameTaken : Conflict
    {
        public NameTaken(string name, int count)
        {
            Name = name;
            Count = count;
        }

        public string Name { get; }

        public int Count { get; }

        public override string Sentence => $"{Name} is taken {Count} times.";
    }
}

public sealed class CarWheel : Entity<Guid>
{
    private CarWheel() { }

    public int Position { get; private set; }

    internal static CarWheel At(int position) => new() { Position = position };
}

public sealed record GetCar(Guid Id) : IQuery<Car>;

public sealed class WheelFace
{
    public Guid Id { get; set; }

    public int Position { get; set; }
}

public sealed class CarFace
{
    public Guid Id { get; set; }

    public int Version { get; set; }

    public CarName Name { get; set; } = null!;

    public Money Price { get; set; } = null!;

    public string? Notes { get; set; }

    public List<WheelFace> Wheels { get; set; } = [];
}

public sealed record GetCarFace(Guid Id) : IQuery<CarFace>;

public sealed record Report(Car.NameTaken Refusal, Car.PlateTaken Plain) : ICommand;
