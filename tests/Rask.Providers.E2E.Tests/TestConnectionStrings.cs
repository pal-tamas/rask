using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Rask;
using Rask.SQLite;
using Rask.SqlServer;

/// <summary>
/// <c>UseRaskPostgres</c>, <c>UseRaskSqlServer</c> and <c>UseRaskSqlite</c> read their connection string from
/// <c>Rask:ConnectionStrings:App</c>, and the app's language from its culture options. These tests point every context
/// at the server the gate started, so this hands the real overloads a service provider carrying exactly that one key —
/// and the app's language: Hungarian, as TA's and Eszaf's, unless a test names another.
/// </summary>
/// <remarks>
/// One language for the whole suite matters on PostgreSQL: <c>rask_text</c> is one collation per schema the search
/// path finds first, so a test of another language works in a search path of its own.
/// </remarks>
internal static class TestConnectionStrings
{
    /// <summary>The language of every provider test's app, unless it names another.</summary>
    internal const string Hungarian = "hu";

    internal static DbContextOptionsBuilder UseRaskPostgresAt(
        this DbContextOptionsBuilder builder, string connectionString, Action<PostgresOptions>? configure = null,
        string culture = Hungarian) =>
        builder.UseRaskPostgres(App(connectionString, culture), configure);

    internal static DbContextOptionsBuilder<TContext> UseRaskPostgresAt<TContext>(
        this DbContextOptionsBuilder<TContext> builder, string connectionString, Action<PostgresOptions>? configure = null,
        string culture = Hungarian)
        where TContext : DbContext =>
        builder.UseRaskPostgres(App(connectionString, culture), configure);

    internal static DbContextOptionsBuilder UseRaskSqlServerAt(
        this DbContextOptionsBuilder builder, string connectionString, Action<SqlServerOptions>? configure = null,
        string culture = Hungarian) =>
        builder.UseRaskSqlServer(App(connectionString, culture), configure);

    internal static DbContextOptionsBuilder<TContext> UseRaskSqlServerAt<TContext>(
        this DbContextOptionsBuilder<TContext> builder, string connectionString, Action<SqlServerOptions>? configure = null,
        string culture = Hungarian)
        where TContext : DbContext =>
        builder.UseRaskSqlServer(App(connectionString, culture), configure);

    internal static DbContextOptionsBuilder<TContext> UseRaskSqliteAt<TContext>(
        this DbContextOptionsBuilder<TContext> builder, string connectionString, Culture? culture = null)
        where TContext : DbContext =>
        builder.UseRaskSqlite(App(connectionString, (culture ?? Culture.Hu).Tag));

    private static IServiceProvider App(string connectionString, string culture) =>
        new ConfigurationServices(
            new ConfigurationBuilder()
                .AddInMemoryCollection([new KeyValuePair<string, string?>("Rask:ConnectionStrings:App", connectionString)])
                .Build(),
            new Language(culture));

    // The configuration and the app's language: all the provider overloads ask the service provider for.
    private sealed class ConfigurationServices(IConfiguration configuration, IAppLanguageSource language) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(IConfiguration) ? configuration
            : serviceType == typeof(IAppLanguageSource) ? language
            : null;
    }

    private sealed class Language(string culture) : IAppLanguageSource
    {
        public string AppLanguage => culture;
    }
}
