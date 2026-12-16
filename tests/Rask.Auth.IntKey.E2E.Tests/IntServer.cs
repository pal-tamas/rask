using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Auth.IntKey.Tests;
using Rask.Auth.ProviderTests;
using Rask.Data;
using Rask.Values;

namespace Rask.Auth.IntKey.E2E.Tests;

/// <summary>The application context, built as <c>RaskApp</c>'s is: the app's own model, then the account tables — in the suite's schema.</summary>
public abstract class IntDb(DbContextOptions options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(AuthLeg.Schema);
        base.OnModelCreating(modelBuilder);
        modelBuilder.AddRaskAuth();
    }
}

// A context type per server: Rask.Auth compiles its session reads once per context type, and EF Core runs a compiled query
// only against the model it was compiled for — which each server builds its own of. An app has one server per context.

/// <summary>The context on SQL Server.</summary>
public sealed class SqlServerIntDb(DbContextOptions<SqlServerIntDb> options) : IntDb(options);

/// <summary>The context on PostgreSQL.</summary>
public sealed class PostgresIntDb(DbContextOptions<PostgresIntDb> options) : IntDb(options);

/// <summary>What an int-keyed app's flows are set up with on a server: the first administrator, a company, a row as the old table held it.</summary>
internal static class IntServer
{
    public const string AdminEmail = "admin@rask.test";
    public const string AdminPassword = "Password1";

    public const string Origin = "https://rask.test";
    public const string RelyingPartyId = "rask.test";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>The first account registered, with the first-run token: the administrator, of no tenant.</summary>
    public static async Task<AuthServerHarness<TDb>> OwnedAsync<TDb>(AuthLeg leg, Action<AuthOptions>? configure = null)
        where TDb : IntDb
    {
        var harness = new AuthServerHarness<TDb>(leg, configure);
        try
        {
            await harness.StartAsync();
            var registered = await harness.Accounts.RegisterAsync(AdminEmail, AdminPassword, AuthServerHarness<TDb>.FirstRunToken, client: null, Cancel);
            Assert.True(registered.Result.Succeeded, $"{registered.Result.Error} {registered.Result.Message}");
        }
        catch
        {
            await harness.DisposeAsync();
            throw;
        }

        return harness;
    }

    /// <summary>The user signing in with <paramref name="email" />, as it is stored now.</summary>
    public static async Task<User> UserAsync<TDb>(AuthServerHarness<TDb> harness, string email)
        where TDb : IntDb
    {
        await using var db = harness.NewContext();
        return await db.Set<User>().AsNoTracking().SingleAsync(u => u.Email == email, Cancel);
    }

    /// <summary>Saves a company named <paramref name="name" />, written straight to its table.</summary>
    /// <returns>The number the store gave it.</returns>
    public static async Task<int> AddTenantAsync<TDb>(AuthServerHarness<TDb> harness, string name)
        where TDb : IntDb
    {
        await using var db = harness.NewContext();
        var entry = db.Entry(Tenant.Blank());
        entry.Property(nameof(Tenant.Name)).CurrentValue = name;
        entry.State = EntityState.Added;
        await db.SaveChangesAsync(Cancel);
        return entry.Entity.Id;
    }

    /// <summary>Writes a row as the app's own users table held it before Rask.Auth signed anybody in: its address, its hash, its tenant if any.</summary>
    /// <returns>The number the store gave it.</returns>
    public static async Task<int> ImportAsync<TDb>(AuthServerHarness<TDb> harness, string email, string hash, int? tenant = null)
        where TDb : IntDb
    {
        await using var db = harness.NewContext();
        var user = User.Blank();
        AccountCredentials.Register(user, email, hash);
        user.GrantRole(Role.User);
        db.Add(user);
        if (tenant is { } member)
        {
            // The old table's tenant, written as the import would: the app's code never sets a user's Tenant.
            db.Entry(user).Property(Columns.TenantId).CurrentValue = member;
        }

        await db.SaveChangesAsync(Cancel);
        return user.Id;
    }

    /// <summary>A reset link's token for the account signing in with <paramref name="email" />, as the reset mail carries it.</summary>
    public static async Task<string> ResetTokenAsync<TDb>(AuthServerHarness<TDb> harness, string email)
        where TDb : IntDb =>
        harness.Services.GetRequiredService<AuthTokens>().ForReset(await UserAsync(harness, email), TimeSpan.FromHours(1));

    public static string Hash(string password) => new PasswordHasher(iterations: 1_000).Hash(password);

    /// <summary>The administrator, their address confirmed — which is what a passkey is gated on.</summary>
    public static async Task<User> ConfirmedAsync<TDb>(AuthServerHarness<TDb> harness)
        where TDb : IntDb
    {
        await using var db = harness.NewContext();
        var user = await db.Set<User>().SingleAsync(u => u.Email == AdminEmail, Cancel);
        user.ConfirmEmail(Moment.Now);
        await db.SaveChangesAsync(Cancel);
        return user;
    }
}
