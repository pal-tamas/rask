using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>How a parcel was sent, stored as its name.</summary>
public enum OverlapRoute
{
    Sea,
    Road,
}

/// <summary>What a parcel cost, in columns of its own.</summary>
public sealed class OverlapPrice
{
    public decimal Amount { get; set; }

    public string Currency { get; set; } = "";
}

/// <summary>One line of a parcel, in a JSON document of them.</summary>
public sealed class OverlapLine
{
    public string What { get; set; } = "";
}

/// <summary>A parcel as the release before maps it: a required column of every kind, all of which this release leaves.</summary>
public sealed class OverlapParcelRow
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Label { get; set; } = "";

    public string Note { get; set; } = "";

    public int Pieces { get; set; }

    public long Grams { get; set; }

    public decimal Volume { get; set; }

    public double Slope { get; set; }

    public bool Fragile { get; set; }

    public Guid Courier { get; set; }

    public DateTime ArrivedAt { get; set; } = new(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

    public required Moment SeenAt { get; set; }

    public DateOnly DueOn { get; set; }

    public TimeOnly OpensAt { get; set; }

    public OverlapRoute Route { get; set; }

    public OverlapRoute Rank { get; set; }

    public byte[] Seal { get; set; } = [];

    public List<string> Tags { get; set; } = [];

    public OverlapPrice Price { get; set; } = new();

    public List<OverlapLine> Lines { get; set; } = [];

    public string? Remark { get; set; }

    /// <summary>A column with a default the app stated.</summary>
    public int Priority { get; set; } = 5;
}

/// <summary>A row seeded by the release before, with a text this release does not seed.</summary>
public sealed class OverlapKindRow
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = "";

    public string Hint { get; set; } = "";
}

/// <summary>A seeded table this release does not have.</summary>
public sealed class OverlapBadgeRow
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = "";
}

/// <summary>A table this release does not have, its name taken once.</summary>
public sealed class OverlapTagRow
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name { get; set; } = "";

    public OverlapPrice Fee { get; set; } = new();

    public List<OverlapLine> Lines { get; set; } = [];

    public bool Active { get; set; }
}

/// <summary>What a ticket names.</summary>
public sealed class OverlapDepotRow
{
    public Guid Id { get; set; } = Guid.NewGuid();
}

/// <summary>A ticket whose columns no made-up value fits: the depot it names, a number taken once, a grade a check reads.</summary>
public sealed class OverlapTicketRow
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid DepotId { get; set; }

    public int Number { get; set; }

    public int Grade { get; set; } = 1;
}

/// <summary>The parcel now: its label under a new column, and nothing else of what it was.</summary>
public sealed class OverlapParcel : Aggregate<Guid>
{
    private OverlapParcel() { } // EF materialization

    public string Label { get; private set; } = "";

    internal static OverlapParcel Labelled(string label) => new() { Label = label };

    internal void Relabel(string label) => Label = label;
}

/// <summary>The kind now: a seeded aggregate, which gains the Version every aggregate has and loses its hint.</summary>
public sealed class OverlapKind : Aggregate<Guid>
{
    private OverlapKind() { } // EF materialization

    public string Name { get; private set; } = "";

    internal static OverlapKind Named(string name) => new() { Name = name };

    internal void Rename(string name) => Name = name;
}

/// <summary>The ticket now, none of its columns left.</summary>
public sealed class OverlapTicket : Aggregate<Guid>
{
    private OverlapTicket() { } // EF materialization

    internal static OverlapTicket Blank() => new();
}

/// <summary>The two mappings: the release before's, and this one's.</summary>
internal static class OverlapModel
{
    public const string Schema = "rask_overlap";

    public static readonly Guid Diesel = Guid.Parse("0190c0de-0000-7000-8000-000000000001");

    public static readonly Guid Petrol = Guid.Parse("0190c0de-0000-7000-8000-000000000002");

    public static readonly Guid Heavy = Guid.Parse("0190c0de-0000-7000-8000-000000000003");

