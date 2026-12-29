using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Rask.Hosting.Shared;

namespace Rask.SqlServer;

/// <summary>
/// Entity Framework Core entry point: a drop-in replacement for <c>UseSqlServer</c> that also applies the
/// production session settings on every connection the context opens, sets a client command timeout, and turns
/// on transient-failure retrying.
/// </summary>
public static class RaskSqlServerDbContextOptionsExtensions
{
    /// <summary>
    /// Configures the context to use SQL Server with the <c>Rask:ConnectionStrings:App</c> connection string, applies
    /// the <see cref="SqlServerOptions"/> session settings on every connection open — defaults, then the
    /// <c>Rask:SqlServer</c> configuration section, then <paramref name="configure"/> — and retries transient failures.
    /// <code>
    /// builder.Services.AddDbContextFactory&lt;AppDbContext&gt;((sp, o) =&gt; o.UseRaskSqlServer(sp));
    /// </code>
    /// </summary>
    /// <param name="optionsBuilder">The context options builder being configured.</param>
    /// <param name="services">The application's services, which carry its configuration.</param>
    /// <param name="configure">Overrides for the production defaults, applied after the <c>Rask:SqlServer</c> section.</param>
    /// <returns>The same builder, for chaining.</returns>
    /// <remarks>
    /// <para>
    /// A missing <c>Rask:ConnectionStrings:App</c> is an error that names the key, never a guessed server.
    /// </para>
    /// <para>
    /// SQL Server takes no session settings in the connection string, so <c>XACT_ABORT</c> and <c>LOCK_TIMEOUT</c>
    /// are sent as one batch each time EF opens a connection — one round trip per open. A connection opened
    /// directly on the <c>DbConnection</c> skips it; open through <c>context.Database.OpenConnectionAsync()</c>.
    /// </para>
    /// <para>
    /// Retrying is SQL Server's own execution strategy, which does not allow a transaction opened outside it: wrap
    /// a hand-written <c>BeginTransaction</c> in <c>context.Database.CreateExecutionStrategy().ExecuteAsync(...)</c>,
    /// or set <c>Retry.Enabled</c> to <c>false</c>. <c>SaveChanges</c> and Rask's own batteries need nothing.
    /// </para>
    /// <para>
    /// EF Core generates SQL for the database's compatibility level, read from the server the first time a connection
    /// string is seen and kept for the process — <see cref="SqlServerOptions.CompatibilityLevel"/>
    /// (<c>Rask:SqlServer:CompatibilityLevel</c>) pins it instead. A server that cannot be reached, as under an offline
    /// <c>dotnet ef</c>, leaves EF Core's default and is asked again later.
    /// </para>
    /// <para>
    /// A list a query compares with — <c>ids.Contains(x.Id)</c> — goes as one JSON parameter read by <c>OPENJSON</c>, so
    /// lists of every length share one cached plan instead of one plan per length. SQL Server guesses such a list at a
    /// fixed size; wrap it in <c>EF.Constant(ids)</c> for a query whose plan needs the values themselves.
    /// </para>
    /// </remarks>
    public static DbContextOptionsBuilder UseRaskSqlServer(
        this DbContextOptionsBuilder optionsBuilder,
        IServiceProvider services,
        Action<SqlServerOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        ArgumentNullException.ThrowIfNull(services);

        var connectionString = RaskOptionsRegistration.ConnectionString(services, "App");
        var options = Bound(services, configure);

        // The level the SQL is written for and the database's own collation: read once per connection string, in one
        // probe — unless the options pin the level, which asks the server nothing, so no collation is known either.
        var database = options.CompatibilityLevel is null
            ? SqlServerCompatibilityLevels.From(services).Read(connectionString, services)
            : null;
        var compatibilityLevel = options.CompatibilityLevel ?? database?.Level;

        // The app's language orders the text: written into each text ORDER BY unless the database compares by it already.
        var textOrder = SqlServerTextOrder.For(AppLanguage.Of(services), database?.Collation);

        // Replaces any earlier call's extension, so the latest settings are the ones the interceptor reads.
        ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(new RaskSqlServerOptionsExtension(options, textOrder));

        optionsBuilder.UseSqlServer(connectionString, sqlServer => Configure(sqlServer, options, compatibilityLevel));

        // One interceptor per configuration, however many times this is called: interceptors accumulate across
        // calls, and it reads its settings off the extension the latest call replaced.
        var interceptors = optionsBuilder.Options.FindExtension<CoreOptionsExtension>()?.Interceptors;
        if (interceptors is null || !interceptors.Any(static interceptor => interceptor is RaskSqlServerConnectionInterceptor))
        {
            optionsBuilder.AddInterceptors(new RaskSqlServerConnectionInterceptor(), new CancelledCommandInterceptor());
        }

        return optionsBuilder;
    }

