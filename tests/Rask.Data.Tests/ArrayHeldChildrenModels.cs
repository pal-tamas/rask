using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests.Arrays;

/// <summary>A note of numbered tenants whose rows are an auto-property set to an empty collection expression.</summary>
public sealed class Flatbed : Aggregate<int>, IBelongsTo<NumberShop>
{
    public string Number { get; private set; } = "";

    public IReadOnlyList<FlatbedFill> Packings { get; private set; } = [];

    public static Flatbed Issue(string number, params (int StandNo, decimal Quantity, int[] Readings)[] rows)
    {
        var flatbed = new Flatbed { Number = number };
        flatbed.Fill(rows);
        return flatbed;
    }

    public void Fill(IEnumerable<(int StandNo, decimal Quantity, int[] Readings)> rows)
    {
        foreach (var held in Packings.ToList())
        {
            Unload(held.StandNo);
        }

        foreach (var (standNo, quantity, readings) in rows)
        {
            Load(standNo, quantity, readings);
        }
    }

    public void Load(int standNo, decimal quantity, int[] readings) =>
        Packings = [.. Packings, FlatbedFill.For(standNo, quantity, readings)];

    public void Unload(int standNo) => Packings = [.. Packings.Where(f => f.StandNo != standNo)];
}

/// <summary>A row keyed by its note and a stand, holding grandchildren declared as an empty array.</summary>
public sealed partial class FlatbedFill : Entity<(Flatbed, int StandNo)>
{
    public int StandNo { get; private set; }

    public decimal Quantity { get; private set; }

    public IReadOnlyCollection<FillReading> Readings { get; private set; } = Array.Empty<FillReading>();

    internal static FlatbedFill For(int standNo, decimal quantity, int[] readings) => new()
    {
        StandNo = standNo,
        Quantity = quantity,
        Readings = [.. readings.Select(FillReading.For)],
    };
}

/// <summary>A grandchild keyed under the packing that holds it.</summary>
public sealed partial class FillReading : Entity<(FlatbedFill, int Litres)>
{
    public int Litres { get; private set; }

    internal static FillReading For(int litres) => new() { Litres = litres };
}

/// <summary>A tote of <see cref="Guid" /> tenants whose items have keys the store hands out.</summary>
public sealed class Tote : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    public string Label { get; private set; } = "";

    public IEnumerable<ToteItem> Items { get; private set; } = [];

    public static Tote Packed(string label, params string[] items) =>
        new() { Label = label, Items = [.. items.Select(ToteItem.Named)] };

    public void Add(string item) => Items = [.. Items, ToteItem.Named(item)];

    public void Remove(string item) => Items = [.. Items.Where(i => i.Name != item)];
}

public sealed class ToteItem : Entity<int>
{
    public string Name { get; private set; } = "";

    public IReadOnlyList<ToteItemTag> Tags { get; private set; } = new ToteItemTag[0];

    public void Tag(string tag) => Tags = [.. Tags, ToteItemTag.Named(tag)];

    internal static ToteItem Named(string name) => new() { Name = name, Tags = [ToteItemTag.Named("new")] };
}

public sealed class ToteItemTag : Entity<int>
{
    public string Text { get; private set; } = "";

    internal static ToteItemTag Named(string text) => new() { Text = text };
}

/// <summary>A squad: its posts and its skills are auto-properties set to an empty collection expression.</summary>
public sealed class Squad : Aggregate<Guid>
{
    public string Name { get; private set; } = "";

    public IReadOnlyList<string> Skills { get; private set; } = [];

    public IReadOnlyList<SquadPost> Posts { get; private set; } = [];
}

public sealed class SquadPost : Entity<Guid>
{
    public string Shift { get; private set; } = "";
}

/// <summary>A context of the app's own, wired by hand: it maps the flatbeds and asks for Rask's conventions.</summary>
public sealed class HandWiredFlatbedContext(DbContextOptions<HandWiredFlatbedContext> options) : DbContext(options), ITenantScoped
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Flatbed>();
        modelBuilder.ApplyRaskConventions(this);
    }
}
