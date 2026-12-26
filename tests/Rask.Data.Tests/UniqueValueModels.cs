using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;

namespace Rask.Data.Tests.Uniques;

// The models of UniqueValueTests: each says what no other row may hold by a type — a value object saying Unique<…>
// (and UniqueWhen<T>) of itself — and nothing in a Configure.

/// <summary>A rider's name: a text of one value, unique within the tenant.</summary>
public sealed partial record RiderName(string Value) : Text(Value, MaxLength: 40), Unique<GuidShop>;

/// <summary>A rider's nickname: the same text as the name, that is not unique.</summary>
public sealed partial record RiderNickname(string Value) : Text(Value, MaxLength: 40);

/// <summary>A rider's badge: unique within the tenant.</summary>
public sealed partial record RiderBadge(string Value) : Text(Value, MaxLength: 40), Unique<GuidShop>;

/// <summary>A rider's licence: unique across every tenant.</summary>
public sealed partial record RiderLicence(string Value) : Text(Value, MaxLength: 40), Unique;

/// <summary>
///     A tenant's rider: its name unique within the tenant, its badge (optional) within the tenant, its licence (optional)
///     across every tenant — and a nickname of the same text that is not unique, for the columns to be compared with.
/// </summary>
[DisplayName("Courier")]
public sealed class Rider : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Rider() { }

    public RiderName Name { get; private set; }

    public RiderNickname Nickname { get; private set; }

    [Display(Name = "Badge number")]
    public RiderBadge? Badge { get; private set; }

    public string? Note { get; private set; }

    public RiderLicence? Licence { get; private set; }

    public static Rider Named(string name, string? badge = null, string? licence = null) =>
        new()
        {
            Name = RiderName.Create(name),
            Nickname = RiderNickname.Create(name),
            Badge = badge is null ? null : RiderBadge.Create(badge),
            Licence = licence is null ? null : RiderLicence.Create(licence),
        };

    public void Rename(string name) => Name = RiderName.Create(name);

    public new void Delete() => base.Delete();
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

/// <summary>A gate's number: unique within the concourse that holds the gate.</summary>
public sealed partial record GateNumber(int Value) : Integer(Value), Unique<Concourse>;

/// <summary>A gate of a concourse: its number is unique within the concourse that holds it.</summary>
public sealed class ConcourseGate : Entity<int>
{
    private ConcourseGate() { }

    public GateNumber Number { get; private set; }

    internal static ConcourseGate Numbered(int number) => new() { Number = GateNumber.Create(number) };
}

/// <summary>A tenant's biller.</summary>
public sealed class Biller : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Biller() { }

    public string Name { get; private set; } = "";

    public static Biller Named(string name) => new() { Name = name };
}

/// <summary>A bill's number, as its biller writes it.</summary>
public sealed partial record BillNumber(string Value) : Text(Value, MaxLength: 20), Unique<Biller, GuidShop>;

/// <summary>A bill: its number is unique among its biller's bills of the tenant.</summary>
public sealed class Bill : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Bill() { }

    public BelongsTo<Biller> Biller { get; private set; }

    public BillNumber Number { get; private set; }

    public static Bill Of(Biller biller, string number) => new() { Biller = biller, Number = BillNumber.Create(number) };
}

/// <summary>Where a dispatch is.</summary>
public enum DispatchState
{
    Waiting,
    Sent,
}

/// <summary>The company a dispatch goes to: a company has one waiting dispatch at a time, within the tenant.</summary>
public sealed partial record WaitingCompany(string Value) : Text(Value, MaxLength: 60), Unique<GuidShop>, UniqueWhen<Dispatch>
{
    public static Expression<Func<Dispatch, bool>> When => d => d.State == DispatchState.Waiting;
}

/// <summary>A dispatch to a company, which waits until it is sent.</summary>
public sealed class Dispatch : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Dispatch() { }

    public WaitingCompany Company { get; private set; }

    public DispatchState State { get; private set; }

    public static Dispatch To(string company) => new() { Company = WaitingCompany.Create(company), State = DispatchState.Waiting };

    public void Send() => State = DispatchState.Sent;
}

/// <summary>A bale's code, a text that is not unique.</summary>
public sealed partial record BaleCode(string Value) : Text(Value, MaxLength: 16);

