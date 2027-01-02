using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Data;
using Rask.Tests.Shared;

namespace Rask.Auth.LongKey.Tests;

/// <summary>The application context, built as <c>RaskApp</c>'s is: the app's own model, then the account tables.</summary>
internal sealed class LongDb(DbContextOptions<LongDb> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.AddRaskAuth();
    }
}

/// <summary>A real-SQLite app, its database in memory and its own, wired the way the auth battery wires one, around <see cref="User" />.</summary>
internal sealed class LongHarness : IAsyncDisposable
{
    /// <summary>The token the first registration presents.</summary>
    public const string FirstRunToken = "test-first-run-token";

    private readonly ServiceProvider _provider;
    private readonly InMemorySqlite _database = new();

    /// <param name="configure">Deviations from the default options.</param>
    public LongHarness(Action<AuthOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRaskData();
        services.AddDbContextFactory<LongDb>((sp, o) => o
            .UseSqlite(_database.ConnectionString)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));

        // A real hash at a fraction of the work, registered first so AddRaskAuth's TryAdd keeps it.
        services.AddSingleton(new PasswordHasher(iterations: 1_000));
        services.AddRaskAuth<LongDb>(o =>
        {
            o.FirstRunToken = FirstRunToken;
            configure?.Invoke(o);
        });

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

    public LongDb NewContext() => _provider.GetRequiredService<IDbContextFactory<LongDb>>().CreateDbContext();

    /// <summary>The user signing in with <paramref name="email" />, as it is stored now.</summary>
    public async Task<User> UserAsync(string email)
    {
        await using var db = NewContext();
        return await db.Set<User>().AsNoTracking().SingleAsync(u => u.Email == email, TestContext.Current.CancellationToken);
    }

    /// <summary>A reset link's token for the account signing in with <paramref name="email" />, as the reset mail carries it.</summary>
    public async Task<string> ResetTokenAsync(string email) =>
        _provider.GetRequiredService<AuthTokens>().ForReset(await UserAsync(email), TimeSpan.FromHours(1));

    /// <summary>Signs in on one device: the principal a page holds for the session the sign-in started.</summary>
    public async Task<ClaimsPrincipal> SignedInAsync(string email, string password)
    {
        var outcome = await Accounts.ValidateAsync(email, password, client: null, TestContext.Current.CancellationToken);
        Assert.True(outcome.Result.Succeeded, $"{outcome.Result.Error} {outcome.Result.Message}");
        var sessionId = await Sessions.StartAsync(
            AuthPrincipal.UserId(outcome.Principal)!.Value, null, null, persistent: false, TestContext.Current.CancellationToken);

        return (await Sessions.ResumeAsync(sessionId, TestContext.Current.CancellationToken))!;
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        await _database.DisposeAsync();
    }
}
