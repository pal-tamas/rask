namespace Rask.Data.Tests.Shapes.TwoHop;

/// <summary>A sluice's typed id.</summary>
public readonly partial record struct SluiceId(Guid Value);

/// <summary>A spigot's typed id.</summary>
public readonly partial record struct SpigotId(Guid Value);

/// <summary>A sluice (here: a tank) spigots draw from.</summary>
public sealed class Sluice : Aggregate<SluiceId>
{
    private Sluice() { } // EF materialization

    public string Name { get; private set; } = "";

    internal static Sluice Named(string name) => new() { Name = name };
}

/// <summary>A spigot (here: a pistol) drawing from a sluice.</summary>
public sealed class Spigot : Aggregate<SpigotId>
{
    private Spigot() { } // EF materialization

    public string Number { get; private set; } = "";

    public References<Sluice> Sluice { get; private set; }

    internal static Spigot On(Sluice sluice, string number) => new() { Sluice = sluice, Number = number };
}

/// <summary>A decant (here: a fueling) through a spigot: two hops from the sluice it drew from.</summary>
public sealed class Decant : Aggregate<Guid>
{
    private Decant() { } // EF materialization

    public References<Spigot> Spigot { get; private set; }

    public int Litres { get; private set; }

    internal static Decant Through(Spigot spigot, int litres) => new() { Spigot = spigot, Litres = litres };
}
