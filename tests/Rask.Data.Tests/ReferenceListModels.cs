using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests.Quays;

/// <summary>A chain of lights of one harbour, whose every step is written by hand over the lists it keeps.</summary>
public sealed partial class LightChain : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    public string Name { get; private set; } = "";

    public int Checks { get; private set; }

    [Display(Name = "Jelzőfény")]
    public BelongsToOneOrMany<HarbourLight> Lights { get; } = [];

    public BelongsToMany<HarbourLight> Spares { get; } = [];

    /// <summary>How many it has, spares included: read by a query as by C#.</summary>
    public int Total => Lights.Count + Spares.Count;

    public static Task<LightChain> Create(string name, IReadOnlyList<HarbourLightId> lights, IReadOnlyList<HarbourLightId> spares) => Create<LightChain>(() =>
    {
        var chain = new LightChain();
        chain.Update(name, lights, spares);
        return chain;
    });

    public void Update(string name, IReadOnlyList<HarbourLightId> lights, IReadOnlyList<HarbourLightId> spares)
    {
        Name = name;
        Lights.Set(lights);
        Spares.Set(spares);
    }

    /// <summary>The same list, named as the ids of the lights.</summary>
    /// <param name="lightIds">The lights from now on.</param>
    public void Swap(HarbourLightId[] lightIds) => Lights.Set(lightIds);

    public void Check() => Checks++;
}

/// <summary>A row of lights by its generated requests, which hold the same lists.</summary>
public sealed partial class LightRow : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    public const string InUse = "The light is in a row.";

    public string Name { get; private set; } = "";

    public BelongsToMany<HarbourLight> Lights { get; } = [];

    public static Task<LightRow> Create(CreateRequest r) => Create<LightRow>(r);

    public void Update(UpdateRequest r) => base.Update(r);

    public static void Configure(EntityTypeBuilder<LightRow> b) => b.Reference(r => r.Lights).OnDelete(InUse);
}
