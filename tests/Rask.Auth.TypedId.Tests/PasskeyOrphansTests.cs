using Microsoft.EntityFrameworkCore;
using Rask.Tests.Shared;
using Rask.Values;

namespace Rask.Auth.TypedId.Tests;

/// <summary>
///     <c>Prune:Passkey</c> over an account keyed by a typed id, which SQLite stores as lower-case text while a passkey keeps
///     its account as an upper-case <see cref="Guid" />: a passkey whose account exists is never taken for an orphan.
/// </summary>
public sealed class PasskeyOrphansTests
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_passkey_of_a_typed_account_that_exists_is_kept_and_an_orphan_is_matched()
    {
        await using var harness = new TypedHarness();
        await harness.StartAsync();
        await harness.Accounts.RegisterAsync("admin@rask.test", "Password1", TypedHarness.FirstRunToken, client: null, Cancel);
        await using var db = harness.NewContext();
        db.Add(Passkey.Register((await harness.UserAsync("admin@rask.test")).Id.Value, "Phone", [1], [4, 5, 6], -7, 0, backedUp: false, null, Timestamp.Now));
        db.Add(Passkey.Register(Guid.NewGuid(), "Orphan", [2], [4, 5, 6], -7, 0, backedUp: false, null, Timestamp.Now));
        await db.SaveChangesAsync(Cancel);

        var which = await PasskeyOrphans<User, UserId>.Which(db, Cancel);
        var matched = await db.Set<Passkey>().Where(which).Select(p => p.Name).ToListAsync(Cancel);

        Assert.Equal(["Orphan"], matched);
    }

    [Theory]
    [MemberData(nameof(ServerProviders.Names), MemberType = typeof(ServerProviders))]
    public void The_accounts_a_passkey_names_are_asked_for_by_the_typed_key_column_alone(string provider)
    {
        using var db = new TypedDb(ServerProviders.On<TypedDb>(provider));

        var sql = PasskeyOrphans<User, UserId>.Accounts(db, [Guid.NewGuid()]).ToQueryString();

        Assert.Contains(db.Model.FindEntityType(typeof(User))!.GetTableName()!, sql, StringComparison.Ordinal);
        Assert.DoesNotContain("auth_passkeys", sql, StringComparison.Ordinal);
    }
}
