using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Rask.Data;
using Rask.Testing;

namespace Rask.Auth.Tests;

/// <summary>
///     <c>User.SignIn(name, roles)</c> from Rask.Testing.Data signs a test in as one of the app's users from the row up:
///     the account written when it is missing, the principal Rask.Auth issues for it, and <c>User.Current</c> that row.
/// </summary>
public sealed class TestSignInTests : IDisposable
{
    private static readonly Guid Acme = Guid.Parse("0f8b6f1e-1a59-4d0e-9a3a-4c1f7b2f0a01");

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_signed_in_user_is_their_row_with_its_roles_and_the_claims_a_sign_in_issues()
    {
        await using var database = await Rask.Data.TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Cancel);

        var ann = TestUser.SignIn("Ann@X.io", Role.Admin);

        Assert.Equal("ann@x.io", ann.Email);
        Assert.True(ann.IsInRole(Role.Admin));
        Assert.Equal(((IAccount)ann).AccountId, CurrentUser.Id);
        Assert.True(Current.IsInRole(Role.Admin));
        Assert.False(Current.IsInRole(new Role("owner")));
        Assert.Equal("ann@x.io", Current.Claim(ClaimTypes.Email));
        Assert.Equal("ann@x.io", Current.Principal?.Identity?.Name);
        Assert.Equal(ann.Id, TestUser.Current?.Id);
    }

    [Fact]
    public async Task The_same_name_is_the_same_row_and_a_role_asked_again_is_granted_to_it()
    {
        await using var database = await Rask.Data.TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Cancel);

        var first = TestUser.SignIn("ann@x.io");
        var again = TestUser.SignIn("ann@x.io", Role.Admin);

        var stored = await database.Context.Set<TestUser>().SingleAsync(Cancel);
        Assert.Equal(first.Id, again.Id);
        Assert.Equal(first.Id, stored.Id);
        Assert.Equal([Role.Admin.Name], stored.Roles);
    }

    [Fact]
    public async Task A_later_sign_in_in_the_same_flow_is_someone_else()
    {
        await using var database = await Rask.Data.TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Cancel);

        var ann = TestUser.SignIn("ann@x.io", Role.Admin);
        var bob = TestUser.SignIn("bob@x.io");

        Assert.NotEqual(ann.Id, bob.Id);
        Assert.Equal(bob.Id, TestUser.Current?.Id);
        Assert.False(Current.IsInRole(Role.Admin));
    }

    [Fact]
    public async Task A_user_of_an_account_type_of_no_tenant_signed_in_inside_a_tenant_joins_none_and_is_found_again()
    {
        await using var database = await Rask.Data.TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Cancel);

        TestUser ann, again;
        using (TenantInFlight.Use(Acme))
        {
            ann = TestUser.SignIn("ann@x.io");
            again = TestUser.SignIn("ann@x.io");
        }

        // TestUser says no IBelongsTo<Tenant>, so nothing would keep it apart from another tenant's accounts (RASK375).
        Assert.Null(await database.Context.Set<TestUser>().Select(u => EF.Property<Guid?>(u, Columns.TenantId)).SingleAsync(Cancel));
        Assert.Null(Current.Principal?.FindFirst(TenantInFlight.ClaimType));
        Assert.Equal(ann.Id, again.Id);
        Assert.Equal(1, await database.Context.Set<TestUser>().CountAsync(Cancel));
    }
}
