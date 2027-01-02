using System.Globalization;
using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Data;
using Rask.Postgres;
using Rask.SqlServer;
using PostgresServer = Rask.Providers.E2E.Tests.Postgres;
using SqlServerServer = Rask.Providers.E2E.Tests.SqlServer;

// Linked into Rask.Auth.IntKey.E2E.Tests and Rask.Auth.LongKey.E2E.Tests: the account flows of a numbered key, on a real
// SQL Server and a real PostgreSQL. The user type is the assembly's own (an app declares ONE), so what names it lives in
// each project; what is the same lives here.

namespace Rask.Auth.ProviderTests;

/// <summary>The database server a class of the suite runs against.</summary>
internal enum AuthServer
{
    /// <summary>SQL Server, in a database of the suite's own.</summary>
    SqlServer,

    /// <summary>PostgreSQL, in a schema of the suite's own.</summary>
    Postgres,
}

/// <summary>
///     One server a flow runs on: how a context reaches it, how its tables are made and dropped, what it says about its
///     columns, and why the facts are skipped where its server is not there (<see cref="Rask.Providers.E2E.Tests.ProviderServers" />).
/// </summary>
internal sealed class AuthLeg(AuthServer server, string database)
{
    /// <summary>The schema every table of the suite is in, on either server.</summary>
    public const string Schema = "rask_auth";

    // One set of interceptors for the process: each distinct options shape is an internal service provider EF Core keeps
    // for the life of the process, and refuses the twenty-first of.
    // The provider they come from lives as long as they do: the domain-event interceptor publishes through a scope of
    // it, and a disposed one opens none.
    private static readonly Lazy<ServiceProvider> RaskServices = new(static () =>
        new ServiceCollection().AddRaskData().BuildServiceProvider());

    private static readonly Lazy<IReadOnlyList<IInterceptor>> RaskInterceptors = new(static () =>
        [.. RaskServices.Value.GetServices<ISaveChangesInterceptor>()]);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private bool IsSqlServer => server == AuthServer.SqlServer;

    public bool Available => IsSqlServer ? SqlServerServer.Available : PostgresServer.Available;

    public string SkipReason => IsSqlServer ? SqlServerServer.SkipReason : PostgresServer.SkipReason;

    /// <summary>Points a context at the server, as an app does (<c>UseRaskSqlServer</c>, <c>UseRaskPostgres</c>).</summary>
    public void Configure(DbContextOptionsBuilder options)
    {
        options.AddInterceptors(RaskInterceptors.Value);
        if (IsSqlServer)
        {
            options.UseRaskSqlServer(App(SqlServerServer.Database(database)));
        }
        else
        {
            options.UseRaskPostgres(App(PostgresServer.Required));
        }
    }

    /// <summary>Drops what an earlier run left and creates the context's tables.</summary>
    public async Task RecreateAsync(DbContext db)
    {
        if (IsSqlServer)
        {
            await db.Database.EnsureDeletedAsync(Ct);
            await db.Database.EnsureCreatedAsync(Ct);
        }
        else
        {
            await PostgresServer.ResetSchemaAsync(db, Schema);
        }
    }

    /// <summary>Drops the database, or the schema, the suite made.</summary>
    public Task DropAsync(DbContext db) =>
        IsSqlServer ? db.Database.EnsureDeletedAsync() : PostgresServer.DropSchemaAsync(db, Schema);

    /// <summary>The type the server keeps <paramref name="property" /> of <paramref name="entity" /> in: <c>int</c>, <c>integer</c>, <c>bigint</c>, <c>uniqueidentifier</c>, <c>uuid</c>.</summary>
    public async Task<string> ColumnTypeAsync(DbContext db, Type entity, string property)
    {
        var (table, column) = Where(db, entity, property);

        return Assert.Single(IsSqlServer
            ? await db.Database
                .SqlQuery<string>($"SELECT DATA_TYPE AS [Value] FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = {Schema} AND TABLE_NAME = {table} AND COLUMN_NAME = {column}")
                .ToListAsync(Ct)
            : await db.Database
                .SqlQuery<string>($"SELECT data_type AS \"Value\" FROM information_schema.columns WHERE table_schema = {Schema} AND table_name = {table} AND column_name = {column}")
                .ToListAsync(Ct));
    }

