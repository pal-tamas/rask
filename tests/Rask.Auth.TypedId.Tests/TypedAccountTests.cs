using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data;
using Rask.Wire;

namespace Rask.Auth.TypedId.Tests;

/// <summary>
///     The owner-approved account: <c>User : Aggregate&lt;UserId&gt;, IUser, IBelongsTo&lt;Tenant&gt;</c>, both ids typed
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
        Assert.Equal(acme, (await harness.UserAsync("kovacs@rask.test")).TenantId);
        Assert.Null((await harness.UserAsync("admin@rask.test")).TenantId);
    }

    [Fact]
    public async Task An_account_created_inside_None_belongs_to_no_tenant_and_signs_in_with_none()
    {
        await using var harness = await OwnedAsync("admin@rask.test");
        await harness.AddTenantAsync("Acme");

        var created = await AsAdminAsync(harness, () => Tenant.None(), () => Accounts.Create("second@rask.test", Password, Cancel));
        var outcome = await harness.Accounts.ValidateAsync("second@rask.test", Password, client: null, Cancel);

        Assert.True(created.Succeeded, $"{created.Error} {created.Message}");
        Assert.Null((await harness.UserAsync("second@rask.test")).TenantId);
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
        Assert.Null(stored.TenantId);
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
        var held = await SignedInAsync(harness, "kovacs@rask.test");

        await harness.ChangeAsync("kovacs@rask.test", user => user.JoinTenant(globex));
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