/// <summary>A bale's label: a value that says of itself it is unique within the tenant, wherever it is held.</summary>
public sealed partial record BaleLabel(string Value) : Text(Value, MaxLength: 16), Unique<GuidShop>;

/// <summary>A bale's seal: unique within the tenant among the bales still open.</summary>
public sealed partial record OpenBaleSeal(string Value) : Text(Value, MaxLength: 16), Unique<GuidShop>, UniqueWhen<Bale>
{
    public static Expression<Func<Bale, bool>> When => b => b.State == BaleState.Open;
}

/// <summary>A wagon's plate: unique across every tenant.</summary>
public sealed partial record WagonPlate(string Value) : Text(Value, MaxLength: 16), Unique;

/// <summary>Whether a bale is still open.</summary>
public enum BaleState
{
    Open,
    Closed,
}

/// <summary>A tenant's bale, labelled and sealed.</summary>
public sealed class Bale : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Bale() { }

    public BaleLabel Label { get; private set; }

    public OpenBaleSeal Seal { get; private set; }

    public BaleState State { get; private set; }

    public static Bale Of(string label, string seal) =>
        new() { Label = BaleLabel.Create(label), Seal = OpenBaleSeal.Create(seal), State = BaleState.Open };

    public void Close() => State = BaleState.Closed;
}

/// <summary>A tenant's wagon: the label of its load is a bale label, unique among the tenant's wagons too; its plate everywhere.</summary>
public sealed class Wagon : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Wagon() { }

    public BaleLabel Load { get; private set; }

    public WagonPlate Plate { get; private set; }

    public static Wagon Of(string load, string plate) => new() { Load = BaleLabel.Create(load), Plate = WagonPlate.Create(plate) };
}

/// <summary>
///     A radio's callsign: unique within the tenant, and refused in the app's own words (TA's VAT number, 2026-12-19) — read
///     as each refusal is made, so in the reader's language.
/// </summary>
public sealed partial record RadioCallsign(string Value) : Text(Value, MaxLength: 16), Unique<GuidShop>, UniqueRefused
{
    public static string Refused =>
        System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "hu" ? "Ez a hívójel már foglalt." : "That callsign is taken.";
}

/// <summary>A tenant's radio, known by its callsign.</summary>
public sealed class Radio : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Radio() { }

    public RadioCallsign Callsign { get; private set; }

    public static Radio Called(string callsign) => new() { Callsign = RadioCallsign.Create(callsign) };
}

/// <summary>
///     A station's VAT number: unique within the tenant, and refused naming the station that holds it (Eszaf's VAT number,
///     2026-12-20) — read off the holder's read face as each refusal is made, so in the reader's language.
/// </summary>
public sealed partial record StationVat(string Value) : Text(Value, MaxLength: 16), Unique<GuidShop>, UniqueRefused<StationRead>
{
    public static string Refused(StationRead holder) =>
        System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "hu"
            ? $"Ez az adószám már a(z) {holder.Name} állomásé."
            : $"This VAT number is already {holder.Name}'s.";
}

/// <summary>
///     A station's licence: unique across every tenant, and refused naming the station that holds it — which it can only
///     ever be handed from the refused station's own tenant. Every holder it was handed is kept, for the test to read.
/// </summary>
public sealed partial record StationLicence(string Value) : Text(Value, MaxLength: 16), Unique, UniqueRefused<StationRead>
{
    public static System.Collections.Concurrent.ConcurrentQueue<string> Handed { get; } = new();

    public static string Refused(StationRead holder)
    {
        Handed.Enqueue(holder.Name);
        return $"The licence is {holder.Name}'s.";
    }
}

/// <summary>A tenant's fuel station: its VAT number unique within the tenant, its licence across every tenant.</summary>
public sealed partial class Station : Aggregate<Guid>, IVersioned, IBelongsTo<GuidShop>
{
    private Station() { }

    public string Name { get; private set; } = "";

    public StationVat? Vat { get; private set; }

    public StationLicence? Licence { get; private set; }

    public static Station Named(string name, string? vat = null, string? licence = null) =>
        new()
        {
            Name = name,
            Vat = vat is null ? null : StationVat.Create(vat),
            Licence = licence is null ? null : StationLicence.Create(licence),
        };

    public void Register(string vat) => Vat = StationVat.Create(vat);
}
