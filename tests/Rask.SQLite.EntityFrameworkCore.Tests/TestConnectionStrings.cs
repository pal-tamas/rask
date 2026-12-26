using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Rask;
using Rask.Values;

/// <summary>
/// <c>UseRaskSqlite</c> reads its connection string from <c>Rask:ConnectionStrings:App</c>, and the app's language from
/// its culture options. These tests point every context at its own throwaway database, so this hands the real overload
/// a service provider carrying exactly that one key — and, where a test names one, the app's language.
/// </summary>
internal static class TestConnectionStrings
{
    internal static IServiceProvider App(string connectionString, Culture? culture = null) =>
        new ConfigurationServices(
            new ConfigurationBuilder()
                .AddInMemoryCollection([new KeyValuePair<string, string?>("Rask:ConnectionStrings:App", connectionString)])
                .Build(),
            culture is null ? null : new Language(culture));

    internal static DbContextOptionsBuilder UseRaskSqliteAt(
        this DbContextOptionsBuilder builder, string connectionString, Action<SqliteOptions>? configure = null, Culture? culture = null) =>
        builder.UseRaskSqlite(App(connectionString, culture), configure);

    internal static DbContextOptionsBuilder<TContext> UseRaskSqliteAt<TContext>(
        this DbContextOptionsBuilder<TContext> builder, string connectionString, Action<SqliteOptions>? configure = null,
        Culture? culture = null)
        where TContext : DbContext =>
        builder.UseRaskSqlite(App(connectionString, culture), configure);

    // The configuration, and the app's language when the test names one: all UseRaskSqlite asks the provider for.
    private sealed class ConfigurationServices(IConfiguration configuration, IAppLanguageSource? language) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(IConfiguration) ? configuration
            : serviceType == typeof(IAppLanguageSource) ? language
            : null;
    }

    private sealed class Language(Culture culture) : IAppLanguageSource
    {
        public string AppLanguage => culture.Tag;
    }
}
