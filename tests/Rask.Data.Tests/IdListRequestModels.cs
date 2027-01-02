namespace Rask.Data.Tests;

public readonly partial record struct SprinklerId(Guid Value);

public readonly partial record struct ManifoldId(Guid Value);

/// <summary>A tenant's sprinkler, which one manifold may feed.</summary>
public sealed class Sprinkler : Aggregate<SprinklerId>, IBelongsTo<GuidShop>
{
    private Sprinkler() { }

    public string Name { get; private set; } = "";

    internal static Sprinkler Fitted(string name) => new() { Name = name };
}

/// <summary>A manifold and the sprinklers it feeds, one at least, handed to it as a list of their ids.</summary>
public sealed partial class Manifold : Aggregate<ManifoldId>, IBelongsTo<GuidShop>
{
    private Manifold() { }

    public string Name { get; private set; } = "";

    public HasMany<ManifoldSprinkler> Sprinklers { get; } = [];

    /// <summary>The sprinklers the last change was handed, as it was handed them.</summary>
    internal IReadOnlyList<SprinklerId> Handed { get; private set; } = [];

    public static Task<Manifold> Create(string name, IReadOnlyList<SprinklerId> sprinklers) => Create<Manifold>(() =>
    {
        var manifold = new Manifold();
        manifold.Update(name, sprinklers);
        return manifold;
    });

    public void Update(string name, IReadOnlyList<SprinklerId> sprinklers)
    {
        if (sprinklers.Count == 0)
        {
            throw UnprocessableContent.Of(Problem.At(sprinklers, Rules.Required));
        }

        (Name, Handed) = (name, sprinklers);
        var ids = sprinklers.Distinct().ToList();
        Sprinklers.RemoveAll(fed => !ids.Contains(fed.Sprinkler.Id));
        Sprinklers.Add(ids.Where(id => !Sprinklers.Any(fed => fed.Sprinkler.Id == id)).Select(ManifoldSprinkler.Of));
    }

    /// <summary>A name of its own for the same list: read off the collection the ids are of.</summary>
    /// <param name="sprinklerIds">The sprinklers to keep.</param>
    public void Keep(SprinklerId[] sprinklerIds) => Sprinklers.RemoveAll(fed => !sprinklerIds.Contains(fed.Sprinkler.Id));

    /// <summary>Nothing the manifold holds alike: its form starts with none.</summary>
    /// <param name="spares">The sprinklers to try.</param>
    public void Try(IEnumerable<SprinklerId> spares) => Handed = [.. spares];
}

/// <summary>A sprinkler a manifold feeds.</summary>
public sealed class ManifoldSprinkler : Entity<int>
{
    public BelongsTo<Sprinkler> Sprinkler { get; private set; }

    internal static ManifoldSprinkler Of(SprinklerId sprinkler) => new() { Sprinkler = sprinkler };
}
