#pragma warning disable RASK014 // a benchmark-defined Component subclass has no generated factory
using BenchmarkDotNet.Attributes;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Live;
using Rask.Core.Querying;
using Rask.Data;

namespace Rask.Benchmarks;

// What announcing every committed save process-wide costs (IBroadcasts is gone: every aggregate is announced): one changed
// aggregate saved through Rask's whole interceptor chain without the announcer (the baseline), with it and no open page
// reading anything (the common case off the live pages), with an open page reading another type, and with one reading
// this type — the save that does announce. Saves per second is 1 / Mean.
[MemoryDiagnoser]
public class SaveAnnounceBenchmarks
{
    private SqliteConnection _connection;
    private ServiceProvider _services;
    private DbContextOptions<AnnounceBenchContext> _all;
    private DbContextOptions<AnnounceBenchContext> _withoutAnnouncer;
    private int _round;

    [GlobalSetup]
    public void Setup()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _services = new ServiceCollection().AddRaskData().BuildServiceProvider();
        var chain = _services.GetServices<ISaveChangesInterceptor>().ToList();
        _all = Options(chain);
        _withoutAnnouncer = Options([.. chain.Where(static i => i.GetType().Name != "DataChangesInterceptor")]);

        using var db = new AnnounceBenchContext(_all);
        db.Database.EnsureCreated();
        db.AddRange(AnnouncedNote.Of("a"), OtherNote.Of("b"));
        db.SaveChanges();
    }

    [GlobalCleanup]
    public void Cleanup()
    {
        _services.Dispose();
        _connection.Dispose();
    }

    [Benchmark(Baseline = true)]
    public int Without_the_announcer() => Save(_withoutAnnouncer);

    [Benchmark]
    public int Announcer_and_no_open_page() => Save(_all);

    [Benchmark]
    public int Announcer_and_a_page_reading_another_type()
    {
        var page = new Page();
        LiveQueries.Add(page, Other);
        try
        {
            return Save(_all);
        }
        finally
        {
            LiveQueries.Remove(page, Other);
        }
    }

    [Benchmark]
    public int Announcer_and_a_page_reading_this_type()
    {
        var page = new Page();
        LiveQueries.Add(page, Announced);
        try
        {
            return Save(_all);
        }
        finally
        {
            LiveQueries.Remove(page, Announced);
        }
    }

    private static readonly Type[] Announced = [typeof(AnnouncedNote)];
    private static readonly Type[] Other = [typeof(OtherNote)];

    private int Save(DbContextOptions<AnnounceBenchContext> options)
    {
        using var db = new AnnounceBenchContext(options);
        var row = db.Set<AnnouncedNote>().First();
        row.Write("note " + _round++);
        return db.SaveChanges();
    }

    private DbContextOptions<AnnounceBenchContext> Options(IEnumerable<IInterceptor> chain) =>
        new DbContextOptionsBuilder<AnnounceBenchContext>().UseSqlite(_connection).AddInterceptors(chain).Options;

    // An open page's query: told of each save it reads, and does nothing with it.
    private sealed class Page : ILiveQuery
    {
        public Component Owner { get; } = new Blank();

        public bool Hears(object e) => false;

        public void Outdated(long change, DateTimeOffset at)
        {
        }

        public void Forget()
        {
        }

        public void Leave()
        {
        }

        public Task Reload() => Task.CompletedTask;

        public Task Heard(DateTimeOffset at) => Task.CompletedTask;

        public Task ReadOwed() => Task.CompletedTask;

        public object? Shown => null;

        public long ShownAt => 0;

        public IReadOnlyList<ShownNote>? Notes => null;

        public void Note(ShownNote note)
        {
            // Nothing is shown here: no page reads through it.
        }

        private sealed class Blank : Component;
    }
}

/// <summary>The aggregate the benchmark saves: it says nothing, and is announced.</summary>
public sealed class AnnouncedNote : Aggregate<long>
{
    private AnnouncedNote() { }

    public string Note { get; private set; } = "";

    public static AnnouncedNote Of(string note) => new() { Note = note };

    public void Write(string note) => Note = note;
}

/// <summary>Another aggregate, which a page may read while the benchmark saves the first.</summary>
public sealed class OtherNote : Aggregate<long>
{
    private OtherNote() { }

    public string Note { get; private set; } = "";

    public static OtherNote Of(string note) => new() { Note = note };
}

public sealed class AnnounceBenchContext(DbContextOptions<AnnounceBenchContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AnnouncedNote>();
        modelBuilder.Entity<OtherNote>();
        modelBuilder.ApplyRaskConventions();
    }
}
