using Microsoft.AspNetCore.Authorization;

// Kept out of Rask.Data.Tests for the compile time the namespace's many models cost a query (ReverseNavigationReadTests).
namespace Rask.Data.QueryHeavy.Archiving;

/// <summary>
/// A haulier: the tenant the archive tests archive. This assembly says no ITenant, so each test names it to CurrentRows
/// as the generated registration would — a shared aggregate otherwise, archived by an administrator alone.
/// </summary>
public sealed class Haulier : Aggregate<Guid>, IVersioned, IUpdatable, IArchivable
{
    private Haulier() { }

    public string Name { get; private set; } = "";

    public static Haulier Named(string name) => new() { Name = name };

    public void Rename(string name) => Name = name;
}

/// <summary>A haulier's lorry, written by its dispatchers — who archive and restore it as they update it.</summary>
[Authorize(Roles = "Dispatcher")]
public sealed class Lorry : Aggregate<Guid>, IVersioned, IUpdatable, IArchivable, IBelongsTo<Haulier>
{
    private readonly List<Trailer> _trailers = [];

    private Lorry() { }

    public string Plate { get; private set; } = "";

    public IReadOnlyList<Trailer> Trailers => _trailers;

    public static Lorry Plated(string plate, params string[] trailers)
    {
        var lorry = new Lorry { Plate = plate };
        lorry._trailers.AddRange(trailers.Select(Trailer.Labelled));
        return lorry;
    }

    public void Repaint(string plate) => Plate = plate;

    public void Retire(string trailer) => _trailers.Single(t => t.Label == trailer).Archive();

    public void Recall(string trailer) => _trailers.Single(t => t.Label == trailer).Restore();
}

/// <summary>A lorry's trailer: archived and restored by its lorry, never on its own.</summary>
public sealed class Trailer : Entity<Guid>, IArchivable
{
    private Trailer() { }

    public string Label { get; private set; } = "";

    internal static Trailer Labelled(string label) => new() { Label = label };
}

/// <summary>A haulier's trip, made by one lorry: the old record that still names it once it is archived.</summary>
public sealed class Trip : Aggregate<Guid>, IBelongsTo<Haulier>
{
    private Trip() { }

    public Guid LorryId { get; private set; }

    public string Route { get; private set; } = "";

    public static Trip By(Guid lorry, string route) => new() { LorryId = lorry, Route = route };
}

/// <summary>A fuel grade every haulier shares: an administrator's to archive.</summary>
public sealed class FuelGrade : Aggregate<Guid>, IVersioned, IUpdatable, IArchivable
{
    private FuelGrade() { }

    public string Name { get; private set; } = "";

    public static FuelGrade Named(string name) => new() { Name = name };

    public void Rename(string name) => Name = name;
}
