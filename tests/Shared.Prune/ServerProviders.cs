using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Rask.Postgres;
using Rask.SqlServer;

namespace Rask.Tests.Shared;

/// <summary>
///     A context's options on SQL Server or PostgreSQL, opened the way an app opens them and never connected: for a test
///     that reads the SQL a query translates to on a provider with no server there.
/// </summary>
internal static class ServerProviders
{
    /// <summary>The provider names a theory runs over.</summary>
    public static TheoryData<string> Names => new() { "sqlserver", "postgres" };

    /// <summary>Options for <typeparamref name="TContext" /> on <paramref name="provider" />.</summary>
    public static DbContextOptions<TContext> On<TContext>(string provider)
        where TContext : DbContext
    {
        var services = new ConfigurationServices(new ConfigurationBuilder()
            .AddInMemoryCollection(
            [
                new KeyValuePair<string, string?>(
                    "Rask:ConnectionStrings:App",
                    provider == "postgres" ? "Host=localhost;Database=rask" : "Server=localhost;Database=Rask"),
            ])
            .Build());
        var options = new DbContextOptionsBuilder<TContext>();
        return provider == "postgres"
            ? options.UseRaskPostgres(services).Options
            : options.UseRaskSqlServer(services, o => o.CompatibilityLevel = 160).Options;
    }

    // Just the configuration: all UseRaskSqlServer and UseRaskPostgres ask the provider for.
    private sealed class ConfigurationServices(IConfiguration configuration) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IConfiguration) ? configuration : null;
    }
}
