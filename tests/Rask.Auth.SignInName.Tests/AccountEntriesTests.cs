using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Data;
using Rask.Testing;
using Rask.Wire;

#pragma warning disable RASK014 // the page below is a test's root, built with its user's id

namespace Rask.Auth.SignInName.Tests;

/// <summary>
///     The user's own entries — <c>User.Create(name, password, fullName)</c>, <c>User.Update(id, version, name, password,
///     fullName)</c>, <c>User.Delete(id)</c> — as an admin page calls them, on the app that asked: keyed by text, signing in
///     by name, its users in tenants. Each refusal lands under the parameter it is about, as every entry's does.
/// </summary>
public sealed class AccountEntriesTests
{
    private const string Password = "Password1";
    private const string NewPassword = "NewPassword2";

    private static readonly Guid Acme = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
    private static readonly Guid Globex = Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_account_its_entry_creates_has_its_own_columns_joins_the_tenant_in_flight_and_signs_in()
    {
        await using var harness = await AdministeredAsync();

        var made = await AsAdminAsync(harness, Acme, () => User.Create(" kovacs ", Password, "Kovács Anna", Cancel));

        var stored = await harness.UserAsync("kovacs");
        Assert.Equal(made.Id, stored.Id);
        Assert.Equal("Kovács Anna", stored.FullName);
        Assert.Equal(Acme, stored.TenantId);
        Assert.Equal(new[] { Role.User.Name }, stored.Roles);
        Assert.True((await harness.Accounts.ValidateAsync("kovacs", Password, client: null, Cancel)).Result.Succeeded);
    }

