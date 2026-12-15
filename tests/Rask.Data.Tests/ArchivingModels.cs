using Microsoft.AspNetCore.Authorization;

// Kept out of Rask.Data.Tests for the compile time the namespace's many models cost a query (ReverseNavigationReadTests).
namespace Rask.Data.QueryHeavy.Archiving;

/// <summary>
/// A fleet: the tenant the archive tests archive. This assembly says no ITenant, so each test names it to CurrentRows
/// as the generated registration would — a shared aggregate otherwise, archived by an administrator alone.
/// </summary>
public sealed class Fleet : Aggregate<Guid>, IVersioned, IUpdatable
{
    private Fleet() { }

    public Timestamp? ArchivedAt { get; }

    public new void Archive() => base.Archive();

    public new void Restore() => base.Restore();

    public string Name { get; private set; } = "";

    public static Fleet Named(string name) => new() { Name = name };

    public void Rename(string name) => Name = name;
}

/// <summary>A fleet's freighter, written by its dispatchers — who archive and restore it as they update it.</summary>
[Authorize(Roles = "Dispatcher")]
public sealed class Freighter : Aggregate<Guid>, IVersioned, IBelongsTo<Fleet>
{
    private readonly List<Dolly> _dollies = [];

    private Freighter() { }

    public Timestamp? ArchivedAt { get; }

    public new void Archive() => base.Archive();

    public new void Restore() => base.Restore();

    public string Plate { get; private set; } = "";

    public IReadOnlyList<Dolly> Dollies => _dollies;

    public static Freighter Plated(string plate, params string[] dollies)
    {
        var freighter = new Freighter { Plate = plate };
        freighter._dollies.AddRange(dollies.Select(Dolly.Labelled));
        return freighter;
    }

    public void Repaint(string plate) => Plate = plate;

    public void Retire(string dolly) => _dollies.Single(t => t.Label == dolly).Archive();

    public void Recall(string dolly) => _dollies.Single(t => t.Label == dolly).Restore();
}

/// <summary>A freighter's dolly: archived and restored through its own openers, by its freighter, never on its own.</summary>
public sealed class Dolly : Entity<Guid>
{
    private Dolly() { }

    public Timestamp? ArchivedAt { get; }

    // Opened to its freighter alone: a child is archived by its aggregate.
    internal new void Archive() => base.Archive();

    internal new void Restore() => base.Restore();

    public string Label { get; private set; } = "";

    internal static Dolly Labelled(string label) => new() { Label = label };
}

/// <summary>A fleet's trip, made by one freighter: the old record that still names it once it is archived.</summary>
public sealed class Errand : Aggregate<Guid>, IBelongsTo<Fleet>
{
    private Errand() { }

    public Guid FreighterId { get; private set; }

    public string Route { get; private set; } = "";

    public static Errand By(Guid freighter, string route) => new() { FreighterId = freighter, Route = route };
}

/// <summary>A fuel grade every fleet shares: an administrator's to archive.</summary>
public sealed class FuelGrade : Aggregate<Guid>, IVersioned, IUpdatable
{
    private FuelGrade() { }

    public Timestamp? ArchivedAt { get; }

    public new void Archive() => base.Archive();

    public new void Restore() => base.Restore();

    public string Name { get; private set; } = "";

    public static FuelGrade Named(string name) => new() { Name = name };

    public void Rename(string name) => Name = name;
}

/// <summary>A dock that declares no ArchivedAt: it opens Archive() all the same, and cannot be archived.</summary>
public sealed class Wharf : Aggregate<Guid>, IVersioned
{
    private Wharf() { }

    public string Berth { get; private set; } = "";

    public static Wharf At(string berth) => new() { Berth = berth };

    public new void Archive() => base.Archive();
}

/// <summary>A carton whose ArchivedAt is its own business: private, and still stamped, filtered and read-only.</summary>
public sealed class Carton : Aggregate<Guid>, IVersioned
{
    private Carton() { }

    private Timestamp? ArchivedAt { get; }

    public string Label { get; private set; } = "";

    public static Carton Labelled(string label) => new() { Label = label };

    public new void Archive() => base.Archive();

    public new void Restore()
    {
        if (ArchivedAt is not null)
        {
            base.Restore();
        }
    }

    public void Relabel(string label) => Label = label;
}

/// <summary>
/// A seaport: a tenant that declares ArchivedAt and opens neither Archive() nor Restore() — it is closed by an operation
/// of its own, and archived all the same. Named to CurrentRows by the test, as the generated registration would.
/// </summary>
public sealed class Seaport : Aggregate<Guid>, IVersioned
{
    private Seaport() { }

    public Timestamp? ArchivedAt { get; }

    public string Name { get; private set; } = "";

    public static Seaport Named(string name) => new() { Name = name };

    public void Close() => Archive();
}

/// <summary>A seaport's pontoon: written in its seaport, so refused once the seaport is closed.</summary>
public sealed class Pontoon : Aggregate<Guid>, IBelongsTo<Seaport>
{
    private Pontoon() { }

    public string Label { get; private set; } = "";

    public static Pontoon Labelled(string label) => new() { Label = label };
}
