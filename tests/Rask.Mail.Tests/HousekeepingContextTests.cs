using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Batteries;

namespace Rask.Mailing.Tests;

/// <summary>
///     <c>HousekeepingContextFactory</c> is source-linked into every battery, so each one's coverage counts its own copy:
///     the mail battery's, through a context it cannot build from options alone.
/// </summary>
public sealed class HousekeepingContextTests
{
    [Fact]
    public void A_context_that_configures_itself_is_made_by_the_applications_factory_every_time()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContextFactory<SelfConfiguredContext>();
        using var provider = services.BuildServiceProvider();
        var factory = new HousekeepingContextFactory<SelfConfiguredContext>(provider);

        using var first = factory.CreateDbContext();
        using var second = factory.CreateDbContext();

        // No constructor takes the quiet options, so the sweep is not failed over a log level: the app's own factory
        // makes the context, on the first call and on every one after it.
        Assert.Equal(1, first.Database.SqlQueryRaw<int>("SELECT 1 AS \"Value\"").AsEnumerable().Single());
        Assert.Equal(1, second.Database.SqlQueryRaw<int>("SELECT 1 AS \"Value\"").AsEnumerable().Single());
        Assert.NotSame(first, second);
    }

    /// <summary>A context built the older way: no options constructor, its provider chosen in OnConfiguring.</summary>
    private sealed class SelfConfiguredContext : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
            optionsBuilder.UseSqlite("Data Source=:memory:");
    }
}
