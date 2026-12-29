namespace Rask.Data.Tests;

public readonly partial record struct NozzleId(Guid Value);

public readonly partial record struct CisternId(Guid Value);

/// <summary>A tenant's nozzle, which one cistern may feed.</summary>
public sealed class Nozzle : Aggregate<NozzleId>, IBelongsTo<GuidShop>
{
    private Nozzle() { }

    public string Name { get; private set; } = "";

    internal static Nozzle Fitted(string name) => new() { Name = name };
}

/// <summary>A cistern and the nozzles it feeds, one at least, handed to it as a list of their ids.</summary>
public sealed partial class Cistern : Aggregate<CisternId>, IBelongsTo<GuidShop>
{
    private Cistern() { }

    public string Name { get; private set; } = "";

    public HasMany<CisternNozzle> Nozzles { get; } = [];

    /// <summary>The nozzles the last change was handed, as it was handed them.</summary>
    internal IReadOnlyList<NozzleId> Handed { get; private set; } = [];

    public static Task<Cistern> Create(string name, IReadOnlyList<NozzleId> nozzles) => Create<Cistern>(() =>
    {
        var cistern = new Cistern();
        cistern.Update(name, nozzles);
        return cistern;
    });

    public void Update(string name, IReadOnlyList<NozzleId> nozzles)
    {
        if (nozzles.Count == 0)
        {
            throw UnprocessableContent.Of(Problem.At(nozzles, Rules.Required));
        }

        (Name, Handed) = (name, nozzles);
        var ids = nozzles.Distinct().ToList();
        Nozzles.RemoveAll(fed => !ids.Contains(fed.Nozzle.Id));
        Nozzles.Add(ids.Where(id => !Nozzles.Any(fed => fed.Nozzle.Id == id)).Select(CisternNozzle.Of));
    }

    /// <summary>A name of its own for the same list: read off the collection the ids are of.</summary>
    /// <param name="nozzleIds">The nozzles to keep.</param>
    public void Keep(NozzleId[] nozzleIds) => Nozzles.RemoveAll(fed => !nozzleIds.Contains(fed.Nozzle.Id));

    /// <summary>Nothing the cistern holds alike: its form starts with none.</summary>
    /// <param name="spares">The nozzles to try.</param>
    public void Try(IEnumerable<NozzleId> spares) => Handed = [.. spares];
}

/// <summary>A nozzle a cistern feeds.</summary>
public sealed class CisternNozzle : Entity<int>
{
    public BelongsTo<Nozzle> Nozzle { get; private set; }

    internal static CisternNozzle Of(NozzleId nozzle) => new() { Nozzle = nozzle };
}
