namespace Rask.Data.Tests;

public readonly partial record struct SpigotId(Guid Value);

public readonly partial record struct BoilerId(Guid Value);

/// <summary>A tenant's spigot, which one boiler may feed.</summary>
public sealed class Spigot : Aggregate<SpigotId>, IBelongsTo<GuidShop>
{
    private Spigot() { }

    public string Name { get; private set; } = "";

    internal static Spigot Fitted(string name) => new() { Name = name };
}

/// <summary>A boiler and the spigots it feeds, one at least, handed to it as a list of their ids.</summary>
public sealed partial class Boiler : Aggregate<BoilerId>, IBelongsTo<GuidShop>
{
    private Boiler() { }

    public string Name { get; private set; } = "";

    public HasMany<BoilerSpigot> Spigots { get; } = [];

    /// <summary>The spigots the last change was handed, as it was handed them.</summary>
    internal IReadOnlyList<SpigotId> Handed { get; private set; } = [];

    public static Task<Boiler> Create(string name, IReadOnlyList<SpigotId> spigots) => Create<Boiler>(() =>
    {
        var boiler = new Boiler();
        boiler.Update(name, spigots);
        return boiler;
    });

    public void Update(string name, IReadOnlyList<SpigotId> spigots)
    {
        if (spigots.Count == 0)
        {
            throw UnprocessableContent.Of(Problem.At(spigots, Rules.Required));
        }

        (Name, Handed) = (name, spigots);
        var ids = spigots.Distinct().ToList();
        Spigots.RemoveAll(fed => !ids.Contains(fed.Spigot.Id));
        Spigots.Add(ids.Where(id => !Spigots.Any(fed => fed.Spigot.Id == id)).Select(BoilerSpigot.Of));
    }

    /// <summary>A name of its own for the same list: read off the collection the ids are of.</summary>
    /// <param name="spigotIds">The spigots to keep.</param>
    public void Keep(SpigotId[] spigotIds) => Spigots.RemoveAll(fed => !spigotIds.Contains(fed.Spigot.Id));

    /// <summary>Nothing the boiler holds alike: its form starts with none.</summary>
    /// <param name="spares">The spigots to try.</param>
    public void Try(IEnumerable<SpigotId> spares) => Handed = [.. spares];
}

/// <summary>A spigot a boiler feeds.</summary>
public sealed class BoilerSpigot : Entity<int>
{
    public BelongsTo<Spigot> Spigot { get; private set; }

    internal static BoilerSpigot Of(SpigotId spigot) => new() { Spigot = spigot };
}
