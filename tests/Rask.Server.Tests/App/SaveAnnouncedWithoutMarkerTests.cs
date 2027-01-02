using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;
using Rask.Server.Tests.Infrastructure;
using Rask.Tests.Shared;

namespace Rask.Server.Tests.App;

/// <summary>A bulletin: an aggregate that says nothing — no IBroadcasts, which is gone.</summary>
public sealed class Bulletin : Aggregate<int>
{
    private Bulletin() { } // EF materialization

    public string Text { get; private set; } = "";

    public static Bulletin Saying(string text) => new() { Text = text };

    public void Say(string text) => Text = text;
}

/// <summary>
///     A committed save of any aggregate is announced process-wide: the page another session has open over it reads again,
///     with no marker on the aggregate and nothing wired by the app.
/// </summary>
[Collection(RaskAppCollection.Name)]
public sealed class SaveAnnouncedWithoutMarkerTests
{
    private sealed class BulletinContext(DbContextOptions<BulletinContext> options) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Bulletin>();
            modelBuilder.ApplyRaskConventions(this);
        }
    }

    [Fact]
    public async Task A_save_in_one_session_outdates_the_query_another_session_holds_over_the_aggregate()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        await using var database = new InMemorySqlite();
        app.Services.AddDbContextFactory<BulletinContext>((sp, o) => o
            .UseSqlite(database.ConnectionString)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
        var services = app.Build<MinimalApp>().Services;
        using var writer = services.CreateScope();
        using var reader = services.CreateScope();
        using var theirs = InTheHost(reader.ServiceProvider, typeof(Bulletin));

        using (Db.UseScope(writer.ServiceProvider))
        {
            await using var db = await services.GetRequiredService<IDbContextFactory<BulletinContext>>().CreateDbContextAsync(TestContext.Current.CancellationToken);
            await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            db.Add(Bulletin.Saying("open at nine"));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            var saved = await db.Set<Bulletin>().SingleAsync(TestContext.Current.CancellationToken);
            saved.Say("open at ten");
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.NotSame(writer.ServiceProvider, reader.ServiceProvider);
        Assert.Equal(2, theirs.Outdates);
    }

    // Held by this host as its pages' queries are: the reader's session's, not the writer's.
    private static ListeningQuery InTheHost(IServiceProvider services, Type reads)
    {
        using (Ambient.Enter(services))
        {
            return ListeningQuery.Reading(reads);
        }
    }
}
