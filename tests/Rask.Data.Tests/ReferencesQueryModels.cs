using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>A jetty's typed id over text: the house jetty's is known before any row is.</summary>
public readonly partial record struct JettyId(string Value);

/// <summary>A punt's typed id over a <see cref="Guid" />.</summary>
public readonly partial record struct PuntId(Guid Value);

/// <summary>What a save moved of the punts' moorings (ReferencesQueryTests).</summary>
public sealed record PuntsMoved(int Punts) : IEvent;

/// <summary>A jetty punts moor at: the aggregate they refer to.</summary>
public sealed class Jetty : Aggregate<JettyId>
{
    /// <summary>The jetty a punt calls home when it says nothing of its own.</summary>
    public static readonly JettyId HouseId = new("house");

    private Jetty() { } // EF materialization

    public string Name { get; private set; } = "";

    public static Jetty Named(string name, JettyId? id = null) => new() { Id = id ?? new JettyId(Guid.CreateVersion7().ToString()), Name = name };
}

/// <summary>A punt: moored at a jetty or none, where it was moored before, and the jetty it calls home.</summary>
public sealed class Punt : Aggregate<PuntId>
{
    private Punt() { } // EF materialization

    public string Name { get; private set; } = "";

    public References<Jetty>? MooredAt { get; private set; }

    public References<Jetty>? Previous { get; private set; }

    public References<Jetty>? Home { get; private set; }

    public static Punt Named(string name, Jetty? at = null, Jetty? previous = null) =>
        new() { Name = name, MooredAt = at, Previous = previous };

    public void MoveTo(Jetty jetty) => MooredAt = jetty;

    public static void Configure(EntityTypeBuilder<Punt> b)
    {
        b.Property(p => p.Home).HasDefaultValue(Jetty.HouseId);
        b.Projects(p => new { p.MooredAt }, changed => new PuntsMoved(changed.Count()));
    }

    public new void Delete() => base.Delete();
}

/// <summary>A rowboat: always kept at a jetty, the house jetty unless it says otherwise — a required reference's default.</summary>
public sealed class Rowboat : Aggregate<Guid>
{
    private Rowboat() { } // EF materialization

    public string Name { get; private set; } = "";

    public References<Jetty> KeptAt { get; private set; } = Jetty.HouseId;

    public static Rowboat Named(string name) => new() { Name = name };

    public static void Configure(EntityTypeBuilder<Rowboat> b) => b.Property(d => d.KeptAt).HasDefaultValue(Jetty.HouseId);
}
