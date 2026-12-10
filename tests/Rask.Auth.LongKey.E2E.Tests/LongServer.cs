using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Auth.LongKey.Tests;
using Rask.Auth.ProviderTests;
using Rask.Data;
using Rask.Values;

namespace Rask.Auth.LongKey.E2E.Tests;

/// <summary>The application context, built as <c>RaskApp</c>'s is: the app's own model, then the account tables — in the suite's schema.</summary>
internal sealed class LongDb(DbContextOptions<LongDb> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(AuthLeg.Schema);
        base.OnModelCreating(modelBuilder);
        modelBuilder.AddRaskAuth();
    }
}

/// <summary>What a long-keyed app's flows are set up with on a server.</summary>
internal static class LongServer
{
    public const string AdminEmail = "admin@rask.test";
    public const string AdminPassword = "Password1";

    public const string Origin = "https://rask.test";
    public const string RelyingPartyId = "rask.test";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>The first account registered, with the first-run token: the administrator.</summary>
    public static async Task<AuthServerHarness<LongDb>> OwnedAsync(AuthLeg leg, Action<AuthOptions>? configure = null)
    {
        var harness = new AuthServerHarness<LongDb>(leg, configure);
        try
        {
            await harness.StartAsync();
            var registered = await harness.Accounts.RegisterAsync(AdminEmail, AdminPassword, AuthServerHarness<LongDb>.FirstRunToken, client: null, Cancel);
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
    public static async Task<User> UserAsync(AuthServerHarness<LongDb> harness, string email)
    {
        await using var db = harness.NewContext();
        return await db.Set<User>().AsNoTracking().SingleAsync(u => u.Email == email, Cancel);
    }

    /// <summary>A reset link's token for the account signing in with <paramref name="email" />, as the reset mail carries it.</summary>
    public static async Task<string> ResetTokenAsync(AuthServerHarness<LongDb> harness, string email) =>
        harness.Services.GetRequiredService<AuthTokens>().ForReset(await UserAsync(harness, email), TimeSpan.FromHours(1));

    /// <summary>The administrator, their address confirmed — which is what a passkey is gated on.</summary>
    public static async Task<User> ConfirmedAsync(AuthServerHarness<LongDb> harness)
    {
        await using var db = harness.NewContext();
        var user = await db.Set<User>().SingleAsync(u => u.Email == AdminEmail, Cancel);
        user.ConfirmEmail(Timestamp.Now);
        await db.SaveChangesAsync(Cancel);
        return user;
    }
}