    /// <summary>
    /// The strongly-typed overload of
    /// <see cref="UseRaskSqlServer(DbContextOptionsBuilder, IServiceProvider, Action{SqlServerOptions}?)"/>, so
    /// <c>new DbContextOptionsBuilder&lt;TContext&gt;().UseRaskSqlServer(services).Options</c> keeps its
    /// <see cref="DbContextOptions{TContext}"/> type.
    /// </summary>
    /// <typeparam name="TContext">The context type being configured.</typeparam>
    /// <param name="optionsBuilder">The context options builder being configured.</param>
    /// <param name="services">The application's services, which carry its configuration.</param>
    /// <param name="configure">Overrides for the production defaults, applied after the <c>Rask:SqlServer</c> section.</param>
    /// <returns>The same builder, for chaining.</returns>
    public static DbContextOptionsBuilder<TContext> UseRaskSqlServer<TContext>(
        this DbContextOptionsBuilder<TContext> optionsBuilder,
        IServiceProvider services,
        Action<SqlServerOptions>? configure = null)
        where TContext : DbContext
    {
        UseRaskSqlServer((DbContextOptionsBuilder)optionsBuilder, services, configure);
        return optionsBuilder;
    }

    // The provider's own settings: timeout, retrying, query splitting, the level the SQL is written for, and lists.
    private static void Configure(SqlServerDbContextOptionsBuilder sqlServer, SqlServerOptions options, int? compatibilityLevel)
    {
        // SQL Server has no server-side statement timeout, so this client-side ceiling is the only one.
        // Rounded up: SqlClient reads 0 as "wait forever".
        sqlServer.CommandTimeout((int)SqlServerSessionSettings.Seconds(options.CommandTimeout));

        if (options.Retry.Enabled)
        {
            // SQL Server's own strategy: it already knows the transient error numbers, the Azure SQL
            // failover set included, and that list is the part worth not reimplementing.
            sqlServer.EnableRetryOnFailure(options.Retry.MaxCount, options.Retry.MaxDelay, errorNumbersToAdd: null);
        }

        if (options.SplitQueries)
        {
            sqlServer.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery);
        }

        if (compatibilityLevel is { } level)
        {
            sqlServer.UseCompatibilityLevel(level);
        }

        // A list in a query (ids.Contains(x.Id)) is one OPENJSON parameter, so every length shares one cached plan.
        // EF Core's default sends a parameter per value, padded to buckets (6–150 values by tens, up to 750 by
        // fifties, …): still a plan per bucket per statement, thousands of prepared plans in an app of some size.
        // OPENJSON is SQL Server 2016's (level 130); below it EF Core cannot read a list from JSON and keeps the default.
        if (compatibilityLevel is not < 130)
        {
            sqlServer.UseParameterizedCollectionMode(ParameterTranslationMode.Parameter);
        }
    }

    private static SqlServerOptions Bound(IServiceProvider services, Action<SqlServerOptions>? configure)
    {
        var options = RaskOptionsRegistration.BindNow<SqlServerOptions>(
            services, "Rask:SqlServer", static (section, o) => section.Bind(o), configure);

        try
        {
            options.Validate();
            return options;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // Reported like every other bad setting — which section, and why — since the value may well have
            // come from appsettings rather than the callback.
            throw new OptionsValidationException(
                Microsoft.Extensions.Options.Options.DefaultName, typeof(SqlServerOptions), [$"Rask:SqlServer: {ex.Message}"]);
        }
    }
}
