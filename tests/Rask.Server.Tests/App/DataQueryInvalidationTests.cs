using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;
using Rask.Server.Tests.Infrastructure;
using Rask.Tests.Shared;

namespace Rask.Server.Tests.App;

/// <summary>
///     A write outdates the open pages' queries about what it wrote — every session's, whoever wrote it — with nothing
///     wired by the app.
/// </summary>
[Collection(RaskAppCollection.Name)]
public sealed class DataQueryInvalidationTests
{
    private sealed class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options);

    [Fact]
    public void An_app_that_says_nothing_saves_through_the_change_reporter()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Services.AddDbContextFactory<TestDbContext>(o => o.UseSqlite("Data Source=:memory:"));
        using var scope = app.Build<MinimalApp>().Services.CreateScope();

        // Every context takes its interceptors from this registration — the app's own and the batteries'.
        Assert.Contains(
            scope.ServiceProvider.GetServices<ISaveChangesInterceptor>(),
            i => i.GetType().Name == "DataChangesInterceptor");
    }

    /// <summary>A plain EF row: not a Rask aggregate, so it is reported as itself.</summary>
    public sealed class Note
    {
        public int Id { get; set; }

        public string Text { get; set; } = "";
    }

    /// <summary>Another plain row, which no save here writes.</summary>
    public sealed class Tag
    {
        public int Id { get; set; }
    }

    private sealed class NotesContext(DbContextOptions<NotesContext> options) : DbContext(options)
    {
        public DbSet<Note> Notes => Set<Note>();

        public DbSet<Tag> Tags => Set<Tag>();
    }

    [Fact]
    public async Task A_real_save_outdates_every_open_query_about_the_type_and_no_other()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Services.AddDbContextFactory<TestDbContext>(o => o.UseSqlite("Data Source=:memory:"));
        // Wired the way every scaffolded Program.cs wires the app's context. A named database held open, not
        // :memory:, because that one is gone when EnsureCreated closes its connection.
        await using var database = new InMemorySqlite();
        app.Services.AddDbContextFactory<NotesContext>((sp, o) => o
            .UseSqlite(database.ConnectionString)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
        var services = app.Build<MinimalApp>().Services;
        using var session = services.CreateScope();

        // Two pages' queries over notes — the writer's and someone else's — and one over tags, held by this host as
        // its pages' are: a save in its work reads its own pages again.
        using var mine = InTheHost(session.ServiceProvider, typeof(Note));
        using var theirs = InTheHost(session.ServiceProvider, typeof(Note));
        using var tags = InTheHost(session.ServiceProvider, typeof(Tag));

        // What the host does around a session's render and every handler it dispatches.
        using (Db.UseScope(session.ServiceProvider))
        {
            await using var db = await services.GetRequiredService<IDbContextFactory<NotesContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);
            await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            db.Notes.Add(new Note { Text = "hello" });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(1, mine.Outdates);
        Assert.Equal(1, theirs.Outdates);
        Assert.Equal(0, tags.Outdates);
    }

    [Fact]
    public async Task What_a_test_saves_reaches_the_pages_of_the_host_it_built_over_its_database_and_no_other_host_s()
    {
        await using var elsewhere = Host();
        await using var store = new InMemorySqlite();
        await using var database = await TestDatabase.Start(o => o.UseSqlite(store.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
        await using var over = Host();
        using var here = InTheHost(over, typeof(Bulletin));
        using var there = InTheHost(elsewhere, typeof(Bulletin));

        database.Context.Add(Bulletin.Saying("open at nine"));
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal((1, 0), (here.Outdates, there.Outdates));
    }

    [Fact]
    public async Task What_a_test_saves_reaches_the_pages_of_an_earlier_host_that_opened_its_database_in_its_work()
    {
        await using var reading = Host();
        await using var elsewhere = Host();
        await using var store = new InMemorySqlite();
        await using var database = await TestDatabase.Start(o => o.UseSqlite(store.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
        using var here = InTheHost(reading, typeof(Bulletin));
        using var there = InTheHost(elsewhere, typeof(Bulletin));
        using (Ambient.Enter(reading))
        {
            await using var read = database.OpenRead();
        }

        database.Context.Add(Bulletin.Saying("open at nine"));
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal((1, 0), (here.Outdates, there.Outdates));
    }

    private static ServiceProvider Host() => new ServiceCollection().AddRask().BuildServiceProvider();

    private static ListeningQuery InTheHost(IServiceProvider services, Type reads)
    {
        using (Ambient.Enter(services))
        {
            return ListeningQuery.Reading(reads);
        }
    }
}
