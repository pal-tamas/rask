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

    internal static CardHolder Of(string name, string card) => new() { Name = name, Card = card };

    public static void Configure(EntityTypeBuilder<CardHolder> b) =>
        b.HasIndex(x => new { x.TenantId, x.Card }).IsUnique(taken => $"The card is {taken.Name}'s.");

    public static Task<CardHolder> Open(string name, string card) => Create<CardHolder>(() => Of(name, card));
}

/// <summary>A badge printed once for every tenant: its rule names the holder, but never one of another tenant's.</summary>
public sealed class PrintedBadge : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private PrintedBadge() { } // EF materialization

    public string Code { get; private set; } = "";

    public string Holder { get; private set; } = "";

    internal static PrintedBadge Of(string code, string holder) => new() { Code = code, Holder = holder };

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
        new() { Year = year, Number = number, Title = title };

    public static void Configure(EntityTypeBuilder<NumberedPermit> b) =>
        b.HasIndex(x => new { x.TenantId, x.Year, x.Number }).IsUnique(taken => $"{taken.Year}/{taken.Number} is \"{taken.Title}\".");
}
