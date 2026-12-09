using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;

namespace Rask.Data.Tests.Uniques;

// The models of UniqueValueTests: each says what no other row may hold by the type of the property, Unique<T, …>, and
// nothing in a Configure.

/// <summary>A rider's name: a text of one value, stored as its one column.</summary>
public sealed partial record RiderName(string Value) : Text(Value, MaxLength: 40);

/// <summary>
///     A tenant's rider: its name unique within the tenant, its badge (optional) within the tenant, its licence (optional)
///     across every tenant — and a nickname of the same text that is not unique, for the columns to be compared with.
/// </summary>
[DisplayName("Courier")]
public sealed class Rider : Aggregate<Guid>, IUpdatable, IDeletable, IBelongsTo<GuidShop>
{
    private Rider() { }

    public Unique<RiderName, GuidShop> Name { get; private set; }

    public RiderName Nickname { get; private set; }

    [Display(Name = "Badge number")]
    public Unique<string, GuidShop>? Badge { get; private set; }

    public string? Note { get; private set; }

    public Unique<string>? Licence { get; private set; }

    public static Rider Named(string name, string? badge = null, string? licence = null) =>
        new() { Name = RiderName.Create(name), Nickname = RiderName.Create(name), Badge = badge, Licence = licence };

    public void Rename(string name) => Name = RiderName.Create(name);
}

/// <summary>A tenant's concourse, whose gates are numbered within it.</summary>
public sealed class Concourse : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private readonly List<ConcourseGate> _gates = [];

    private Concourse() { }

    public string Name { get; private set; } = "";

    public IReadOnlyList<ConcourseGate> Gates => _gates;

    public static Concourse Named(string name) => new() { Name = name };

    public Concourse Opening(int number)
    {
        _gates.Add(ConcourseGate.Numbered(number));
        return this;
    }
}

/// <summary>A gate of a concourse: its number is unique within the concourse that holds it.</summary>
public sealed class ConcourseGate : Entity<int>
{
    private ConcourseGate() { }

    public Unique<int, Concourse> Number { get; private set; }

    internal static ConcourseGate Numbered(int number) => new() { Number = number };
}

/// <summary>A tenant's biller.</summary>
public sealed class Biller : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Biller() { }

    public string Name { get; private set; } = "";

    public static Biller Named(string name) => new() { Name = name };
}

/// <summary>A bill's number, as its biller writes it.</summary>
public sealed partial record BillNumber(string Value) : Text(Value, MaxLength: 20);

/// <summary>A bill: its number is unique among its biller's bills of the tenant.</summary>
public sealed class Bill : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Bill() { }

    public BelongsTo<Biller> Biller { get; private set; }

    public Unique<BillNumber, Biller, GuidShop> Number { get; private set; }

    public static Bill Of(Biller biller, string number) => new() { Biller = biller, Number = BillNumber.Create(number) };
}

/// <summary>Where a dispatch is.</summary>
public enum DispatchState
{
    Waiting,
    Sent,
}

/// <summary>The dispatches still waiting: a company has one of them at a time.</summary>
public sealed class AwaitingDispatch() : UniqueWhen<Dispatch>(d => d.State == DispatchState.Waiting);

/// <summary>A dispatch to a company, which waits until it is sent.</summary>
public sealed class Dispatch : Aggregate<Guid>, IUpdatable, IBelongsTo<GuidShop>
{
    private Dispatch() { }

    public Unique<string, GuidShop, AwaitingDispatch> Company { get; private set; }

    public DispatchState State { get; private set; }

    public static Dispatch To(string company) => new() { Company = company, State = DispatchState.Waiting };

    public void Send() => State = DispatchState.Sent;
}

/// <summary>A bale's code.</summary>
public sealed partial record BaleCode(string Value) : Text(Value, MaxLength: 16);

/// <summary>A bale's label: a value of its own that carries the rule wherever it is held — unique within the tenant.</summary>
public sealed partial record BaleLabel : Unique<BaleCode, GuidShop>;

/// <summary>A bale's seal: unique within the tenant among the bales still open.</summary>
public sealed partial record OpenBaleSeal : Unique<BaleCode, GuidShop>
{
    protected override Expression<Func<Bale, bool>> When => b => b.State == BaleState.Open;
}

/// <summary>Whether a bale is still open.</summary>
public enum BaleState
{
    Open,
    Closed,
}

/// <summary>A tenant's bale, labelled and sealed.</summary>
public sealed class Bale : Aggregate<Guid>, IUpdatable, IBelongsTo<GuidShop>
{
    private Bale() { }

    public BaleLabel Label { get; private set; }

    public OpenBaleSeal Seal { get; private set; }

    public BaleState State { get; private set; }

    public static Bale Of(string label, string seal) =>
        new() { Label = BaleCode.Create(label), Seal = BaleCode.Create(seal), State = BaleState.Open };

    public void Close() => State = BaleState.Closed;
}
