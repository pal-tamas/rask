using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

// A harbour's lantern: only a keeper writes it — its generated Create and Update, its Delete, its steps and every save —
// while a lamplighter lights it through its own entry (WriteRolesTests).
public sealed class Lantern : Aggregate<Guid>, IVersioned, IUpdatable, IDeletable
{
    private Lantern() { } // EF materialization

    [Required, StringLength(20)]
    public string Name { get; private set; } = "";

    public int Hours { get; private set; }

    public void Polish() => Name = Name.ToUpperInvariant();

    public void Light(int hours) => Hours = hours;

    public static void Configure(EntityTypeBuilder<Lantern> b)
    {
        b.Writes(roles: "Keeper");
        b.Operation(l => l.Light, roles: "Lamplighter");
    }
}

// What every aggregate the harbour owns is written by, said once on the trait.
[WrittenBy("Harbourmaster")]
public interface IHarbourOwned
{
    string Harbour => "North";
}

public sealed class Buoy : Aggregate<Guid>, IHarbourOwned
{
    private Buoy() { } // EF materialization

    [Required, StringLength(20)]
    public string Name { get; private set; } = "";
}
