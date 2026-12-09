using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>A dredger its shifts keep from being deleted: the refusal counts them and names the first.</summary>
public sealed partial class Dredger : Aggregate<Guid>, IVersioned, IDeletable, IBelongsTo<GuidShop>
{
    internal const string InUse = "The dredger is still in use.";

    private Dredger() { } // EF materialization

    public string Plate { get; private set; } = "";

    internal static Dredger Of(string plate) => new() { Plate = plate };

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

    internal static DredgerShift Of(string number, Guid dredger) => new() { Number = number, DredgerId = dredger };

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

    internal static Shipper Named(string name) => new() { Name = name };
}

/// <summary>A tenant's depot for vans, whose missing reference the depot's own entity words.</summary>
public sealed class VanYard : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private VanYard() { } // EF materialization

    public string Name { get; private set; } = "";

    internal static VanYard Named(string name) => new() { Name = name };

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
        new() { Plate = plate, Shipper = shipper, VanYardId = depot };

    public static void Configure(EntityTypeBuilder<Van> b)
    {
        b.Reference(l => l.Shipper).WhenMissing(id => $"No such shipper: {id.Value}.");
        b.HasOne<VanYard>().WithMany().HasForeignKey(l => l.VanYardId);
    }
}