    public static void Before(ModelBuilder modelBuilder, bool sqlite)
    {
        modelBuilder.HasDefaultSchema(sqlite ? null : Schema);
        modelBuilder.Entity<OverlapParcelRow>(b =>
        {
            b.ToTable("overlap_parcels");
            b.Property(p => p.Label).HasColumnName("label");
            b.Property(p => p.Volume).HasPrecision(12, 3);
            b.Property(p => p.Route).HasConversion<string>().HasMaxLength(16);
            b.Property(p => p.Priority).HasDefaultValueSql("5");
            ValueObjectColumn.MapMoment(b.Property(p => p.SeenAt));
            b.ComplexProperty(p => p.Price, static price => price.Property(p => p.Amount).HasPrecision(12, 2));
            b.ComplexCollection(p => p.Lines, static lines => lines.ToJson("lines"));
        });
        modelBuilder.Entity<OverlapKindRow>().ToTable("overlap_kinds").HasData(
            new OverlapKindRow { Id = Diesel, Name = "Diesel", Hint = "black pump" },
            new OverlapKindRow { Id = Petrol, Name = "Petrol", Hint = "green pump" });
        modelBuilder.Entity<OverlapBadgeRow>().ToTable("overlap_badges").HasData(new OverlapBadgeRow { Id = Heavy, Name = "Heavy" });
        modelBuilder.Entity<OverlapTagRow>(b =>
        {
            b.ToTable("overlap_tags");
            b.Property(t => t.Name).HasMaxLength(40);
            b.HasIndex(t => t.Name).IsUnique();
            b.ComplexProperty(t => t.Fee, static fee => fee.Property(p => p.Amount).HasPrecision(12, 2));
            b.ComplexCollection(t => t.Lines, static lines => lines.ToJson("lines"));
        });
        modelBuilder.Entity<OverlapDepotRow>().ToTable("overlap_depots");
        modelBuilder.Entity<OverlapTicketRow>(b =>
        {
            b.ToTable("overlap_tickets", static t => t.HasCheckConstraint("ck_overlap_tickets_grade", "grade > 0"));
            b.Property(t => t.Grade).HasColumnName("grade");
            b.HasIndex(t => t.Number).IsUnique();
            b.HasOne<OverlapDepotRow>().WithMany().HasForeignKey(t => t.DepotId);
        });
        modelBuilder.ApplyRaskConventions();
    }

    public static void Now(ModelBuilder modelBuilder, bool sqlite)
    {
        modelBuilder.HasDefaultSchema(sqlite ? null : Schema);
        modelBuilder.Entity<OverlapParcel>(b =>
        {
            b.ToTable("overlap_parcels");
            b.Property(p => p.Label).HasColumnName("title");
        });
        modelBuilder.Entity<OverlapKind>().ToTable("overlap_kinds").HasData(new { Id = Diesel, Name = "Diesel" }, new { Id = Petrol, Name = "Petrol" });
        modelBuilder.Entity<OverlapDepotRow>().ToTable("overlap_depots");
        modelBuilder.Entity<OverlapTicket>().ToTable("overlap_tickets");
        modelBuilder.ApplyRaskConventions();
    }
}

/// <summary>The release before.</summary>
public sealed class OverlapBeforeContext(DbContextOptions<OverlapBeforeContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) => ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) => OverlapModel.Before(modelBuilder, Database.IsSqlite());
}

/// <summary>This release, scaffolding its migration over the release before's snapshot.</summary>
public sealed class OverlapExpandContext(DbContextOptions<OverlapExpandContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) => ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) => OverlapModel.Now(modelBuilder, Database.IsSqlite());
}

/// <summary>This release as it runs, on that migration's snapshot, and scaffolds the next.</summary>
public sealed class OverlapNowContext(DbContextOptions<OverlapNowContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) => ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder) => OverlapModel.Now(modelBuilder, Database.IsSqlite());
}
