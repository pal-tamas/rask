using BenchmarkDotNet.Attributes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Benchmarks;

// What a reference to another aggregate costs per row, held by hand (`VehicleId? VehicleId`, the shape an app moves from)
// and as a BelongsTo (its column read and written through the entity's indexer): a list page's untracked read, and a
// tracked read saved with nothing changed — the change detection every save runs over the rows it holds.
[MemoryDiagnoser]
public class ReferenceMaterializationBenchmarks
{
    private SqliteConnection? _connection;
    private DbContextOptions<HaulContext>? _options;

    [Params(1000)]
    public int Rows { get; set; }

    [GlobalSetup]
    public void Setup()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<HaulContext>().UseSqlite(_connection).Options;

        using var db = new HaulContext(_options);
        db.Database.EnsureCreated();
        var truck = Truck.Of();
        db.Add(truck);
        db.AddRange(Enumerable.Range(0, Rows).Select(_ => HandHaul.Of(truck.Id)));
        db.AddRange(Enumerable.Range(0, Rows).Select(_ => Haul.Of(truck.Id)));
        db.SaveChanges();
    }

    [GlobalCleanup]
    public void Cleanup() => _connection.Dispose();

    [Benchmark(Baseline = true)]
    public int LoadHeldByHand()
    {
        using var db = new HaulContext(_options);
        return db.Set<HandHaul>().AsNoTracking().ToList().Count;
    }

    [Benchmark]
    public int LoadBelongsTo()
    {
        using var db = new HaulContext(_options);
        return db.Set<Haul>().AsNoTracking().ToList().Count;
    }

    [Benchmark]
    public int SaveUnchangedHeldByHand()
    {
        using var db = new HaulContext(_options);
        db.Set<HandHaul>().ToList();
        return db.SaveChanges();
    }

    [Benchmark]
    public int SaveUnchangedBelongsTo()
    {
        using var db = new HaulContext(_options);
        db.Set<Haul>().ToList();
        return db.SaveChanges();
    }
}

public readonly partial record struct TruckId(Guid Value);

public sealed class Truck : Aggregate<TruckId>
{
    private Truck() { }

    public static Truck Of() => new() { Id = TruckId.Create() };
}

public sealed class HandHaul : Aggregate<Guid>
{
    private HandHaul() { }

    public TruckId? TruckId { get; private set; }

    public static HandHaul Of(TruckId truck) => new() { Id = Uuid.Create(), TruckId = truck };
}

public sealed class Haul : Aggregate<Guid>
{
    private Haul() { }

    public BelongsTo<Truck>? Truck { get; private set; }

    public static Haul Of(TruckId truck) => new() { Id = Uuid.Create(), Truck = truck };
}

public sealed class HaulContext(DbContextOptions<HaulContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Truck>();
        modelBuilder.Entity<HandHaul>().HasOne<Truck>().WithMany().HasForeignKey(h => h.TruckId);
        modelBuilder.Entity<Haul>();
        modelBuilder.ApplyRaskConventions();
    }
}
