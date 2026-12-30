using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Rask.Data;
using Rask.Hosting.Shared;

namespace Rask.SQLite;

/// <summary>
///     SQLite as the database of one server: a drop-in for <c>UseSqlite</c> that gives every connection the settings a web app
///     needs, and makes text, moments and Guids compare as they do on SQL Server. A <c>RaskApp</c> does it for you.
/// </summary>
/// <remarks>
///     <para>
///         <c>UseRaskSqlite</c> turns on write-ahead logging, foreign keys and a wait for the write lock on every connection the
///         context opens. The settings are the table on this page, read from <c>Rask:Sqlite</c>; a callback runs after the section
///         and wins. The file is the one named by <c>Rask:ConnectionStrings:App</c>, and <c>rask deploy</c> points the key at its
///         volume. A host wired by hand with no key stops with its name.
///     </para>
///     <para><b>Tables that refuse the wrong type</b></para>
///     <para>
///         SQLite lets the text <c>"lots"</c> into an <c>INTEGER</c> column. With <c>Rask:Sqlite:StrictTables</c> a table is
///         created <c>STRICT</c> and the database refuses the write; a <c>RaskApp</c> and every scaffolded app have it on. It
///         applies to tables created from then on. A column may use only <c>INT</c>, <c>INTEGER</c>, <c>REAL</c>, <c>TEXT</c>,
///         <c>BLOB</c> or <c>ANY</c>: <c>HasColumnType("VARCHAR(50)")</c> is refused with the column named.
///     </para>
///     <para><b>One writer</b></para>
///     <para>
///         Readers go on while a write runs, but writes take turns. A save that finds the lock held waits <c>BusyTimeout</c>,
///         then fails with "database is locked". <c>Retry.Enabled</c> waits without holding a thread instead. Waiting does not
///         make two people agree: two who open a row and save overwrite one another, and the <c>Version</c> of an aggregate is
///         what makes the second save fail.
///     </para>
///     <para><b>How it compares</b></para>
///     <para>
///         <c>UseRaskSqlite</c> registers these on every connection and creates the columns to use them:
///     </para>
///     <list type="table">
///         <listheader><term>Collation</term><description>Compares</description></listheader>
///         <item><term><c>RASK_TEXT</c></term><description>text in the app's language, case aside and accents kept apart, in
///             <c>=</c>, <c>IN</c>, <c>GROUP BY</c>, a unique index and <c>OrderBy</c></description></item>
///         <item><term><c>RASK_MOMENT</c></term><description>two <c>DateTimeOffset</c> values by the instant: <c>10:00+01:00</c>
///             equals <c>09:00+00:00</c></description></item>
///         <item><term><c>RASK_SEARCH</c></term><description>case, accents, kana and width aside, for <c>x.Loosely()</c> in a
///             query</description></item>
///         <item><term><c>EF_DECIMAL</c></term><description>a decimal by its number</description></item>
///     </list>
///     <para>
///         Keys and typed ids are <c>BINARY</c>, so an id compares byte for byte. A Guid is stored as lower-case text, the form
///         <c>Guid.ToString()</c> writes, so a key and the column that points to it are equal in a join. A filter on a value
///         inside a <c>ToJson()</c> column reads every row unless it is indexed: declare the path with
///         <c>builder.HasJsonIndex(o =&gt; o.Meta.Status)</c> and a migration creates the index. Another provider refuses to
///         start a context that declares one.
///     </para>
///     <para><b>Where the file lives</b></para>
///     <para>
///         On the local disk of the machine that runs the app, one instance: the container's layer, a bind mount or a volume. Not
///         on NFS, SMB or an Azure Files share, where write-ahead logging corrupts the file.
///     </para>
///     <para><b>When it is not enough</b></para>
///     <para>
///         One writer and one machine are the limits. Move to <c>UseRaskPostgres</c> or <c>UseRaskSqlServer</c> and the
///         aggregates and queries follow (<see href="https://rask.sh/docs/guides/migrations/">Databases and migrations</see>);
///         <see href="https://rask.sh/docs/guides/sqlite-backups/">Litestream and snapshots</see> stay behind. A migration that
///         changes a column rebuilds the table, so back the file up first. A WebAssembly app opens SQLite in its tab with a plain
///         <c>UseSqlite("Data Source=app.db")</c> and <c>UseRaskFullTextSearch()</c>, and must not be published with
///         <c>-p:WasmBuildNative=false</c>. Code with no EF Core is on
///         <see href="https://rask.sh/docs/guides/sqlite-raw/">SQLite without EF Core</see>.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Opening the same file a second way, with a plain <c>UseSqlite</c> or a tool of your own. That connection has foreign
///         keys off and no wait for the lock, and it fails or deletes without a complaint. The <c>sqlite3</c> shell also does not
///         know <c>RASK_TEXT</c>: read the data through the app.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Microsoft.EntityFrameworkCore;
/// using Rask.SQLite;
///
/// public sealed class NotesDb(DbContextOptions<NotesDb> options) : DbContext(options)
/// {
///     public DbSet<Note> Notes => Set<Note>();
/// }
///
/// public sealed class Note
/// {
///     public int Id { get; set; }
///
///     public string Text { get; set; } = "";
/// }
///
/// public static class NotesWiring
/// {
///     public static void Add(IServiceCollection services) =>
///         services.AddDbContextFactory<NotesDb>((sp, o) => o.UseRaskSqlite(sp, p =>
///         {
///             p.BusyTimeout = TimeSpan.FromSeconds(10);
///             p.Retry.Enabled = true;
///         }));
/// }
///     ]]></code>
///     <code lang="json"><![CDATA[
/// { "Rask": { "ConnectionStrings": { "App": "Data Source=/data/app.db" }, "Sqlite": { "StrictTables": true } } }
///     ]]></code>
/// </example>
/// <page address="sqlite" description="SQLite as the database of a live .NET app: the settings Rask makes on every connection, one writer at a time, strict tables, and how it compares text." title="SQLite in production" group="Data" order="25" steps="none" search="SQLite in production: settings, locks, text order"  />
public static class RaskSqliteDbContextOptionsExtensions
{
    /// <summary>
    ///     Configures the context to use SQLite with the <c>Rask:ConnectionStrings:App</c> connection string and the
    ///     <see cref="SqliteOptions"/> on every connection it opens: the production defaults, then the <c>Rask:Sqlite</c> section,
    ///     then <paramref name="configure"/>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A missing <c>Rask:ConnectionStrings:App</c> is an error that names the key, for a host wired by hand. A design-time
    ///         factory (<c>dotnet ef</c>) builds a small service provider with its configuration and passes that. The folder of the
    ///         database file is created when it is missing.
    ///     </para>
    ///     <para>
    ///         <c>Retry.Enabled</c> registers a strategy that asks again on <c>SQLITE_BUSY</c> and <c>SQLITE_LOCKED</c> and turns
    ///         SQLite's own wait off, so no thread parks in native code. Every transaction EF Core opens takes the write lock at its
    ///         first statement, so two read-then-write transactions cannot deadlock; a deferred one comes only from
    ///         <c>IsolationLevel.ReadUncommitted</c>.
    ///     </para>
    ///     <para>
    ///         <c>StrictTables</c> creates tables as <c>STRICT</c>. It applies to tables created from then on, and a
    ///         <c>HasColumnType(...)</c> outside SQLite's six type names is refused when the migration is built.
    ///     </para>
    /// </remarks>
    /// <param name="optionsBuilder">The context options builder being configured.</param>
    /// <param name="services">The application's services, which carry its configuration.</param>
    /// <param name="configure">Overrides for the settings, applied after the <c>Rask:Sqlite</c> section.</param>
    // ReplaceService<,> activates its implementation through EF Core's internal container by reflection, and EF does
    // not annotate it for the trimmer — so the constructors are kept here, or a trimmed app fails at the first query.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(RaskSqliteStrictMigrationsSqlGenerator))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(RaskSqliteMigrationsSqlGenerator))]
    public static DbContextOptionsBuilder UseRaskSqlite(
        this DbContextOptionsBuilder optionsBuilder,
        IServiceProvider services,
        Action<SqliteOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);
        ArgumentNullException.ThrowIfNull(services);

