using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Data;
using Rask.Tests.Shared;

namespace Rask.Wasm.Tests.Hosting;

/// <summary>A page over the app's own database is written with its rows: the publish reads them as the page in the browser would.</summary>
[Collection("RaskPrerenderEnvironment")]
public sealed class PrerenderDataTests
{
    [Fact]
    public async Task A_page_that_queries_the_apps_database_is_written_with_its_rows()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rask-prerender-" + Guid.NewGuid().ToString("N")[..8]);
        using var sqlite = new InMemorySqlite();
        using var routes = RouteTable.Isolate(withTheProcess: true);
        routes.Replace("PrerenderData", [new RouteRegistration(typeof(LanternsPage), "/lanterns", null)]);
        Environment.SetEnvironmentVariable(WasmPrerender.OutputVariable, dir);

        try
        {
            var host = WasmHostBuilder.CreateDefault();
            host.Services.AddRaskData<LanternsDb>();
            host.Services.AddDbContextFactory<LanternsDb>((sp, o) => o
                .UseSqlite(sqlite.ConnectionString)
                .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
            host.Services.AddDbContextFactory<RaskReadDbContext>(o => o.UseSqlite(sqlite.ConnectionString));
            await using (var db = new LanternsDb(new DbContextOptionsBuilder<LanternsDb>().UseSqlite(sqlite.ConnectionString).Options))
            {
                await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
                db.Add(Lantern.At("Harbour wall"));
                await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            await host.Run<LanternsPage>();

            var page = await File.ReadAllTextAsync(Path.Combine(dir, "lanterns", "index.html"), TestContext.Current.CancellationToken);
            Assert.Contains("Harbour wall", page, StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(WasmPrerender.OutputVariable, null);
            Db.Reset();
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }
}

public sealed partial class LanternsPage : Component
{
    private Query<List<LanternRead>> Lanterns => Query(async () => await Lantern.OrderBy(l => l.Place).Take(50));

    protected override Component? Render() => Ul[(Lanterns.Data ?? []).Select(l => Li.Key(l.Id)[l.Place])];
}

public sealed partial class Lantern : Aggregate<int>
{
    public string Place { get; private set; } = "";

    public static Lantern At(string place) => new() { Place = place };
}

public sealed class LanternsDb(DbContextOptions<LanternsDb> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Lantern>().ToTable("Lanterns");
        base.OnModelCreating(modelBuilder);
    }
}
