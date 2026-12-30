using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Rask.Data.Tests;

public enum StandKind
{
    Manual,
    Stand,
}

/// <summary>A stand's reading, whose computed columns each say one thing the C# subset can.</summary>
public sealed class StandReading
{
    public static readonly Expression<Func<StandReading, int>> CountedAtIs = r => r.ModifiedShelf ?? r.Shelf;
    public static readonly Expression<Func<StandReading, string>> NameIs = r => r.Year + "." + r.Month;
    public static readonly Expression<Func<StandReading, string>> LabelIs = r => r.Note + "#" + r.ModifiedShelf;
    public static readonly Expression<Func<StandReading, bool>> MovedIs = r => r.ModifiedShelf != null && r.ModifiedShelf != r.Shelf;
    public static readonly Expression<Func<StandReading, bool>> SameShelfIs = r => r.ModifiedShelf == r.Shelf;
    public static readonly Expression<Func<StandReading, int>> SpreadIs = r => Math.Abs(r.Shelf - r.ModifiedShelf.GetValueOrDefault()) % 7;
    public static readonly Expression<Func<StandReading, string>> SizeIs = r => r.Litres * 2 > 100 ? "big" : r.Kind == StandKind.Stand ? "stand" : "small";

    public Guid Id { get; set; }

    public int Shelf { get; set; }

    public int? ModifiedShelf { get; set; }

    public int Year { get; set; }

    public int Month { get; set; }

    public string? Note { get; set; }

    public double Litres { get; set; }

    public StandKind Kind { get; set; }

    public int CountedAt { get; private set; }

    public string Name { get; private set; } = "";

    public string Label { get; private set; } = "";

    public bool Moved { get; private set; }

    public bool SameShelf { get; private set; }

    public int Spread { get; private set; }

    public string Size { get; private set; } = "";
}

/// <summary>A partner's grant: one live per partner, any number revoked.</summary>
public sealed class PartnerGrant
{
    public Guid Id { get; set; }

    public string Partner { get; set; } = "";

    public DateTime? RevokedAt { get; set; }

    public bool Active { get; set; }

    public StandKind Kind { get; set; }

    public int? Level { get; set; }
}

/// <summary>A yard, whose size and creation the database defaults for rows written without them.</summary>
public sealed class StorageYard
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";

    public int Size { get; set; }

    public StandKind Kind { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTime CountedAt { get; set; }
}

/// <summary>A shelf's number at the stand: 1 or more, though a legacy schema gives a row written without one 0.</summary>
public sealed partial record RailNumber(int Value) : Integer(Value, Min: 1);

/// <summary>When a stand was last told something, as the clock on the wall showed it.</summary>
public sealed partial record RailSent(DateTime Value) : Value;

/// <summary>A stand's rail, whose value objects take the database's defaults a legacy schema gives them.</summary>
public sealed class StandRail
{
    public Guid Id { get; set; }

    public RailNumber Number { get; set; }

    public RailSent Sent { get; set; }

    public bool Locked { get; set; }

    public DateTime SeenAt { get; set; }
}

/// <summary>The three declarations, on Rask's conventions.</summary>
public sealed class NeutralContext(DbContextOptions<NeutralContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<StandReading>(b =>
        {
            b.Computed(r => r.CountedAt, StandReading.CountedAtIs);
            b.Computed(r => r.Name, StandReading.NameIs);
            b.Computed(r => r.Label, StandReading.LabelIs);
            b.Computed(r => r.Moved, StandReading.MovedIs);
            b.Computed(r => r.SameShelf, StandReading.SameShelfIs);
            b.Computed(r => r.Spread, StandReading.SpreadIs);
            b.Computed(r => r.Size, StandReading.SizeIs);
        });
        modelBuilder.Entity<PartnerGrant>(b =>
        {
            b.HasIndex(g => g.Partner).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, "This partner already has a live grant.").Where(g => g.RevokedAt == null);
            b.HasIndex(g => g.Kind).Where(g => g.Active && g.Kind == StandKind.Stand);
            b.HasIndex(g => g.Level).Where(g => !g.Active && g.Level != null && g.Level != 3);
        });
        modelBuilder.Entity<StorageYard>(b =>
        {
            ConventionRegistry.DeclareDefault(typeof(StorageYard), nameof(StorageYard.Size), static () => 1000);
            ConventionRegistry.DeclareDefault(typeof(StorageYard), nameof(StorageYard.Kind), static () => StandKind.Stand);
            ConventionRegistry.DeclareClockDefault(typeof(StorageYard), nameof(StorageYard.CreatedAt), utcDateTime: false);
            ConventionRegistry.DeclareClockDefault(typeof(StorageYard), nameof(StorageYard.CountedAt), utcDateTime: true);
        });
        modelBuilder.Entity<StandRail>(b =>
        {
            // what an aggregate's generated Configure maps a one-value value object as
            ValueObjectColumn.Map<RailNumber, int>(b.Property(n => n.Number), v => v.Value);
            ValueObjectColumn.Map<RailSent, DateTime>(b.Property(n => n.Sent), v => v.Value);
            b.StoredDefault(n => n.Number, 0);
            ConventionRegistry.DeclareClockDefault(typeof(StandRail), nameof(StandRail.Sent), utcDateTime: true);
            ConventionRegistry.DeclareDefault(typeof(StandRail), nameof(StandRail.Locked), static () => false);
            ConventionRegistry.DeclareClockDefault(typeof(StandRail), nameof(StandRail.SeenAt), utcDateTime: true);
        });
    }
}

/// <summary>A context of one declaration the subset refuses, its model built afresh for each.</summary>
public sealed class RefusedContext(DbContextOptions<RefusedContext> options, Action<ModelBuilder> declare) : RaskDbContext(options)
{
    /// <summary>On SQLite, with a model cache that never hands one context's model to the next.</summary>
    public static RefusedContext Declaring(Action<ModelBuilder> declare) =>
        new(OptionsLayout.LikeAddDbContext<RefusedContext>()
            .UseSqlite("Data Source=:memory:")
            .ReplaceService<IModelCacheKeyFactory, EachContextItsOwnModel>()
            .Options, declare);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        declare(modelBuilder);
    }
}
