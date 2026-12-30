using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Rask.Auth;
using Rask.Caching;
using Rask.Data;
using Rask.Jobs;
using Rask.Logging;
using Rask.Mailing;
using Rask.Outbox;
using Rask.Storage;
using Rask.WebPush;

namespace Rask;

/// <summary>
///     The app's database. Which one it is stands in <c>appsettings.json</c>, its tables come from your classes, and a pending migration
///     is applied as the app starts.
/// </summary>
/// <remarks>
///     <para><b>Changing the model</b></para>
///     <para>
///         Change the class, then write the migration and commit it with the code. The next start applies it, in development and on
///         the server. An app whose model has no migration for its last change does not start, and says so.
///     </para>
///     <para>
///         A deploy starts the new release beside the old one. So a column you delete is kept, unused, until the migration after:
///         <c>rask db add</c> writes both halves in turn.
///     </para>
///     <para><b>Moving data</b></para>
///     <para>
///         A step in the migration's <c>Up</c>, <c>b.Data(async () => …)</c>, runs once, after the tables have changed, over the
///         app's own aggregates. Write it so that a second run does no harm.
///     </para>
///     <para><b>Which database</b></para>
///     <list type="table">
///         <listheader><term><c>Rask:Database:Provider</c></term><description>Needs</description></listheader>
///         <item><term><c>sqlite</c>, or nothing said</term><description>nothing in development: the file is <c>app.db</c>. Anywhere else, <c>Rask:ConnectionStrings:App</c></description></item>
///         <item><term><c>postgres</c>, 18 or newer</term><description><c>dotnet add package Rask.Postgres</c> and <c>Rask:ConnectionStrings:App</c></description></item>
///         <item><term><c>sqlserver</c></term><description><c>Rask:ConnectionStrings:App</c></description></item>
///     </list>
///     <para>
///         A password belongs in a <see href="https://rask.sh/docs/guides/secrets/">secret</see>, not in this file. The code is the same
///         on all three.
///     </para>
///     <para>
///         A required column you take out of the class stays in the table until the next migration, so that the old version goes on working while the new
///         one starts. That next one needs a deploy of its own. With no migration at all the app starts and logs a warning: <c>rask db add Init</c>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Editing a migration that has run somewhere. The database has it already and will not run it again: add another one.
///     </para>
/// </remarks>
/// <example>
///     <code lang="bash">
/// rask db add AddProducts     # writes the migration from what changed in the classes
/// dotnet run                  # applies it, then starts
///     </code>
///     <code lang="json"><![CDATA[
/// {
///   "Rask": {
///     "Database": { "Provider": "postgres" },
///     "ConnectionStrings": { "App": "Host=db;Database=shop;Username=shop" }
///   }
/// }
///     ]]></code>
/// </example>
/// <page address="migrations" title="Databases and migrations" group="Data" order="16" steps="none" search="EF Core migrations applied as the app starts" />
public class RaskAppDbContext : RaskDbContext
{
    private readonly string? _migrationsAssembly;

    /// <summary>Creates the context with the options the host registered.</summary>
    public RaskAppDbContext(DbContextOptions<RaskAppDbContext> options)
        : base(options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _migrationsAssembly = options.Extensions.OfType<RelationalOptionsExtension>().FirstOrDefault() is { } relational
            ? relational.MigrationsAssembly ?? relational.MigrationsAssemblyObject?.GetName().Name
            : null;
    }

    /// <summary>What this context's model is built from besides its type — what <see cref="RaskAppModelCacheKeyFactory" /> keys on.</summary>
    /// <remarks>The app's user type too: the account tables are mapped for it, and for nothing when there is none.</remarks>
    internal (string? MigrationsAssembly, Type? User) ModelShape => (_migrationsAssembly, AuthUser.Type);

    /// <inheritdoc />
    /// <remarks>
    /// Every instance carries Rask's app-model extension, because it is what registers the model cache key. Through the
    /// options rather than <c>ReplaceService</c>, so a context built with it shares EF Core's internal services with every other.
    /// </remarks>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);

        base.OnConfiguring(optionsBuilder);
        if (optionsBuilder.Options.FindExtension<RaskAppModelExtension>() is null)
        {
            optionsBuilder.WithRaskAppModel();
        }
    }

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        // The app's own entities first, so a battery table can never be shadowed by one of them.
        base.OnModelCreating(modelBuilder);

        // Every battery is always on, so every battery's tables are mapped; Auth maps nothing for an app with no user type.
        modelBuilder.AddRaskAuth();
        modelBuilder.AddRaskCache();
        modelBuilder.AddRaskJobs();
        modelBuilder.AddRaskMail();
        modelBuilder.AddRaskStorage();
        modelBuilder.AddRaskWebPush();
        modelBuilder.AddRaskOutbox();

        // The log table only where the log lives in this database. On SQLite the log keeps a file of its own
        // (logs.db), so a SQLite app's migrations gain no table it never writes; on PostgreSQL or SQL Server RaskApp's
        // log store writes here.
        if (!Database.IsSqlite())
        {
            modelBuilder.AddRaskLogging();
        }
    }
}
