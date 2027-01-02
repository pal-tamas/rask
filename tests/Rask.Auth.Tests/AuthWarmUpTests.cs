using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;

namespace Rask.Auth.Tests;

/// <summary>
///     The reads a sign-in and a signed-in visit run first are run once at start, before the host listens, so the first
///     person after a deploy does not pay for compiling them. They read for nobody and write nothing.
/// </summary>
public sealed class AuthWarmUpTests
{
    private const string Owner = "owner@example.com";

    [Fact]
    public async Task The_start_reads_a_session_and_an_account_for_nobody_and_writes_nothing()
    {
        await using var harness = new AuthHarness();
        await harness.StartAsync();
        using (var scope = harness.NewScope())
        {
            var accounts = scope.ServiceProvider.GetRequiredService<AccountService<TestUser, Guid>>();
            var owner = await accounts.RegisterAsync(Owner, "Password1", AuthHarness.FirstRunTokenValue, client: null, TestContext.Current.CancellationToken);
            Assert.True(owner.Result.Succeeded, $"harness setup failed: {owner.Result.Error}");
        }

        var before = await RowsAsync(harness);

        await WarmUp(harness).WarmUp(TestContext.Current.CancellationToken);

        Assert.Equal(before, await RowsAsync(harness));
    }

    [Fact]
    public async Task Over_a_database_with_no_tables_yet_the_start_reads_nothing_and_says_nothing_failed()
    {
        await using var harness = new AuthHarness();
        await DropTablesAsync(harness);

        // A query over a table that is not there throws; asked first whether there are tables, the step does not read.
        await WarmUp(harness).WarmUp(TestContext.Current.CancellationToken);

        Assert.False(await Store(harness).IsClaimedAsync(TestContext.Current.CancellationToken));
    }

    // The harness makes its schema as it starts; an E2E host's database has none until the test makes it.
    private static async Task DropTablesAsync(AuthHarness harness)
    {
        await using var db = harness.NewContext();
        await db.Database.OpenConnectionAsync(TestContext.Current.CancellationToken);
        var tables = await db.Database
            .SqlQueryRaw<string>("SELECT name AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'")
            .ToListAsync(TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF", TestContext.Current.CancellationToken);
        foreach (var table in tables)
        {
#pragma warning disable EF1003 // the names are the database's own, read just above
            await db.Database.ExecuteSqlRawAsync("DROP TABLE \"" + table + "\"", TestContext.Current.CancellationToken);
#pragma warning restore EF1003
        }
    }

    private static IWarmUp WarmUp(AuthHarness harness) =>
        Assert.Single(harness.Services.GetServices<IWarmUp>().OfType<AuthWarmUp<AuthDbContext, TestUser, Guid>>());

    private static IInstanceClaimStore Store(AuthHarness harness) => harness.Services.GetRequiredService<IInstanceClaimStore>();

    // Every session and account row, as it is stored: what a warm-up must leave as it found it.
    private static async Task<(int Sessions, string Owner)> RowsAsync(AuthHarness harness)
    {
        await using var db = harness.NewContext();
        var sessions = await db.Set<Session>().IgnoreQueryFilters().CountAsync(TestContext.Current.CancellationToken);
        var owner = await db.Set<TestUser>().AsNoTracking().SingleAsync(TestContext.Current.CancellationToken);
        return (sessions, $"{owner.Email} {owner.UpdatedAt}");
    }
}
