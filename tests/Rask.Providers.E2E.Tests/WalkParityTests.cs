using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>A cask on a shelf, keyed by a plain Guid Rask gives it.</summary>
public sealed class Cask : Aggregate<Guid>, IVersioned
{
    private Cask() { } // EF materialization

    public string Shelf { get; private set; } = "";

    public static Cask On(string shelf) => new() { Shelf = shelf };

    public void MoveTo(string shelf) => Shelf = shelf;
}

/// <summary>A keg's id: a typed id over a Guid.</summary>
public readonly partial record struct KegId(Guid Value);

/// <summary>A keg on a shelf, keyed by its typed id.</summary>
public sealed class Keg : Aggregate<KegId>, IVersioned
{
    private Keg() { } // EF materialization

    public string Shelf { get; private set; } = "";

    public static Keg On(string shelf) => new() { Shelf = shelf };

    public void MoveTo(string shelf) => Shelf = shelf;
}

/// <summary>A pail on a shelf, numbered by the store.</summary>
public sealed class Pail : Aggregate<int>, IVersioned
{
    private Pail() { } // EF materialization

    public string Shelf { get; private set; } = "";

    public static Pail On(string shelf) => new() { Shelf = shelf };

    public void MoveTo(string shelf) => Shelf = shelf;
}

