using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Data;
using Rask.Tests.Shared;

namespace Rask.Auth.IntKey.Tests;

/// <summary>The application context, built as <c>RaskApp</c>'s is: the app's own model, then the account tables.</summary>
internal sealed class IntDb(DbContextOptions<IntDb> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.AddRaskAuth();
    }
}

/// <summary>A real-SQLite app, its database in memory and its own, wired the way the auth battery wires one, around <see cref="User" />.</summary>
internal sealed class IntHarness : IAsyncDisposable
{
    /// <summary>The token the first registration presents.</summary>
    public const string FirstRunToken = "test-first-run-token";

    private readonly ServiceProvider _provider;
    private readonly InMemorySqlite _database = new();

    /// <param name="configure">Deviations from the default options.</param>
    public IntHarness(Action<AuthOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddRaskData();
        services.AddDbContextFactory<IntDb>((sp, o) => o
            .UseSqlite(_database.ConnectionString)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));

        // A real hash at a fraction of the work, registered first so AddRaskAuth's TryAdd keeps it.
        services.AddSingleton(new PasswordHasher(iterations: 1_000));
        services.AddRaskAuth<IntDb>(o =>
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

    /// <summary>Points the read faces at this database for the calling flow. Not async, so call it in the test itself.</summary>
    /// <returns>The binding.</returns>
    public IDisposable BindReadFaces()
    {
        var write = Db.Use(NewContext);
        var options = new DbContextOptionsBuilder<RaskReadDbContext>().UseSqlite(_database.ConnectionString).Options;
        return new Both(write, ReadDb.Use(() => new RaskReadDbContext(options)));
    }

    private sealed class Both(IDisposable write, IDisposable read) : IDisposable
    {
        public void Dispose()
        {
            read.Dispose();
            write.Dispose();
        }
    }

    public IntDb NewContext() => _provider.GetRequiredService<IDbContextFactory<IntDb>>().CreateDbContext();

    /// <summary>The user signing in with <paramref name="email" />, as it is stored now.</summary>
    public async Task<User> UserAsync(string email)
    {
        await using var db = NewContext();
        return await db.Set<User>().AsNoTracking().SingleAsync(u => u.Email == email, TestContext.Current.CancellationToken);
    }

    /// <summary>Saves a company named <paramref name="name" />, written straight to its table.</summary>
    /// <returns>The number the store gave it.</returns>
    public async Task<int> AddTenantAsync(string name)
    {
        await using var db = NewContext();
        var entry = db.Entry(Tenant.Blank());
        entry.Property(nameof(Tenant.Name)).CurrentValue = name;
        entry.State = EntityState.Added;
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return entry.Entity.Id;
    }

    /// <summary>
    ///     Writes a row as the app's own users table held it before Rask.Auth signed anybody in: its address, its password's
    ///     hash as the old sign-in wrote it, and its tenant, if any.
    /// </summary>
    /// <returns>The number the store gave it.</returns>
    public async Task<int> ImportAsync(string email, string hash, int? tenant = null)
    {
        await using var db = NewContext();
        var user = User.Blank();
        AccountCredentials.Register(user, email, hash);
        user.GrantRole(Role.User);
        db.Add(user);
        if (tenant is { } member)
        {
            // The old table's tenant, written as the import would: the app's code never sets a user's Tenant.
            db.Entry(user).Property(Columns.TenantId).CurrentValue = member;
        }

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return user.Id;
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