    [Fact]
    public async Task A_taken_name_is_refused_under_name_and_a_short_password_under_password()
    {
        await using var harness = await AdministeredAsync();
        await AsAdminAsync(harness, Acme, () => User.Create("kovacs", Password, cancellationToken: Cancel));

        var taken = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => AsAdminAsync(harness, Globex, () => User.Create("kovacs", Password, cancellationToken: Cancel)));
        var weak = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => AsAdminAsync(harness, Acme, () => User.Create("nagy", "short", cancellationToken: Cancel)));
        var blank = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => AsAdminAsync(harness, Acme, () => User.Create("  ", Password, cancellationToken: Cancel)));

        Assert.Equal(new[] { "Name" }, Assert.Single(taken.Failures).Fields);
        Assert.Equal("Another account already signs in with this name.", taken.Sentence);
        Assert.Equal(new[] { "Password" }, Assert.Single(weak.Failures).Fields);
        Assert.Equal("Passwords must be at least 8 characters.", weak.Sentence);
        Assert.Equal(new[] { "Name" }, Assert.Single(blank.Failures).Fields);
        Assert.Equal(2, await AccountCountAsync(harness));
    }

    [Fact]
    public async Task One_update_changes_the_own_column_the_name_and_the_password_and_a_blank_password_keeps_it()
    {
        await using var harness = await AdministeredAsync();
        await AsAdminAsync(harness, Acme, () => User.Create("kovacs", Password, "Kovács Anna", Cancel));
        var read = await harness.UserAsync("kovacs");

        var changed = await AsAdminAsync(harness, Acme, () => User.Update(read.Id, read.Version, "szabo", NewPassword, "Szabó Anna", Cancel));
        var kept = await AsAdminAsync(harness, Acme, () => User.Update(read.Id, "szabo", "  ", "Szabó Anna Mária", Cancel));

        Assert.Equal(read.Id, changed.Id);
        Assert.Equal("Szabó Anna Mária", (await harness.UserAsync("szabo")).FullName);
        Assert.True(kept.Version > read.Version);
        Assert.True((await harness.Accounts.ValidateAsync("szabo", NewPassword, client: null, Cancel)).Result.Succeeded);
        Assert.False((await harness.Accounts.ValidateAsync("kovacs", Password, client: null, Cancel)).Result.Succeeded);
    }

    [Fact]
    public async Task An_update_refused_for_its_name_or_its_version_leaves_the_own_columns_as_they_were()
    {
        await using var harness = await AdministeredAsync();
        await AsAdminAsync(harness, Acme, () => User.Create("kovacs", Password, "Kovács Anna", Cancel));
        await AsAdminAsync(harness, Acme, () => User.Create("nagy", Password, "Nagy Éva", Cancel));
        var nagy = await harness.UserAsync("nagy");
        await AsAdminAsync(harness, Acme, () => User.Update(nagy.Id, "nagy", null, "Nagy Éva Mária", Cancel));

        var taken = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => AsAdminAsync(harness, Acme, () => User.Update(nagy.Id, "kovacs", null, "Changed", Cancel)));
        var stale = await Record.ExceptionAsync(() => AsAdminAsync(harness, Acme, () => User.Update(nagy.Id, nagy.Version, "nagy", null, "Changed", Cancel)));

        Assert.Equal(new[] { "Name" }, Assert.Single(taken.Failures).Fields);
        Assert.IsAssignableFrom<Conflict>(stale);
        Assert.Equal("Nagy Éva Mária", (await harness.UserAsync("nagy")).FullName);
    }

    [Fact]
    public async Task A_deleted_account_takes_its_sessions_and_another_tenant_s_account_is_not_found()
    {
        await using var harness = await AdministeredAsync();
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create("kovacs", Password, cancellationToken: Cancel));
        var nagy = await AsAdminAsync(harness, Acme, () => User.Create("nagy", Password, cancellationToken: Cancel));
        var theirs = await harness.Sessions.StartAsync(Guid.Parse(kovacs.Id), null, null, persistent: false, Cancel);

        await AsAdminAsync(harness, Acme, async () =>
        {
            await User.Delete(kovacs.Id);
            return true;
        });
        var elsewhere = await Record.ExceptionAsync(() => AsAdminAsync(harness, Globex, async () =>
        {
            await User.Delete(nagy.Id);
            return true;
        }));

        Assert.Null(await harness.Sessions.ResumeAsync(theirs, Cancel));
        Assert.False((await harness.Accounts.ValidateAsync("kovacs", Password, client: null, Cancel)).Result.Succeeded);
        Assert.IsAssignableFrom<NotFound>(elsewhere);
        Assert.Equal(nagy.Id, (await harness.UserAsync("nagy")).Id);
    }

    [Fact]
    public async Task A_users_page_whose_user_somebody_changed_meanwhile_is_told_once_and_the_second_press_deletes_them()
    {
        await using var harness = await AdministeredAsync();
        using var toasts = Toast.Fake();
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create("kovacs", Password, "Kovács Anna", Cancel));

        var (afterTheFirst, afterTheSecond) = await AsAdminAsync(harness, Acme, async () =>
        {
            var page = await UserPageAsync(harness, kovacs.Id);
            await User.Update(kovacs.Id, "kovacs", null, "Kovács Anna Mária", Cancel);

            await page.Click("Delete");
            var first = (await User.FindOrDefault(kovacs.Id, Cancel))?.FullName;
            await page.Click("Delete");

            return (first, await User.FindOrDefault(kovacs.Id, Cancel));
        });

        Assert.Equal("Kovács Anna Mária", afterTheFirst);
        Assert.Null(afterTheSecond);
        toasts.Shown("Someone changed this meanwhile. We reloaded it — review it and try again.").Once();
    }

    [Fact]
    public async Task A_users_page_whose_user_stands_as_it_shows_them_deletes_them_on_the_first_press()
    {
        await using var harness = await AdministeredAsync();
        using var toasts = Toast.Fake();
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create("kovacs", Password, "Kovács Anna", Cancel));

        var stored = await AsAdminAsync(harness, Acme, async () =>
        {
            var page = await UserPageAsync(harness, kovacs.Id);
            await User.Update(kovacs.Id, "kovacs", null, "Changed", Cancel);
            await User.Update(kovacs.Id, "kovacs", null, "Kovács Anna", Cancel);

            await page.Click("Delete");

            return await User.FindOrDefault(kovacs.Id, Cancel);
        });

        Assert.Null(stored);
        toasts.Shown("Someone changed this meanwhile. We reloaded it — review it and try again.").Never();
    }

    [Fact]
    public async Task A_users_page_whose_user_somebody_deleted_already_says_so_and_names_no_id()
    {
        await using var harness = await AdministeredAsync();
        using var toasts = Toast.Fake();
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create("kovacs", Password, cancellationToken: Cancel));

        await AsAdminAsync(harness, Acme, async () =>
        {
            var page = await UserPageAsync(harness, kovacs.Id);
            await User.Delete(kovacs.Id, Cancel);

            await page.Click("Delete");

            return true;
        });

        toasts.Shown("Someone deleted this in the meantime.").Once();
    }

    [Fact]
    public async Task A_signed_in_user_who_is_not_an_administrator_is_forbidden_to_create_one()
    {
        await using var harness = await AdministeredAsync();
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create("kovacs", Password, cancellationToken: Cancel));
        await using var scope = harness.Services.CreateAsyncScope();

        Exception? refused;
        using (Db.UseScope(scope.ServiceProvider))
        using (Current.UseUser(Guid.Parse(kovacs.Id)))
        using (TenantInFlight.Use(Acme))
        {
            refused = await Record.ExceptionAsync(() => User.Create("nagy", Password, cancellationToken: Cancel));
        }

        Assert.IsAssignableFrom<Forbidden>(refused);
        Assert.Equal(2, await AccountCountAsync(harness));
    }

    // The first account registered, by name, with the first-run token: the administrator, who belongs to no tenant. The
    // entries run as every entry does, so the app's context is registered for Rask.Data.
    private static async Task<NameHarness> AdministeredAsync(Action<IServiceCollection>? extraServices = null)
    {
        var harness = new NameHarness(extraServices: services =>
        {
            services.AddRaskData<NameDb>();
            extraServices?.Invoke(services);
        });
        await harness.StartAsync();
        var registered = await harness.Accounts.RegisterAsync("admin", Password, NameHarness.FirstRunToken, client: null, Cancel);
        Assert.True(registered.Result.Succeeded, $"{registered.Result.Error} {registered.Result.Message}");

        return harness;
    }

    // What an admin page's handler does: the signed-in administrator, working in the tenant they chose.
    private static async Task<T> AsAdminAsync<T>(NameHarness harness, Guid tenant, Func<Task<T>> work)
    {
        var admin = Guid.Parse((await harness.UserAsync("admin")).Id);
        await using var scope = harness.Services.CreateAsyncScope();
        using (Db.UseScope(scope.ServiceProvider))
        using (Current.UseUser(admin))
        using (TenantInFlight.Use(tenant))
        {
            return await work();
        }
    }

    private static async Task<Rendered> UserPageAsync(NameHarness harness, string id)
    {
        var page = Rendered.Render(new UserPage(id), harness.Services);
        await page.Settled();
        return page;
    }

    private static async Task<int> AccountCountAsync(NameHarness harness)
    {
        using var across = TenantInFlight.Across();
        await using var db = harness.NewContext();
        return await db.Set<User>().CountAsync(Cancel);
    }

    /// <summary>One user as an administrator's page shows them, with a Delete.</summary>
    private sealed class UserPage(string id) : Component
    {
        private string? _name;

        protected override async Task OnMount() => _name = (await User.Find(id)).FullName;

        protected override Component? Render() =>
            Markup.Div[Markup.P[_name ?? "no name"], Markup.Button.OnClick(() => User.Delete(id))["Delete"]];
    }
}