public sealed class WalkDbContext(DbContextOptions<WalkDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_walk";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<Cask>();
        modelBuilder.Entity<Keg>();
        modelBuilder.Entity<Pail>();
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     <c>X.Where(…).ForEach(…)</c> and <c>await foreach</c> over a Guid key, a typed id over a Guid and a store-numbered
///     key, on every provider: the pages are read after the last key of the one before in the database's own order of the
///     key, so a row the loop moves out of the query is neither skipped nor walked twice, however many pages there are.
/// </summary>
public abstract class WalkParityTests(ProviderLeg leg) : ParityTests<WalkDbContext>(leg)
{
    private const int Rows = 23;
    private const int Page = 5;
    private const int Others = 4;

    [Fact]
    public async Task ForEach_walks_every_Guid_keyed_row_once_while_it_moves_them_out_of_the_query()
    {
        RequireServer();
        await SeedAsync(Cask.On);
        using var bound = Bind();
        var seen = new List<Guid>();

        await Cask.Where(c => c.Shelf == "A").InPagesOf(Page).ForEach(c =>
        {
            seen.Add(c.Id);
            c.MoveTo("B");
        });

        Assert.Equal(Rows, seen.Distinct().Count());
        Assert.Equal(Rows, seen.Count);
        Assert.Equal((Rows, Others), await ShelvesAsync<Cask>(c => c.Shelf));
    }

    [Fact]
    public async Task Await_foreach_walks_every_Guid_keyed_row_once_while_it_moves_them_out_of_the_query()
    {
        RequireServer();
        await SeedAsync(Cask.On);
        using var bound = Bind();
        var seen = new List<Guid>();

        await foreach (var cask in Cask.Where(c => c.Shelf == "A").InPagesOf(Page))
        {
            seen.Add(cask.Id);
            cask.MoveTo("B");
            await cask.Save(cancellationToken: Ct);
        }

        Assert.Equal(Rows, seen.Distinct().Count());
        Assert.Equal(Rows, seen.Count);
        Assert.Equal((Rows, Others), await ShelvesAsync<Cask>(c => c.Shelf));
    }

    [Fact]
    public async Task ForEach_walks_every_row_of_a_typed_Guid_id_once_while_it_moves_them_out_of_the_query()
    {
        RequireServer();
        await SeedAsync(Keg.On);
        using var bound = Bind();
        var seen = new List<KegId>();

        await Keg.Where(k => k.Shelf == "A").InPagesOf(Page).ForEach(k =>
        {
            seen.Add(k.Id);
            k.MoveTo("B");
        });

        Assert.Equal(Rows, seen.Distinct().Count());
        Assert.Equal(Rows, seen.Count);
        Assert.Equal((Rows, Others), await ShelvesAsync<Keg>(k => k.Shelf));
    }

    [Fact]
    public async Task Await_foreach_walks_every_row_of_a_typed_Guid_id_once_while_it_moves_them_out_of_the_query()
    {
        RequireServer();
        await SeedAsync(Keg.On);
        using var bound = Bind();
        var seen = new List<KegId>();

        await foreach (var keg in Keg.Where(k => k.Shelf == "A").InPagesOf(Page))
        {
            seen.Add(keg.Id);
            keg.MoveTo("B");
            await keg.Save(cancellationToken: Ct);
        }

        Assert.Equal(Rows, seen.Distinct().Count());
        Assert.Equal(Rows, seen.Count);
        Assert.Equal((Rows, Others), await ShelvesAsync<Keg>(k => k.Shelf));
    }

    [Fact]
    public async Task ForEach_walks_every_int_keyed_row_once_in_key_order_while_it_moves_them_out_of_the_query()
    {
        RequireServer();
        await SeedAsync(Pail.On);
        using var bound = Bind();
        var seen = new List<int>();

        await Pail.Where(p => p.Shelf == "A").InPagesOf(Page).ForEach(p =>
        {
            seen.Add(p.Id);
            p.MoveTo("B");
        });

        Assert.Equal(Rows, seen.Distinct().Count());
        Assert.Equal(seen.Order().ToList(), seen);
        Assert.Equal((Rows, Others), await ShelvesAsync<Pail>(p => p.Shelf));
    }

    [Fact]
    public async Task Await_foreach_walks_every_int_keyed_row_once_in_key_order_while_it_moves_them_out_of_the_query()
    {
        RequireServer();
        await SeedAsync(Pail.On);
        using var bound = Bind();
        var seen = new List<int>();

        await foreach (var pail in Pail.Where(p => p.Shelf == "A").InPagesOf(Page))
        {
            seen.Add(pail.Id);
            pail.MoveTo("B");
            await pail.Save(cancellationToken: Ct);
        }

        Assert.Equal(Rows, seen.Distinct().Count());
        Assert.Equal(seen.Order().ToList(), seen);
        Assert.Equal((Rows, Others), await ShelvesAsync<Pail>(p => p.Shelf));
    }

    private protected override WalkDbContext Open() => Leg.Open<WalkDbContext>(o => new WalkDbContext(o));

    // Both halves of the model surface on this leg, for this flow alone: the writes on the type and the read faces the
    // walk pages through. Not async, so the binding stays with the test that calls it.
    private Binding Bind() => new(Db.Use(Open), ReadDb.Use(() => Leg.Open<RaskReadDbContext>(o => new RaskReadDbContext(o))));

    // The rows the walk moves, then others it never matches, saved interleaved so the keys of the two are mixed.
    private async Task SeedAsync<T>(Func<string, T> on)
        where T : class
    {
        await using var db = Open();
        for (var i = 0; i < Rows; i++)
        {
            db.Add(on("A"));
            if (i % 6 == 0)
            {
                db.Add(on("C"));
            }
        }

        await db.SaveChangesAsync(Ct);
    }

    private async Task<(int Moved, int Untouched)> ShelvesAsync<T>(Func<T, string> shelf)
        where T : class
    {
        await using var db = Open();
        var shelves = (await db.Set<T>().AsNoTracking().ToListAsync(Ct)).Select(shelf).ToList();
        return (shelves.Count(static s => s == "B"), shelves.Count(static s => s == "C"));
    }

    private sealed class Binding(IDisposable write, IDisposable read) : IDisposable
    {
        public void Dispose()
        {
            read.Dispose();
            write.Dispose();
        }
    }
}

// The walk binds the model surface to the test's own flow, but runs beside the suites that point it process-wide.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteWalkParityTests() : WalkParityTests(ProviderLeg.Sqlite("walk"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerWalkParityTests() : WalkParityTests(ProviderLeg.SqlServer("rask_e2e_walk"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresWalkParityTests() : WalkParityTests(ProviderLeg.Postgres(WalkDbContext.Schema));