    /// <summary>What the column holds in every row, as the number the server keeps, smallest first.</summary>
    public async Task<List<long>> NumbersAsync(DbContext db, Type entity, string property)
    {
        var (table, column) = Where(db, entity, property);
        var sql = IsSqlServer
            ? $"SELECT CAST([{column}] AS bigint) AS [Value] FROM [{Schema}].[{table}] ORDER BY 1"
            : $"SELECT CAST(\"{column}\" AS bigint) AS \"Value\" FROM \"{Schema}\".\"{table}\" ORDER BY 1";

        // Identifiers of the model, not a value of anybody's.
#pragma warning disable EF1002
        return await db.Database.SqlQueryRaw<long>(sql).ToListAsync(Ct);
#pragma warning restore EF1002
    }

    /// <summary>
    ///     Sets the key's numbering of <paramref name="entity" /> so that the NEXT row is numbered <paramref name="last" />
    ///     plus one: the table must have held a row already, which is when SQL Server counts on from the number it is given.
    /// </summary>
    public async Task ReseedAsync(DbContext db, Type entity, long last)
    {
        var type = db.Model.FindEntityType(entity)!;
        var (table, id) = Where(db, entity, type.FindPrimaryKey()!.Properties.Single().Name);
        var number = last.ToString(CultureInfo.InvariantCulture);

        // Identifiers of the model and a number, not a value of anybody's.
#pragma warning disable EF1002
        if (IsSqlServer)
        {
            await db.Database.ExecuteSqlRawAsync($"DBCC CHECKIDENT ('[{Schema}].[{table}]', RESEED, {number})", Ct);
        }
        else
        {
            await db.Database.ExecuteSqlRawAsync($"SELECT setval(pg_get_serial_sequence('\"{Schema}\".\"{table}\"', '{id}'), {number})", Ct);
        }
#pragma warning restore EF1002
    }

    /// <summary>
    ///     What the release before the soft delete's retirement still does to <paramref name="entity" />'s table during a
    ///     blue-green overlap: a <c>DeletedAt</c> column it stamps, which this release does not map.
    /// </summary>
    public Task AddDeletedAtAsync(DbContext db, Type entity) =>
        RawAsync(db, IsSqlServer
            ? $"ALTER TABLE [{Schema}].[{Table(db, entity)}] ADD [DeletedAt] datetime2 NULL"
            : $"ALTER TABLE \"{Schema}\".\"{Table(db, entity)}\" ADD COLUMN \"DeletedAt\" timestamp NULL");

    /// <summary>The old release's soft delete of every row of <paramref name="entity" />'s table.</summary>
    public Task StampDeletedAtAsync(DbContext db, Type entity) =>
        RawAsync(db, IsSqlServer
            ? $"UPDATE [{Schema}].[{Table(db, entity)}] SET [DeletedAt] = SYSUTCDATETIME()"
            : $"UPDATE \"{Schema}\".\"{Table(db, entity)}\" SET \"DeletedAt\" = now()");

    /// <summary>The next release's contract step: the column dropped.</summary>
    public Task DropDeletedAtAsync(DbContext db, Type entity) =>
        RawAsync(db, IsSqlServer
            ? $"ALTER TABLE [{Schema}].[{Table(db, entity)}] DROP COLUMN [DeletedAt]"
            : $"ALTER TABLE \"{Schema}\".\"{Table(db, entity)}\" DROP COLUMN \"DeletedAt\"");

    private static string Table(DbContext db, Type entity) => db.Model.FindEntityType(entity)!.GetTableName()!;

    // Identifiers of the model, not a value of anybody's.
#pragma warning disable EF1002
    private static Task RawAsync(DbContext db, string sql) => db.Database.ExecuteSqlRawAsync(sql, Ct);
#pragma warning restore EF1002

    private static (string Table, string Column) Where(DbContext db, Type entity, string property)
    {
        var type = db.Model.FindEntityType(entity)!;
        var table = type.GetTableName()!;

        return (table, type.FindProperty(property)!.GetColumnName(StoreObjectIdentifier.Table(table, Schema))!);
    }

