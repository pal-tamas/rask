using Microsoft.AspNetCore.Authorization;

// Kept out of Rask.Data.Tests for the compile time the namespace's many models cost a query (ReverseNavigationReadTests).
namespace Rask.Data.QueryHeavy.Archiving;

/// <summary>
/// A fleet: the tenant the archive tests archive. This assembly says no ITenant, so each test names it to CurrentRows
/// as the generated registration would — a shared aggregate otherwise, archived by an administrator alone.
/// </summary>
public sealed class Fleet : Aggregate<Guid>, IVersioned, IUpdatable, IArchivable
{
    private Fleet() { }

    public string Name { get; private set; } = "";

    public static Fleet Named(string name) => new() { Name = name };

    public void Rename(string name) => Name = name;
}

/// <summary>A fleet's freighter, written by its dispatchers — who archive and restore it as they update it.</summary>
[Authorize(Roles = "Dispatcher")]
public sealed class Freighter : Aggregate<Guid>, IVersioned, IArchivable, IBelongsTo<Fleet>
{
    private readonly List<Dolly> _dollies = [];

    private Freighter() { }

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

/// <summary>A freighter's dolly: archived and restored by its freighter, never on its own.</summary>
public sealed class Dolly : Entity<Guid>, IArchivable
{
    private Dolly() { }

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
public sealed class FuelGrade : Aggregate<Guid>, IVersioned, IUpdatable, IArchivable
{
    private FuelGrade() { }

    public string Name { get; private set; } = "";

    public static FuelGrade Named(string name) => new() { Name = name };

    public void Rename(string name) => Name = name;
}
