using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Background;
using Rask.Cqrs;
using Rask.Data;
using Rask.Values;

namespace Rask.Auth.Tests;

/// <summary>
/// <c>Prune:Passkey</c>: Rask's own account removal takes an account's passkeys with it, so the prune clears what is left
/// when the account goes another way — the app's own <c>User.Delete(id)</c>, a hand-run <c>DELETE</c> — and keeps the
/// passkeys of every account that is still there.
/// </summary>
public sealed class PasskeyPruneTests
{
    private const string Owner = "owner@example.com";

    [Fact]
    public async Task The_prune_deletes_a_passkey_whose_account_is_gone_daily_and_keeps_the_rest()
    {
        await using var harness = await RegisteredAsync();
        await AddPasskeysAsync(harness, ("Phone", (await harness.UserAsync(Owner))!.Id), ("Orphan", Guid.NewGuid()));

        await BatteryPrune.Run(harness.Services, "Passkey", TestContext.Current.CancellationToken);

        Assert.Equal(["Phone"], await NamesAsync(harness));
        Assert.Equal("daily at 03:00", BatteryPrune.Of(harness.Services, "Passkey").Schedule!.ToString());
    }

    private static async Task<AuthHarness> RegisteredAsync()
    {
        var harness = new AuthHarness(extraServices: s =>
        {
            s.AddRaskCqrs();
            s.AddRaskData<AuthDbContext>();
            s.AddRaskJobs<AuthDbContext>();
        });
        await harness.StartAsync();
        using var scope = harness.NewScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService<TestUser, Guid>>();
        await accounts.RegisterAsync(Owner, "correct horse battery staple", AuthHarness.FirstRunTokenValue, client: null);
        return harness;
    }

    private static async Task AddPasskeysAsync(AuthHarness harness, params (string Name, Guid UserId)[] passkeys)
    {
        await using var db = harness.NewContext();
        byte id = 0;
        foreach (var (name, userId) in passkeys)
        {
            db.Add(Passkey.Register(userId, name, [++id], [4, 5, 6], -7, 0, backedUp: false, null, Timestamp.Now));
        }

        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<List<string>> NamesAsync(AuthHarness harness)
    {
        await using var db = harness.NewContext();
        return await db.Set<Passkey>().IgnoreQueryFilters().Select(p => p.Name).ToListAsync(TestContext.Current.CancellationToken);
    }
}
