using Microsoft.EntityFrameworkCore;
using Rask.Values;

namespace Rask.Data.Tests.Quays;

/// <summary>A tower that shows one lamp at least and is climbed by one step at least.</summary>
public sealed partial class SignalTower : Aggregate<SignalTowerId>
{
    public string Name { get; private set; } = "";

    public Moment? ArchivedAt { get; }

    public BelongsToOneOrMany<QuayLamp> Lamps { get; } = [];

    public HasOneOrMany<TowerStep> Steps { get; } = [];

    public static Task<SignalTower> Create(string name, IReadOnlyList<QuayLampId> lamps, IReadOnlyList<string> steps) => Create<SignalTower>(() =>
    {
        var tower = new SignalTower { Name = name };
        tower.Lamps.Set(lamps);
        tower.Steps.Add(steps.Select(TowerStep.Of));
        return tower;
    });

    public void Show(IReadOnlyList<QuayLampId> lamps) => Lamps.Set(lamps);

    public void Swap(QuayLampId lamp)
    {
        Lamps.Clear();
        Lamps.Add(lamp);
    }

    /// <summary>Takes the lamps away whatever the list says of itself, as a rule of the tower's own might.</summary>
    public void Darken() => Lamps.Clear();

    public void Fell() => Steps.Clear();

    public void Rename(string name) => Name = name;

    public void Retire()
    {
        Lamps.Clear();
        base.Archive();
    }

    public new void Archive() => base.Archive();

    public new void Restore() => base.Restore();

    public new void Delete() => base.Delete();
}

/// <summary>A step of a tower, a part of it.</summary>
public sealed partial class TowerStep : Entity<TowerStepId>
{
    public string Tread { get; private set; } = "";

    internal static TowerStep Of(string tread) => new() { Tread = tread };
}

/// <summary>A pier written by its generated requests: the lamps of one list at least, any of the spare ones, and one plank at least.</summary>
public sealed partial class LitPier : Aggregate<LitPierId>
{
    public string Name { get; private set; } = "";

    public BelongsToOneOrMany<QuayLamp> Lamps { get; } = [];

    public BelongsToMany<QuayLamp> Spares { get; } = [];

    public HasOneOrMany<PierPlank> Planks { get; } = [];

    public static Task<LitPier> Create(CreateRequest r) => Create<LitPier>(r);

    public void Update(UpdateRequest r) => base.Update(r);

    /// <summary>A step handed the ids itself: its list is required as the pier's own is.</summary>
    /// <param name="lamps">The lamps from now on.</param>
    public void Relight(IReadOnlyList<QuayLampId> lamps) => Lamps.Set(lamps);
}

/// <summary>A plank of a pier.</summary>
public sealed partial class PierPlank : Entity<PierPlankId>
{
    public string Wood { get; private set; } = "";
}
