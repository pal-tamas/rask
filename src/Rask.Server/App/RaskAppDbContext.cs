using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Rask.Auth;
using Rask.Background;
using Rask.Caching;
using Rask.Data;
using Rask.Logging;
using Rask.Mailing;
using Rask.Outbox;
using Rask.Storage;
using Rask.WebPush;

namespace Rask;

/// <summary>
/// The database a Rask app gets when it does not write a <see cref="DbContext" /> of its own: your
/// entities, plus every battery's tables.
/// </summary>
/// <remarks>
/// <para>
/// The entities come from <see cref="ModelRegistry" /> — everything deriving from <see cref="Aggregate{TId}" />
/// that the source generator found, with Rask's conventions applied and each entity's own static
/// <c>Configure</c> run last. Declaring the entity is the whole of what an app
/// does: there is no context to write, no <c>DbSet</c> property to remember, and no
/// <see cref="IEntityTypeConfiguration{TEntity}" /> class.
/// </para>
/// <para>
/// <b>Every battery's tables are mapped</b>, because every battery is always on — the accounts' only when the app declares
/// a user type. The model is cached per migrations assembly and user type, so two apps in one process (a test suite)
/// never share one built for the other. The log's table follows the database: mapped on PostgreSQL or SQL Server, where RaskApp keeps the log in this
/// database, and left out on SQLite, where the log keeps a file of its own.
/// </para>
/// <para>
/// An app that outgrows this writes its own context; registering an
/// <c>IDbContextFactory&lt;YourContext&gt;</c> is enough for Rask to bind everything to that one instead,
/// and this type is then never constructed. Copy the <c>OnModelCreating</c> below as the starting point.
/// </para>
/// </remarks>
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
