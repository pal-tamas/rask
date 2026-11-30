using Microsoft.EntityFrameworkCore;
using Rask.Tests.Shared;
using Rask.Values;

namespace Rask.Auth.SignInName.Tests;

/// <summary>
///     <c>Prune:Passkey</c> over an account keyed by text holding a Guid, which no provider compares with the passkey's
///     <see cref="Guid" /> column as stored: a passkey whose account exists is never taken for an orphan.
/// </summary>
public sealed class PasskeyOrphansTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_passkey_of_a_text_keyed_account_that_exists_is_kept_and_an_orphan_is_matched()
    {
        await using var harness = new NameHarness();
        await harness.StartAsync();
        await harness.Accounts.RegisterAsync("admin", "Password1", NameHarness.FirstRunToken, client: null, Cancel);
        await using var db = harness.NewContext();
        db.Add(Passkey.Register(Guid.Parse((await harness.UserAsync("admin")).Id), "Phone", [1], [4, 5, 6], -7, 0, backedUp: false, null, Timestamp.Now));
        db.Add(Passkey.Register(Guid.NewGuid(), "Orphan", [2], [4, 5, 6], -7, 0, backedUp: false, null, Timestamp.Now));
        await db.SaveChangesAsync(Cancel);

        var which = await PasskeyOrphans<User, string>.Which(db, Cancel);
        var matched = await db.Set<Passkey>().Where(which).Select(p => p.Name).ToListAsync(Cancel);

        Assert.Equal(["Orphan"], matched);
    }

    [Theory]
    [MemberData(nameof(ServerProviders.Names), MemberType = typeof(ServerProviders))]
    public void The_accounts_a_passkey_names_are_asked_for_by_the_text_key_column_alone(string provider)
    {
        using var db = new NameDb(ServerProviders.On<NameDb>(provider));

        var sql = PasskeyOrphans<User, string>.Accounts(db, [Guid.NewGuid()]).ToQueryString();

        Assert.Contains(db.Model.FindEntityType(typeof(User))!.GetTableName()!, sql, StringComparison.Ordinal);
        Assert.DoesNotContain("auth_passkeys", sql, StringComparison.Ordinal);
    }
}
