using Microsoft.EntityFrameworkCore;

namespace Rask.Auth.Tests;

/// <summary>
///     <c>Prune:Passkey</c>'s question on SQL Server and PostgreSQL, for an account keyed by a <see cref="Guid" />: asked of
///     the account's key column alone, never compared with the passkey's column.
/// </summary>
public sealed class PasskeyOrphansTests
{
    [Theory]
    [MemberData(nameof(ServerProviders.Names), MemberType = typeof(ServerProviders))]
    public void The_accounts_a_passkey_names_are_asked_for_by_the_guid_key_column_alone(string provider)
    {
        using var db = new AuthDbContext(ServerProviders.On<AuthDbContext>(provider));

        var sql = PasskeyOrphans<TestUser, Guid>.Accounts(db, [Guid.NewGuid()]).ToQueryString();

        Assert.Contains(db.Model.FindEntityType(typeof(TestUser))!.GetTableName()!, sql, StringComparison.Ordinal);
        Assert.DoesNotContain("auth_passkeys", sql, StringComparison.Ordinal);
    }
}
