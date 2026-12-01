using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>A tenant's driver, holding one card the tenant hands out once: its rule names the driver who holds it.</summary>
public sealed partial class CardHolder : Aggregate<Guid>, IVersioned, IBelongsTo<GuidShop>
{
    private CardHolder() { } // EF materialization

    public Guid? TenantId { get; private set; }

    public string Name { get; private set; } = "";

    public string Card { get; private set; } = "";

    public void Hand(string card) => Card = card;

    internal static CardHolder Of(string name, string card) => new() { Id = Guid.CreateVersion7(), Name = name, Card = card };

    public static void Configure(EntityTypeBuilder<CardHolder> b) =>
        b.HasIndex(x => new { x.TenantId, x.Card }).IsUnique(taken => $"The card is {taken.Name}'s.");

    private static CardHolder Open(string name, string card) => Of(name, card);
}

/// <summary>A badge printed once for every tenant: its rule names the holder, but never one of another tenant's.</summary>
public sealed class PrintedBadge : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private PrintedBadge() { } // EF materialization

    public string Code { get; private set; } = "";

    public string Holder { get; private set; } = "";

    internal static PrintedBadge Of(string code, string holder) => new() { Id = Guid.CreateVersion7(), Code = code, Holder = holder };

    public static void Configure(EntityTypeBuilder<PrintedBadge> b) =>
        b.HasIndex(x => x.Code).IsUnique(taken => $"Badge {taken.Code} is {taken.Holder}'s.").AcrossTenants("a badge is printed once");
}

/// <summary>A permit numbered within its year: the rule over the two names the permit holding both.</summary>
public sealed class NumberedPermit : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private NumberedPermit() { } // EF materialization

    public Guid? TenantId { get; private set; }

    public int Year { get; private set; }

    public int Number { get; private set; }

    public string Title { get; private set; } = "";

    internal static NumberedPermit Of(int year, int number, string title) =>
        new() { Id = Guid.CreateVersion7(), Year = year, Number = number, Title = title };

    public static void Configure(EntityTypeBuilder<NumberedPermit> b) =>
        b.HasIndex(x => new { x.TenantId, x.Year, x.Number }).IsUnique(taken => $"{taken.Year}/{taken.Number} is \"{taken.Title}\".");
}

/// <summary>A dredger its shifts keep from being deleted: the refusal counts them and names the first.</summary>
public sealed partial class Dredger : Aggregate<Guid>, IVersioned, IDeletable, IBelongsTo<GuidShop>
{
    internal const string InUse = "The dredger is still in use.";

    private Dredger() { } // EF materialization

    public string Plate { get; private set; } = "";

    internal static Dredger Of(string plate) => new() { Id = Guid.CreateVersion7(), Plate = plate };

    public static void Configure(EntityTypeBuilder<Dredger> b) =>
        b.WhenReferenced(InUse).WhenReferenced<DredgerShift>(refs => $"{refs.Count} shifts use it (e.g. {refs.First.Number}).");

    private static Dredger Open(string plate) => Of(plate);
}

/// <summary>A shift worked with a dredger.</summary>
public sealed class DredgerShift : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private DredgerShift() { } // EF materialization

    public string Number { get; private set; } = "";

    public Guid DredgerId { get; private set; }

    internal static DredgerShift Of(string number, Guid dredger) => new() { Id = Guid.CreateVersion7(), Number = number, DredgerId = dredger };

    public static void Configure(EntityTypeBuilder<DredgerShift> b) =>
        b.HasOne<Dredger>().WithMany().HasForeignKey(x => x.DredgerId).OnDelete(DeleteBehavior.Restrict);
}

/// <summary>A shipper's key, a typed id over a <see cref="Guid" />.</summary>
public readonly partial record struct ShipperId(Guid Value);

/// <summary>A tenant's shipper, named by id when a van names one the tenant has not.</summary>
public sealed class Shipper : Aggregate<ShipperId>, IBelongsTo<GuidShop>
{
    private Shipper() { } // EF materialization

    public string Name { get; private set; } = "";

    internal static Shipper Named(string name) => new() { Id = ShipperId.Create(), Name = name };
}

/// <summary>A tenant's depot for vans, whose missing reference the depot's own entity words.</summary>
public sealed class VanYard : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private VanYard() { } // EF materialization

    public string Name { get; private set; } = "";

    internal static VanYard Named(string name) => new() { Id = Guid.CreateVersion7(), Name = name };

    public static void Configure(EntityTypeBuilder<VanYard> b) => b.WhenMissing(id => $"No depot {id}.");
}

/// <summary>A van of a shipper, kept at a depot.</summary>
public sealed class Van : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private Van() { } // EF materialization

    public string Plate { get; private set; } = "";

    public BelongsTo<Shipper>? Shipper { get; private set; }

    public Guid? VanYardId { get; private set; }

    internal static Van Of(string plate, ShipperId? shipper = null, Guid? depot = null) =>
        new() { Id = Guid.CreateVersion7(), Plate = plate, Shipper = shipper, VanYardId = depot };

    public static void Configure(EntityTypeBuilder<Van> b)
    {
        b.Reference(l => l.Shipper).WhenMissing(id => $"No such shipper: {id.Value}.");
        b.HasOne<VanYard>().WithMany().HasForeignKey(l => l.VanYardId);
    }
}