    // The configuration and the app's language: all the provider overloads ask the service provider for.
    private static ConfigurationServices App(string connectionString) =>
        new(new ConfigurationBuilder()
            .AddInMemoryCollection([new KeyValuePair<string, string?>("Rask:ConnectionStrings:App", connectionString)])
            .Build());

    private sealed class ConfigurationServices(IConfiguration configuration) : IServiceProvider, IAppLanguageSource
    {
        public string AppLanguage => "hu";

        public object? GetService(Type serviceType) =>
            serviceType == typeof(IConfiguration) ? configuration
            : serviceType == typeof(IAppLanguageSource) ? this
            : null;
    }
}

/// <summary>
///     An app wired the way the auth battery wires one, around the assembly's own user type, on a server: a database of its
///     own, made at <see cref="StartAsync" /> and dropped at disposal.
/// </summary>
internal sealed class AuthServerHarness<TDb> : IAsyncDisposable
    where TDb : RaskDbContext
{
    /// <summary>The token the first registration presents.</summary>
    public const string FirstRunToken = "test-first-run-token";

    private readonly AuthLeg _leg;
    private readonly ServiceProvider _provider;

    /// <param name="leg">The server.</param>
    /// <param name="configure">Deviations from the default options.</param>
    public AuthServerHarness(AuthLeg leg, Action<AuthOptions>? configure = null)
    {
        _leg = leg;
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRaskData();
        services.AddDbContextFactory<TDb>(leg.Configure);

        // A real hash at a fraction of the work, registered first so AddRaskAuth's TryAdd keeps it.
        services.AddSingleton(new PasswordHasher(iterations: 1_000));
        services.AddRaskAuth<TDb>(o =>
        {
            o.FirstRunToken = FirstRunToken;
            configure?.Invoke(o);
        });

        _provider = services.BuildServiceProvider();
    }

    public AuthLeg Leg => _leg;

    public IServiceProvider Services => _provider;

    public IAccountFlows Accounts => _provider.GetRequiredService<IAccountFlows>();

    public IAuthSessions Sessions => _provider.GetRequiredService<IAuthSessions>();

    public TDb NewContext() => _provider.GetRequiredService<IDbContextFactory<TDb>>().CreateDbContext();

    /// <summary>Points the read faces and <c>Db</c> at this database for the calling flow. Not async, so call it in the test itself.</summary>
    /// <returns>The binding.</returns>
    public IDisposable BindReadFaces()
    {
        var write = Db.Use(NewContext);
        var read = ReadDb.Use(() =>
        {
            var options = new DbContextOptionsBuilder<RaskReadDbContext>();
            _leg.Configure(options);
            return new RaskReadDbContext(options.Options);
        });

        return new ReadFaceBinding(write, read);
    }

    /// <summary>Makes the tables and runs the start-up work: the model check and the first-run token.</summary>
    public async Task StartAsync()
    {
        await using (var db = NewContext())
        {
            await _leg.RecreateAsync(db);
        }

        foreach (var hosted in _provider.GetServices<IHostedService>())
        {
            await hosted.StartAsync(TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Signs in on one device: the principal a page holds for the session the sign-in started.</summary>
    public async Task<ClaimsPrincipal> SignedInAsync(string email, string password)
    {
        var outcome = await Accounts.ValidateAsync(email, password, client: null, TestContext.Current.CancellationToken);
        Assert.True(outcome.Result.Succeeded, $"{outcome.Result.Error} {outcome.Result.Message}");
        var sessionId = await Sessions.StartAsync(
            AuthPrincipal.UserId(outcome.Principal)!.Value, null, null, persistent: false, TestContext.Current.CancellationToken);

        return (await Sessions.ResumeAsync(sessionId, TestContext.Current.CancellationToken))!;
    }

    // The schema goes while the provider is still there: a context reaches the app's services (its logger factory) on
    // first use, and a disposed provider has none to give.
    public async ValueTask DisposeAsync()
    {
        try
        {
            await using var db = NewContext();
            await _leg.DropAsync(db);
        }
        finally
        {
            await _provider.DisposeAsync();
        }
    }
}

internal sealed class ReadFaceBinding(IDisposable write, IDisposable read) : IDisposable
{
    public void Dispose()
    {
        read.Dispose();
        write.Dispose();
    }
}
