using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;

namespace Rask.Testing;

public partial class RaskSite
{
    private const string EfCoreUnreferencedCode =
        "EF Core isn't fully compatible with trimming, and running the application may generate unexpected runtime "
        + "failures. Some specific coding pattern are usually required to make trimming work properly, see "
        + "https://aka.ms/efcore-docs-trimming for more details.";

    private const DynamicallyAccessedMemberTypes ContextMembers =
        DynamicallyAccessedMemberTypes.PublicConstructors
        | DynamicallyAccessedMemberTypes.NonPublicConstructors
        | DynamicallyAccessedMemberTypes.PublicProperties;

    // Rask.Server's UseRaskDatabase, from the app's build in this process: the app references Rask.Server, so its tests do.
    private static readonly Lazy<MethodInfo> UseRaskDatabase = new(() =>
        Type.GetType("Rask.RaskDatabaseDbContextOptionsExtensions, Rask.Server")
            ?.GetMethod("UseRaskDatabase", [typeof(DbContextOptionsBuilder), typeof(IServiceProvider)])
        ?? throw new InvalidOperationException(
            "site.Database<TContext>() opens the app's database as a RaskApp does, through Rask.Server's UseRaskDatabase, "
            + "and Rask.Server is not in this test run: reference the app (on Rask.Server) from the test project."));

    private readonly Lazy<ServiceProvider> _settings;

    /// <summary>
    ///     The app's database as the app itself opens it, for a test to arrange data through the app's own entries — or to
    ///     read what a page wrote: <c>await using var database = await site.Database&lt;ShopContext&gt;();</c> then
    ///     <c>await Order.Place("A-1");</c>. Its schema is made from the model when the database has none yet.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The provider and the connection string are the ones the app is started with: its <c>appsettings.json</c>
    ///         (and <c>appsettings.Testing.json</c>) under <see cref="Environment" /> and this process's own — so the SQLite
    ///         file in <see cref="Folder" />, unless the site names another database. Opened through
    ///         <c>UseRaskDatabase</c>, as a <c>RaskApp</c> opens it.
    ///     </para>
    ///     <para>
    ///         Like <c>TestDatabase.Start</c>, it binds the model (<c>Db</c>, an aggregate's own reads and writes) to the
    ///         database for the flow that called it: call it in the method that writes, and dispose it once done.
    ///     </para>
    /// </remarks>
    /// <typeparam name="TContext">The app's context.</typeparam>
    /// <returns>The database, bound to the caller's flow until disposed.</returns>
    [RequiresUnreferencedCode(EfCoreUnreferencedCode)]
    public Task<TestDatabase<TContext>> Database<[DynamicallyAccessedMembers(ContextMembers)] TContext>()
        where TContext : RaskDbContext
    {
        var settings = _settings.Value;
        var use = UseRaskDatabase.Value;
        return TestDatabase.Start<TContext>(options => use.Invoke(null, [options, settings]));
    }

    /// <summary>
    ///     What the app's database holds for the tests, written once the app answers and before any page opens:
    ///     <c>protected override async Task Arrange() { await using var database = await Database&lt;ShopContext&gt;(); await Order.Place("A-1"); }</c>.
    /// </summary>
    /// <remarks>
    ///     <see cref="Start" /> runs it, once. Arrange through the app's own entries — what a person's action would run — so
    ///     the data is a state the app makes; a test that needs its own adds it in the test, through the page or
    ///     <see cref="Database{TContext}" />. Nothing by default.
    /// </remarks>
    /// <returns>A task that completes once the data is written.</returns>
    protected virtual Task Arrange() => Task.CompletedTask;

    // The settings the app reads its database from, as it is started: its appsettings files, then its environment.
    private ServiceProvider HostSettings()
    {
        var start = StartInfo(new UriBuilder(Uri.UriSchemeHttp, "localhost").Uri);
        var hosting = start.Environment.TryGetValue("ASPNETCORE_ENVIRONMENT", out var named) && named is { Length: > 0 } ? named : "Production";
        var configuration = new ConfigurationBuilder()
            .SetBasePath(ContentRoot)
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile($"appsettings.{hosting}.json", optional: true)
            .AddInMemoryCollection(start.Environment
                .Where(variable => variable.Key.Contains("__", StringComparison.Ordinal))
                .Select(variable => new KeyValuePair<string, string?>(variable.Key.Replace("__", ":", StringComparison.Ordinal), variable.Value)))
            .Build();
        return new ServiceCollection().AddSingleton<IConfiguration>(configuration).BuildServiceProvider();
    }

    private async ValueTask LetGoOfTheDatabase()
    {
        if (_settings.IsValueCreated)
        {
            await _settings.Value.DisposeAsync().ConfigureAwait(false);
        }
    }
}
