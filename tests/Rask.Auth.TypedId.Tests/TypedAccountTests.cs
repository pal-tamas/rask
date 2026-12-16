using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;
using Rask.Wire;

namespace Rask.Auth.TypedId.Tests;

/// <summary>
///     The owner-approved account: <c>User : UserAggregate&lt;UserId&gt;</c> with a <c>BelongsTo&lt;Tenant&gt;? Tenant</c>, both ids typed
///     over a Guid — its key, its sessions, its claims and its tenant.
/// </summary>
public sealed class TypedAccountTests
{
    private const string Password = "Password1";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_account_keyed_by_a_typed_id_signs_in_as_the_guid_it_holds()
    {
        await using var harness = await OwnedAsync("admin@rask.test");

        var outcome = await harness.Accounts.ValidateAsync("admin@rask.test", Password, client: null, Cancel);

        Assert.True(outcome.Result.Succeeded, $"{outcome.Result.Error} {outcome.Result.Message}");
        var stored = await harness.UserAsync("admin@rask.test");
        Assert.NotEqual(Guid.Empty, stored.Id.Value);
        Assert.Equal(stored.Id.Value.ToString(), outcome.Principal!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Null(outcome.Principal!.FindFirstValue(Rask.Data.TenantInFlight.ClaimType));
    }

    [Fact]
    public async Task A_session_of_a_typed_account_resumes_and_ends()
    {
        await using var harness = await OwnedAsync("admin@rask.test");
        var held = await SignedInAsync(harness, "admin@rask.test");
        var stored = await harness.UserAsync("admin@rask.test");

        var resumed = await harness.Sessions.ResumeAsync(SessionOf(held), Cancel);
        await harness.Sessions.EndAsync(SessionOf(held), Cancel);
        var ended = await harness.Sessions.ResumeAsync(SessionOf(held), Cancel);

        Assert.Equal(stored.Id.Value.ToString(), resumed!.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal("admin@rask.test", resumed!.Identity!.Name);
        Assert.Null(ended);
    }

    [Fact]
    public async Task An_account_an_administrator_creates_joins_the_typed_tenant_in_flight()
    {
        await using var harness = await OwnedAsync("admin@rask.test");
        var acme = await harness.AddTenantAsync("Acme");

        var created = await AsAdminAsync(harness, () => Tenant.Use(acme), () => Accounts.Create("kovacs@rask.test", Password, Cancel));

        Assert.True(created.Succeeded, $"{created.Error} {created.Message}");
        Assert.Equal(acme, (await harness.UserAsync("kovacs@rask.test")).Tenant?.Id);
        Assert.Null((await harness.UserAsync("admin@rask.test")).Tenant);
    }

    [Fact]
    public async Task An_account_created_inside_None_belongs_to_no_tenant_and_signs_in_with_none()
    {
        await using var harness = await OwnedAsync("admin@rask.test");
        await harness.AddTenantAsync("Acme");

        var created = await AsAdminAsync(harness, () => Tenant.None(), () => Accounts.Create("second@rask.test", Password, Cancel));
        var outcome = await harness.Accounts.ValidateAsync("second@rask.test", Password, client: null, Cancel);

        Assert.True(created.Succeeded, $"{created.Error} {created.Message}");
        Assert.Null((await harness.UserAsync("second@rask.test")).Tenant);
        Assert.True(outcome.Result.Succeeded, $"{outcome.Result.Error} {outcome.Result.Message}");
        Assert.Null(outcome.Principal!.FindFirstValue(Rask.Data.TenantInFlight.ClaimType));
    }

    [Fact]
    public async Task An_account_the_user_s_own_entry_creates_inside_None_belongs_to_no_tenant()
    {
        await using var harness = await OwnedAsync("admin@rask.test");
        await harness.AddTenantAsync("Acme");

        var made = await AsAdminAsync(harness, () => Tenant.None(), () => User.Create("second@rask.test", Password, Cancel));

        var stored = await harness.UserAsync("second@rask.test");
        Assert.Equal(made.Id, stored.Id);
        Assert.Null(stored.Tenant);
        Assert.True((await harness.Accounts.ValidateAsync("second@rask.test", Password, client: null, Cancel)).Result.Succeeded);
    }

    [Fact]
    public async Task The_users_read_face_lists_the_tenant_in_flight_every_tenant_across_and_the_tenantless_inside_None()
    {
        await using var harness = await OwnedAsync("admin@rask.test");
        var acme = await harness.AddTenantAsync("Acme");
        var globex = await harness.AddTenantAsync("Globex");
        await AsAdminAsync(harness, () => Tenant.Use(acme), () => User.Create("kovacs@rask.test", Password, Cancel));
        await AsAdminAsync(harness, () => Tenant.Use(globex), () => User.Create("nagy@rask.test", Password, Cancel));
        var admin = (await harness.UserAsync("admin@rask.test")).Id;
        using var read = harness.BindReadFaces();

        using (Tenant.Use(acme))
        using (Current.UseUser(admin))
        {
            Assert.Equal(["kovacs@rask.test"], await User.OrderBy(u => u.Email).Select(u => u.Email));
            Assert.Equal(new TenantId?[] { acme }, await User.Where(u => u.Email != "").Select(u => u.TenantId));
            Assert.Equal(admin, User.Current?.Id);
        }

        using (Tenant.Across())
        {
            Assert.Equal(
                ["admin@rask.test", "kovacs@rask.test", "nagy@rask.test"],
                await User.OrderBy(u => u.Email).Select(u => u.Email));
        }

        using (Tenant.None())
        {
            Assert.Equal(["admin@rask.test"], await User.OrderBy(u => u.Email).Select(u => u.Email));
        }

        var signedIn = await harness.Accounts.ValidateAsync("nagy@rask.test", Password, client: null, Cancel);
        Assert.True(signedIn.Result.Succeeded, $"{signedIn.Result.Error} {signedIn.Result.Message}");
    }

    [Fact]
    public async Task A_member_of_a_typed_tenant_carries_the_guid_it_holds_and_follows_a_move()
    {
        await using var harness = await OwnedAsync("admin@rask.test");
        var acme = await harness.AddTenantAsync("Acme");
        var globex = await harness.AddTenantAsync("Globex");
        await AsAdminAsync(harness, () => Tenant.Use(acme), () => Accounts.Create("kovacs@rask.test", Password, Cancel));
        using var read = harness.BindReadFaces();   // a tenant's sign-in reads whether the tenant is archived
        var held = await SignedInAsync(harness, "kovacs@rask.test");

        await harness.MoveAsync("kovacs@rask.test", globex);
        var moved = await harness.Sessions.RevalidateAsync(SessionOf(held), held, used: true, Cancel);

        Assert.Equal(acme.Value.ToString(), held.FindFirstValue(Rask.Data.TenantInFlight.ClaimType));
        Assert.Equal(globex.Value.ToString(), moved!.FindFirstValue(Rask.Data.TenantInFlight.ClaimType));
    }

    [Fact]
    public async Task An_administrator_acts_in_a_typed_tenant_that_exists_and_not_in_one_that_does_not()
    {
        await using var harness = await OwnedAsync("admin@rask.test");
        var acme = await harness.AddTenantAsync("Acme");
        var held = await SignedInAsync(harness, "admin@rask.test");
        using var read = harness.BindReadFaces();

        var chosen = await harness.Accounts.ActInTenantAsync(held, acme.Value, Cancel);
        var unknown = await harness.Accounts.ActInTenantAsync(held, Guid.CreateVersion7(), Cancel);
        var acting = await harness.Sessions.RevalidateAsync(SessionOf(held), held, used: true, Cancel);

        Assert.True(chosen.Succeeded, $"{chosen.Error} {chosen.Message}");
        Assert.Equal(AuthError.NotAllowed, unknown.Error);
        Assert.Equal(acme.Value.ToString(), acting!.FindFirstValue(Rask.Data.TenantInFlight.ClaimType));
    }

    [Fact]
    public async Task The_typed_user_is_current_user_by_its_own_id()
    {
        await using var harness = await OwnedAsync("admin@rask.test");
        var stored = await harness.UserAsync("admin@rask.test");

        Guid? current;
        using (Current.UseUser(stored.Id))
        {
            current = Rask.Data.CurrentUser.Id;
        }

        Assert.Equal(stored.Id.Value, current);
    }

    // The first account registered, with the first-run token: the administrator, of no tenant.
    [Fact]
    public async Task An_archived_tenants_users_neither_sign_in_nor_stay_signed_in_and_its_restore_lets_them_in_again()
    {
        await using var harness = await OwnedAsync("admin@rask.test");
        var acme = await harness.AddTenantAsync("Acme");
        await AsAdminAsync(harness, () => Tenant.Use(acme), () => Accounts.Create("kovacs@rask.test", Password, Cancel));
        using var read = harness.BindReadFaces();   // a tenant's sign-in reads whether the tenant is archived
        var held = await SignedInAsync(harness, "kovacs@rask.test");
        var admin = await SignedInAsync(harness, "admin@rask.test");

        await AsAsync(harness, admin, () => Tenant.Archive(acme, Cancel));
        var refused = await harness.Accounts.ValidateAsync("kovacs@rask.test", Password, client: null, Cancel);
        var resumed = await harness.Sessions.ResumeAsync(SessionOf(held), Cancel);
        var administrator = await harness.Sessions.ResumeAsync(SessionOf(admin), Cancel);
        await AsAsync(harness, admin, () => Tenant.Restore(acme, Cancel));
        var again = await harness.Accounts.ValidateAsync("kovacs@rask.test", Password, client: null, Cancel);

        Assert.Equal(AuthError.AccountArchived, refused.Result.Error);
        Assert.Null(resumed);
        Assert.NotNull(administrator);
        Assert.True(again.Result.Succeeded, $"{again.Result.Error} {again.Result.Message}");
    }

    [Fact]
    public async Task Only_an_administrator_archives_the_tenant()
    {
        await using var harness = await OwnedAsync("admin@rask.test");
        var acme = await harness.AddTenantAsync("Acme");
        await AsAdminAsync(harness, () => Tenant.Use(acme), () => Accounts.Create("kovacs@rask.test", Password, Cancel));
        using var read = harness.BindReadFaces();   // a tenant's sign-in reads whether the tenant is archived
        var user = await SignedInAsync(harness, "kovacs@rask.test");

        var refused = await Assert.ThrowsAnyAsync<Forbidden>(() => AsAsync(harness, user, () => Tenant.Archive(acme, Cancel)));

        Assert.NotNull(refused);
        Assert.True((await harness.Accounts.ValidateAsync("kovacs@rask.test", Password, client: null, Cancel)).Result.Succeeded);
    }

    [Fact]
    public async Task A_role_granted_on_the_user_is_held_after_a_reload_and_carried_by_the_next_sign_in()
    {
        await using var harness = await OwnedAsync("admin@rask.test");
        var billing = new Role("billing");

        await harness.ChangeAsync("admin@rask.test", user => user.GrantRole(billing));
        var reloaded = await harness.UserAsync("admin@rask.test");
        var principal = await SignedInAsync(harness, "admin@rask.test");

        Assert.True(reloaded.IsInRole(billing));
        Assert.True(reloaded.IsInRole(Role.Admin));
        Assert.True(principal.IsInRole("billing"));
    }

    [Fact]
    public async Task A_role_revoked_on_the_user_is_gone_after_a_reload_and_granting_one_twice_keeps_it_once()
    {
        await using var harness = await OwnedAsync("admin@rask.test");
        var billing = new Role("billing");
        await harness.ChangeAsync("admin@rask.test", user =>
        {
            user.GrantRole(billing);
            user.GrantRole(billing);
        });
        var granted = await harness.UserAsync("admin@rask.test");

        await harness.ChangeAsync("admin@rask.test", user => user.RevokeRole(billing));
        var revoked = await harness.UserAsync("admin@rask.test");

        Assert.Single(granted.Roles, r => r == "billing");
        Assert.False(revoked.IsInRole(billing));
        Assert.True(revoked.IsInRole(Role.Admin));
    }

    // An app moving onto Rask.Auth brings its role data with it as a data step: the Roles column holds the names as a JSON
    // array, so an UPDATE from its own roles table is all it takes.
    [Fact]
    public async Task Roles_written_into_the_column_by_a_data_step_are_the_roles_the_user_holds()
    {
        await using var harness = await OwnedAsync("admin@rask.test");
        await AsAdminAsync(harness, () => Tenant.None(), () => Accounts.Create("kovacs@rask.test", Password, Cancel));
        await using (var db = harness.NewContext())
        {
            var users = db.Model.FindEntityType(typeof(User))!;
            var update = "UPDATE \"" + users.GetTableName() + "\" SET \"" + users.FindProperty(nameof(User.Roles))!.GetColumnName() +
                         "\" = '[\"user\",\"billing\"]' WHERE \"" + users.FindProperty(nameof(User.Email))!.GetColumnName() +
                         "\" = 'kovacs@rask.test'";
            await db.Database.ExecuteSqlRawAsync(update, Cancel);
        }

        var stored = await harness.UserAsync("kovacs@rask.test");
        var principal = await SignedInAsync(harness, "kovacs@rask.test");

        Assert.True(stored.IsInRole(new Role("billing")));
        Assert.True(principal.IsInRole("billing"));
    }

    // A write of whoever holds the principal, outside any tenant, as an administrator's page over the tenants is.
    private static async Task AsAsync(TypedHarness harness, ClaimsPrincipal principal, Func<Task> act)
    {
        await using var scope = harness.Services.CreateAsyncScope();
        using (Db.UseScope(scope.ServiceProvider))
        using (Current.UsePrincipal(principal))
        using (Tenant.None())
        {
            await act();
        }
    }

    private static async Task<TypedHarness> OwnedAsync(string email)
    {
        var harness = new TypedHarness();
        await harness.StartAsync();
        var registered = await harness.Accounts.RegisterAsync(email, Password, TypedHarness.FirstRunToken, client: null, Cancel);
        Assert.True(registered.Result.Succeeded, $"{registered.Result.Error} {registered.Result.Message}");

        return harness;
    }

    // The administrator at work in a tenant — or in none — as a page of theirs is.
    private static async Task<T> AsAdminAsync<T>(TypedHarness harness, Func<IDisposable> tenant, Func<Task<T>> act)
    {
        var admin = (await harness.UserAsync("admin@rask.test")).Id;
        await using var scope = harness.Services.CreateAsyncScope();
        using (Db.UseScope(scope.ServiceProvider))
        using (Current.UseUser(admin))
        using (tenant())
        {
            return await act();
        }
    }

    // Signed in on one device: the principal a page holds for the session the sign-in started.
    private static async Task<ClaimsPrincipal> SignedInAsync(TypedHarness harness, string email)
    {
        var outcome = await harness.Accounts.ValidateAsync(email, Password, client: null, Cancel);
        Assert.True(outcome.Result.Succeeded, $"{outcome.Result.Error} {outcome.Result.Message}");
        var userId = Guid.Parse(outcome.Principal!.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var sessionId = await harness.Sessions.StartAsync(userId, null, null, persistent: false, Cancel);

        return (await harness.Sessions.ResumeAsync(sessionId, Cancel))!;
    }

    private static Guid SessionOf(ClaimsPrincipal principal) => Guid.Parse(principal.FindFirstValue("sid")!);
}
