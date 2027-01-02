using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Data;
using Rask.Tests.Shared;

namespace Rask.Auth.SignInName.Tests;

/// <summary>
///     The application context, built as <c>RaskApp</c>'s is: the app's own model — <see cref="User" /> with its
///     <see cref="Username" /> column — and then the account tables.
/// </summary>
internal sealed class NameDb(DbContextOptions<NameDb> options) : RaskDbContext(options), ITenantScoped
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.AddRaskAuth();
    }
}

/// <summary>A real-SQLite app, its database in memory and its own, wired the way the auth battery wires one, around <see cref="User" />.</summary>
internal sealed class NameHarness : IAsyncDisposable
{
    /// <summary>The token the first registration presents.</summary>
    public const string FirstRunToken = "test-first-run-token";

    private readonly ServiceProvider _provider;
    private readonly InMemorySqlite _database = new();

    /// <param name="configure">Deviations from the default options.</param>
    /// <param name="extraServices">Registrations a test adds last, such as the context a <c>Db.Transaction</c> opens.</param>
    public NameHarness(Action<AuthOptions>? configure = null, Action<IServiceCollection>? extraServices = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRaskData();
        services.AddDbContextFactory<NameDb>((sp, o) => o
            .UseSqlite(_database.ConnectionString)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));

        // A real hash at a fraction of the work, registered first so AddRaskAuth's TryAdd keeps it.
        services.AddSingleton(new PasswordHasher(iterations: 1_000));
        services.AddRaskAuth<NameDb>(o =>
        {
            o.FirstRunToken = FirstRunToken;
            configure?.Invoke(o);
        });

        extraServices?.Invoke(services);

        _provider = services.BuildServiceProvider();
    }

    public IServiceProvider Services => _provider;

    public IAccountFlows Accounts => _provider.GetRequiredService<IAccountFlows>();

    public IAuthSessions Sessions => _provider.GetRequiredService<IAuthSessions>();

    /// <summary>Creates the schema and runs the start-up work: the model check and the first-run token.</summary>
    public async Task StartAsync()
    {
        await using (var db = NewContext())
        {
            await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        }

        foreach (var hosted in _provider.GetServices<IHostedService>())
        {
            await hosted.StartAsync(TestContext.Current.CancellationToken);
        }
    }

    public NameDb NewContext() => _provider.GetRequiredService<IDbContextFactory<NameDb>>().CreateDbContext();

    /// <summary>The user named <paramref name="name" />, as it is stored now.</summary>
    public async Task<User> UserAsync(string name)
    {
        // Every partner's accounts, as a test reads what it seeded: the accounts are the tenant in flight's otherwise.
        using var across = TenantInFlight.Across();
        await using var db = NewContext();
        var username = new Username(name);
        return await db.Set<User>().AsNoTracking().SingleAsync(u => u.Username == username, TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        await _database.DisposeAsync();
    }
}
