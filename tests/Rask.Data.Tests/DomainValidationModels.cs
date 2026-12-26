using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

// An aggregate with bare columns its Configure limits, a rule of its own over its rows and one about its delete: what
// every save of it is asked (DomainValidationTests).
public sealed class Voyage : Aggregate<Guid>
{
    public const string SeatsOutOfRange = "A voyage takes 1 to 100 seats.";

    private readonly List<VoyageLeg> _legs = [];

    private Voyage() { } // EF materialization

    public string Title { get; private set; } = "";

    public int Seats { get; private set; }

    public decimal Fare { get; private set; }

    public string? Note { get; private set; }

    public VoyageCode? Code { get; private set; }

    public bool Sealed { get; private set; }

    public IReadOnlyCollection<VoyageLeg> Legs => _legs;

    public static Voyage Plan(string title, int seats) => new() { Title = title, Seats = seats };

    public void Rename(string title) => Title = title;

    public void Book(int seats) => Seats = seats;

    public void Price(decimal fare) => Fare = fare;

    public void Remark(string? note) => Note = note;

    public void Mark(VoyageCode? code) => Code = code;

    public void Seal() => Sealed = true;

    public VoyageLeg Add(string port, int days)
    {
        var leg = VoyageLeg.To(port, days);
        _legs.Add(leg);
        return leg;
    }

    public void Remove(VoyageLeg leg) => _legs.Remove(leg);

    public static void Configure(EntityTypeBuilder<Voyage> builder)
    {
        builder.Property(v => v.Title).HasMaxLength(10);
        builder.Property(v => v.Fare).HasPrecision(5, 2);
        builder.Property(v => v.Note).HasMaxLength(8);
    }

    protected override async IAsyncEnumerable<Problem> Saving()
    {
        if (Seats is < 1 or > 100)
        {
            yield return Problem.At(Seats, SeatsOutOfRange);
        }

        if (Sealed && _legs.Count == 0)
        {
            yield return Problem.At(Legs, "A sealed voyage needs a leg.");
        }
    }

    protected override async IAsyncEnumerable<Problem> Deleting()
    {
        await Task.Yield();
        if (Sealed)
        {
            yield return Problem.Whole("A sealed voyage is kept.");
        }
    }

    public new void Delete() => base.Delete();
}

/// <summary>A voyage's code: a value object, whose column its own rules speak for, not the save's column check.</summary>
public sealed partial record VoyageCode(string Value) : Text(Value);

public sealed class VoyageLeg : Entity<Guid>
{
    private VoyageLeg() { } // EF materialization

    public string Port { get; private set; } = "";

    public int Days { get; private set; }

    public void Stay(int days) => Days = days;

    internal static VoyageLeg To(string port, int days) => new() { Port = port, Days = days };

    public static void Configure(EntityTypeBuilder<VoyageLeg> builder) => builder.Property(l => l.Port).HasMaxLength(5);

    protected override async IAsyncEnumerable<Problem> Saving()
    {
        if (Days < 0)
        {
            yield return Problem.At(Days, "A leg cannot take negative days.");
        }
    }
}

// An aggregate written through its generated Create, whose save asks the store before it lets a name through.
public sealed partial class Charter : Aggregate<Guid>
{
    public const string Taken = "Name is taken.";

    private Charter() { } // EF materialization

    public string Name { get; private set; } = "";

    public int Guests { get; private set; }

    public static Task<Charter> Create(CreateRequest r) => Create<Charter>(r);

    public void Rename(string name) => Name = name;

    protected override async IAsyncEnumerable<Problem> Saving()
    {
        await Task.Yield();
        if (Name is "Endeavour")
        {
            yield return Problem.At(Name, Taken);
        }
    }
}