        var connectionString = RaskOptionsRegistration.ConnectionString(services, "App");
        var options = RaskOptionsRegistration.BindNow<SqliteOptions>(
            services, "Rask:Sqlite", static (section, o) => section.Bind(o), configure);

        Validate(options);

        // A fresh container has no /tmp/rask yet, and SQLite makes the file but not its directory — so the first
        // MigrateOnStart would fail with "unable to open database file".
        SqliteDatabaseDirectory.EnsureFor(connectionString);

        return UseRaskSqlite(optionsBuilder, connectionString, options, AppLanguage.Of(services));
    }

    /// <summary>
    /// <see cref="UseRaskSqlite(DbContextOptionsBuilder, IServiceProvider, Action{SqliteOptions}?)"/> over a connection
    /// string and settings already in hand — validated, and with the database's directory there.
    /// </summary>
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(RaskSqliteStrictMigrationsSqlGenerator))]
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(RaskSqliteMigrationsSqlGenerator))]
    internal static DbContextOptionsBuilder UseRaskSqlite(
        DbContextOptionsBuilder optionsBuilder, string connectionString, SqliteOptions options, string? culture = null)
    {
        var retry = options.Retry;

        // EF Core resolves exactly one IMigrationsSqlGenerator, so this is a single choice rather than two
        // replacements: registering a strict generator and a range-exclusion generator separately would keep
        // only whichever was replaced last, silently dropping the other feature. Which one is wanted depends
        // on the flag, so the combination has a type of its own. Range-exclusion DDL is inert unless an
        // entity declares NoOverlap — the generator finds no rule to emit.
        if (options.StrictTables)
        {
            optionsBuilder.ReplaceService<IMigrationsSqlGenerator, RaskSqliteStrictMigrationsSqlGenerator>();
        }
        else
        {
            optionsBuilder.ReplaceService<IMigrationsSqlGenerator, RaskSqliteMigrationsSqlGenerator>();
        }

        // Full-text search, inert unless an entity declares HasFullTextSearch. The generator above already emits its
        // DDL; this adds the model and query halves.
        AddFullTextSearchModelAndQuery(optionsBuilder);

        // `end - start` between two dates in a query, which SQLite's own provider does not translate.
        SqliteDurationOptionsExtension.Add(optionsBuilder);

        // What a RaskDbContext configures for itself, said here so it shares one set of EF Core's internal services.
        RaskDbContext.WithSharedWarnings(optionsBuilder);

        // The decimal order, and the app's language's text collation — registered on every open, so the model may use it.
        TextCollationOptionsExtension.Add(optionsBuilder, culture);

        // A DateTimeOffset compares, orders and indexes by its instant, as SQL Server's datetimeoffset does — through the
        // RASK_MOMENT collation the connection interceptor below registers — and a decimal is held to its precision and
        // scale, as a server's decimal(p, s) holds it.
        SqliteColumnOptionsExtension.Add(optionsBuilder);

        return optionsBuilder
            .UseSqlite(connectionString, sqlite =>
            {
                if (retry.Enabled)
                {
                    // Bound Microsoft.Data.Sqlite's own synchronous Thread.Sleep busy-retry to its ~1s
                    // minimum, so a contended command hands control back to the fair-interval strategy
                    // quickly instead of blocking a thread for the default 30s. CommandTimeout only limits
                    // waiting for a lock, not query runtime.
                    sqlite.CommandTimeout(1);
                    sqlite.ExecutionStrategy(dependencies => new RaskSqliteExecutionStrategy(dependencies, retry));
                }
            })
            .AddInterceptors(new RaskSqliteConnectionInterceptor(options));
    }

    /// <summary>
    /// The strongly-typed overload of
    /// <see cref="UseRaskSqlite(DbContextOptionsBuilder, IServiceProvider, Action{SqliteOptions}?)"/>, so
    /// <c>new DbContextOptionsBuilder&lt;TContext&gt;().UseRaskSqlite(services).Options</c> keeps its
    /// <see cref="DbContextOptions{TContext}"/> type.
    /// </summary>
    public static DbContextOptionsBuilder<TContext> UseRaskSqlite<TContext>(
        this DbContextOptionsBuilder<TContext> optionsBuilder,
        IServiceProvider services,
        Action<SqliteOptions>? configure = null)
        where TContext : DbContext
    {
        UseRaskSqlite((DbContextOptionsBuilder)optionsBuilder, services, configure);
        return optionsBuilder;
    }

    /// <summary>
    /// Full-text search on SQLite — <c>HasFullTextSearch</c>, <c>Search(text)</c>, <c>FullText.Highlight</c> and
    /// <c>Snippet</c> — for a context configured with a plain <c>UseSqlite</c>, as a browser app's is.
    /// </summary>
    /// <param name="optionsBuilder">The context's options, already given its SQLite connection.</param>
    /// <returns>The same builder, to chain.</returns>
    /// <remarks>
    /// <para>
    /// <c>UseRaskSqlite</c> turns this on by itself, together with the connection string, pragmas and retry a
    /// server wants. A browser app opens its database with a plain <c>UseSqlite(...)</c>
    /// instead and wants none of those, so this registers only what search needs: the annotation that makes adding
    /// or removing it a migration, the migration SQL that builds the FTS5 index and its triggers, and the query
    /// rewrite behind <c>Search</c>.
    /// </para>
    /// <para>
    /// It also gives that database what makes every Rask SQLite compare and compute alike: the invariant decimal order,
    /// the text collation of the app's language (registered on each open, with <c>instr</c> and <c>LIKE</c> compared the
    /// same way, and every text column of the model created with it), and <c>end - start</c> between two dates in a query.
    /// </para>
    /// <para>
    /// The index is built by a MIGRATION. <c>EnsureCreated</c> creates no index, and a query against it then fails —
    /// apply migrations (<c>Database.MigrateAsync()</c>) instead.
    /// </para>
    /// <para>
    /// EF Core keeps exactly one migrations SQL generator, and the last registration wins. So this installs Rask's
    /// only when the one already registered cannot build the index: calling it after <c>UseRaskSqlite</c> keeps that
    /// call's choice, strict tables included, and calling it twice is harmless.
    /// </para>
    /// </remarks>
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(RaskSqliteMigrationsSqlGenerator))]
    public static DbContextOptionsBuilder UseRaskFullTextSearch(this DbContextOptionsBuilder optionsBuilder)
    {
        ArgumentNullException.ThrowIfNull(optionsBuilder);

        var replaced = optionsBuilder.Options.FindExtension<CoreOptionsExtension>()?.ReplacedServices;
        var generator = replaced?.FirstOrDefault(r => r.Key.Item1 == typeof(IMigrationsSqlGenerator)).Value;
        if (generator is null || !typeof(IFullTextSearchEnforcer).IsAssignableFrom(generator))
        {
            optionsBuilder.ReplaceService<IMigrationsSqlGenerator, RaskSqliteMigrationsSqlGenerator>();
        }

        AddFullTextSearchModelAndQuery(optionsBuilder);

        // Every SQLite compares and subtracts alike: the decimal and text collations, and `end - start` between dates.
        TextCollationOptionsExtension.Add(optionsBuilder, culture: null);
        SqliteDurationOptionsExtension.Add(optionsBuilder);
        return optionsBuilder;
    }

    /// <inheritdoc cref="UseRaskFullTextSearch(DbContextOptionsBuilder)" />
    public static DbContextOptionsBuilder<TContext> UseRaskFullTextSearch<TContext>(
        this DbContextOptionsBuilder<TContext> optionsBuilder)
        where TContext : DbContext
        => (DbContextOptionsBuilder<TContext>)UseRaskFullTextSearch((DbContextOptionsBuilder)optionsBuilder);

    internal static void Validate(SqliteOptions options)
    {
        try
        {
            options.Retry.Validate();

            if (options.Retry.Enabled)
            {
                // The async execution strategy owns waiting: turn off SQLite's native busy handler so BUSY
                // surfaces to the strategy instead of blocking a thread inside native code.
                options.BusyTimeout = TimeSpan.Zero;
            }

            options.Validate();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            // Reported like every other bad setting — which section, and why — since the value may well have
            // come from appsettings rather than the callback.
            throw new OptionsValidationException(
                Microsoft.Extensions.Options.Options.DefaultName, typeof(SqliteOptions), [$"Rask:Sqlite: {ex.Message}"]);
        }
    }

    // The annotation provider reports the declaration on its table so the migrations differ sees it change; EF
    // resolves exactly one, and nothing else in Rask replaces it. The extension carries the query side, and EF keeps
    // one per type, so a second call does not register the rewrite twice.
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicConstructors, typeof(RaskSqliteAnnotationProvider))]
    private static void AddFullTextSearchModelAndQuery(DbContextOptionsBuilder optionsBuilder)
    {
        optionsBuilder.ReplaceService<IRelationalAnnotationProvider, RaskSqliteAnnotationProvider>();
        ((IDbContextOptionsBuilderInfrastructure)optionsBuilder).AddOrUpdateExtension(new FullTextSearchOptionsExtension());
    }
}
