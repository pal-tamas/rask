using BenchmarkDotNet.Attributes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;
using Rask.Data;

namespace Rask.Benchmarks;

// What a save of one changed aggregate costs with Rask's whole interceptor chain: before the lifecycle events
// (the chain without them), with them and nothing hearing (must cost nothing more), and with an XUpdated heard.
[MemoryDiagnoser]
public class LifecycleEventSaveBenchmarks
{
    private SqliteConnection _connection;
    private ServiceProvider _services;
    private DbContextOptions<LifecycleBenchContext> _all;
    private DbContextOptions<LifecycleBenchContext> _withoutLifecycle;
    private int _round;

    [GlobalSetup]
    public void Setup()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _services = new ServiceCollection().AddRaskData().AddRaskCqrs().BuildServiceProvider();
        var chain = _services.GetServices<ISaveChangesInterceptor>().ToList();
        _all = Options(chain);
        _withoutLifecycle = Options([.. chain.Where(static i => i.GetType().Name != "LifecycleInterceptor")]);

        using var db = new LifecycleBenchContext(_all);
        db.Database.EnsureCreated();
        db.AddRange(BenchQuiet.Of("q"), BenchHeard.Of("h"));
        db.SaveChanges();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _services.Dispose();
        _connection.Dispose();
    }

    [Benchmark(Baseline = true)]
    public int Without_lifecycle_events() => Save<BenchQuiet>(_withoutLifecycle);

    [Benchmark]
    public int Unheard_lifecycle_events() => Save<BenchQuiet>(_all);

    [Benchmark]
    public int Heard_lifecycle_event() => Save<BenchHeard>(_all);

    private int Save<T>(DbContextOptions<LifecycleBenchContext> options)
        where T : BenchNote
    {
        using var db = new LifecycleBenchContext(options);
        var row = db.Set<T>().First();
        row.Write("note " + _round++);
        return db.SaveChanges();
    }

    private DbContextOptions<LifecycleBenchContext> Options(IEnumerable<IInterceptor> chain) =>
        new DbContextOptionsBuilder<LifecycleBenchContext>().UseSqlite(_connection).AddInterceptors(chain).Options;
}

public abstract class BenchNote : Aggregate<long>
{
    public string Note { get; private set; } = "";

    public void Write(string note) => Note = note;

    protected void Start(string note) => Note = note;
}

/// <summary>Nothing hears its lifecycle events.</summary>
public sealed class BenchQuiet : BenchNote
{
    private BenchQuiet() { }

    public static BenchQuiet Of(string note)
    {
        var row = new BenchQuiet();
        row.Start(note);
        return row;
    }
}

/// <summary>Its BenchHeardUpdated is heard, in memory.</summary>
public sealed class BenchHeard : BenchNote
{
    private BenchHeard() { }

    public static BenchHeard Of(string note)
    {
        var row = new BenchHeard();
        row.Start(note);
        return row;
    }

    [Immediate]
    static Task On(BenchHeardUpdated e) => Task.CompletedTask;
}

public sealed class LifecycleBenchContext(DbContextOptions<LifecycleBenchContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BenchQuiet>();
        modelBuilder.Entity<BenchHeard>();
        modelBuilder.ApplyRaskConventions();
    }
}
