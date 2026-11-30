using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Background.Tests;

/// <summary>A sign-in that expires: what a prune clears once its time has passed.</summary>
public sealed class Login : Aggregate<Guid>
{
    private Login() { }

    public DateTime ExpiresAt { get; private set; }

    public static Login Until(DateTime expiresAt) => new() { Id = Guid.CreateVersion7(), ExpiresAt = expiresAt };
}

/// <summary>A receipt kept for a while after it was issued: what a prune with a <c>keep</c> clears.</summary>
public sealed class Receipt : Aggregate<Guid>
{
    private Receipt() { }

    public DateTime IssuedAt { get; private set; }

    public static Receipt Issued(DateTime at) => new() { Id = Guid.CreateVersion7(), IssuedAt = at };
}

/// <summary>The tenant a <see cref="Visit" /> belongs to.</summary>
public sealed class PruneShop : Aggregate<Guid>
{
    private PruneShop() { }

    public static PruneShop Open() => new() { Id = Guid.CreateVersion7() };
}

/// <summary>A tenant's row, pruned across every tenant.</summary>
public sealed class Visit : Aggregate<Guid>, IBelongsTo<PruneShop>
{
    private Visit() { }

    public bool Old { get; private set; }

    public static Visit Of(bool old) => new() { Id = Guid.CreateVersion7(), Old = old };
}

/// <summary>A soft-deleted aggregate: its prune removes the stamped rows for good.</summary>
public sealed class Draft : Aggregate<Guid>, ISoftDeletes
{
    private Draft() { }

    public string Name { get; private set; } = "";

    public static Draft Named(string name) => new() { Id = Guid.CreateVersion7(), Name = name };
}

/// <summary>An aggregate whose delete a handler hears: a statement would skip it, so its prune is refused.</summary>
public sealed class HookedRow : Aggregate<Guid>
{
    private HookedRow() { }

    // Its delete is heard, so a bulk prune — which raises nothing — would skip the handler.
    [Immediate]
    static Task On(HookedRowDeleted e) => Task.CompletedTask;
}

/// <summary>An aggregate whose ValidateDelete() asks each row: its prune is refused too.</summary>
public sealed class CheckedRow : Aggregate<Guid>
{
    private CheckedRow() { }
}

/// <summary>The prunes, as an app's aggregates declare them.</summary>
public sealed class PruneContext(DbContextOptions<PruneContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.AddRaskJobs();
        modelBuilder.Entity<Login>().Prune(l => l.ExpiresAt < Clock.Now.UtcDateTime, batchSize: 2).Every(TimeSpan.FromHours(1)).RunOnFirstStart();
        modelBuilder.Entity<Visit>().Prune(v => v.Old).Daily.At(3, 0);
        modelBuilder.Entity<Draft>().Prune(d => d.DeletedAt != null).Weekly.On(DayOfWeek.Sunday).At(4, 0);
        modelBuilder.Entity<Receipt>().Prune((r, keep) => r.IssuedAt < Clock.Now.UtcDateTime - keep, keep: TimeSpan.FromDays(30));
    }
}

/// <summary>A prune with no schedule step after it.</summary>
public sealed class UnscheduledPruneContext(DbContextOptions<UnscheduledPruneContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.AddRaskJobs();
        modelBuilder.Entity<Login>().Prune(l => l.ExpiresAt < Clock.Now.UtcDateTime);
    }
}

/// <summary>A prune of an aggregate with an OnDelete() hook.</summary>
public sealed class HookedPruneContext(DbContextOptions<HookedPruneContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.AddRaskJobs();
        modelBuilder.Entity<HookedRow>().Prune(_ => true).Daily.At(3, 0);
    }
}

/// <summary>A prune of an aggregate with a ValidateDelete().</summary>
public sealed class CheckedPruneContext(DbContextOptions<CheckedPruneContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.AddRaskJobs();
        modelBuilder.Entity<CheckedRow>().Prune(_ => true).Daily.At(3, 0);
    }
}
