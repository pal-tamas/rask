using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests.NamingShapes;

// One model in two namings: Rask's own, and what an app had before it — EF Core's, and a few names stated by hand. Shared
// with Rask.Providers.E2E.Tests, which proves on SQL Server and PostgreSQL that moving from one to the other is renames.

public sealed record Odometer(int Start, int End);

public sealed class Shelf
{
    public int Id { get; set; }

    public int Number { get; set; }

    public string Label { get; set; } = "";
}

public sealed class Parcel
{
    public int Id { get; set; }

    public int ShelfId { get; set; }

    public Shelf? Shelf { get; set; }

    public DateTime CreatedAt { get; set; }

    public decimal Litres { get; set; }

    public int Flagged { get; set; }

    public Odometer Km { get; set; } = new(0, 0);
}

/// <summary>A row keyed by two columns.</summary>
public sealed class YardLevel
{
    public int YardId { get; set; }

    public DateTime CountedAt { get; set; }

    public int Litres { get; set; }
}

/// <summary>A reading whose key to its shelf is a shadow property: <c>ShelfId</c> in EF Core, <c>shelf_id</c> in Rask.</summary>
public sealed class Reading
{
    public int Id { get; set; }

    public Shelf? Shelf { get; set; }
}

public sealed class Address
{
    public string Street { get; set; } = "";
}

public sealed class Leg
{
    public int Id { get; set; }

    public int DrivenKm { get; set; }
}

/// <summary>An owner of one value in its own table, and of a list in a table of their own.</summary>
public sealed class Depot
{
    public int Id { get; set; }

    public Address Address { get; set; } = new();

    public List<Leg> Legs { get; set; } = [];
}

/// <summary>A hierarchy in one table, with its discriminator.</summary>
public class Rail
{
    public int Id { get; set; }

    public int Number { get; set; }
}

public sealed class IbcRail : Rail
{
    public int LitresLeft { get; set; }
}

/// <summary>Both sides of a many-to-many, with the join table EF Core makes.</summary>
public sealed class VehicleCategory
{
    public int Id { get; set; }

    public List<Vehicle> Vehicles { get; set; } = [];
}

public sealed class Vehicle
{
    public int Id { get; set; }

    public List<VehicleCategory> VehicleCategories { get; set; } = [];
}

public sealed class Person
{
    public int Id { get; set; }

    public string Name { get; set; } = "";
}

/// <summary>A class name long enough that its constraints' names pass PostgreSQL's 63 bytes.</summary>
public sealed class MonthlySupplyItemReturnForRefrigeratedParcelRefundClaimLine
{
    public int Id { get; set; }

    public int AgriculturalHoldingRegistrationNumberAssignedByTheAuthority { get; set; }
}

/// <summary>The model both namings map.</summary>
public static class NamingModel
{
    public static void Map(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Shelf>().HasAlternateKey(p => p.Number);
        modelBuilder.Entity<Parcel>(Parcel);
        modelBuilder.Entity<YardLevel>().HasKey(t => new { t.YardId, t.CountedAt });
        modelBuilder.Entity<Reading>().HasOne(r => r.Shelf).WithMany();
        modelBuilder.Entity<Depot>(depot =>
        {
            depot.OwnsOne(d => d.Address);
            depot.OwnsMany(d => d.Legs);
        });
        modelBuilder.Entity<Rail>();
        modelBuilder.Entity<IbcRail>();
        modelBuilder.Entity<VehicleCategory>().HasMany(c => c.Vehicles).WithMany(v => v.VehicleCategories);
        modelBuilder.Entity<Person>().HasIndex(p => p.Name);
        modelBuilder.Entity<MonthlySupplyItemReturnForRefrigeratedParcelRefundClaimLine>()
            .HasIndex(l => l.AgriculturalHoldingRegistrationNumberAssignedByTheAuthority);
    }

    private static void Parcel(EntityTypeBuilder<Parcel> parcel)
    {
        parcel.ComplexProperty(f => f.Km);
        parcel.HasIndex(f => f.CreatedAt);
        parcel.HasIndex(f => new { f.ShelfId, f.CreatedAt }).IsUnique();
        parcel.Property(f => f.Flagged).HasDefaultValue(0);
    }
}

/// <summary>The model named as Rask names it, through the conventions every Rask context applies.</summary>
public sealed class RaskNamedContext(DbContextOptions<RaskNamedContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) => NamingModel.Map(modelBuilder);
}

/// <summary>
///     The model as an app had it before: EF Core's names, the parcels stated by hand the way a Prisma schema names them.
/// </summary>
public sealed class LegacyNamedContext(DbContextOptions<LegacyNamedContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        NamingModel.Map(modelBuilder);
        modelBuilder.Entity<Parcel>(parcel =>
        {
            parcel.ToTable("Parcel");
            parcel.Property(f => f.ShelfId).HasColumnName("shelfId");
            parcel.Property(f => f.CreatedAt).HasColumnName("createdAt");
            parcel.HasIndex(f => f.CreatedAt).HasDatabaseName("Parcel_createdAt_idx");
            parcel.HasKey(f => f.Id).HasName("Parcel_pkey");
        });
    }
}
