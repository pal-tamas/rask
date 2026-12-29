using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rask.Core;
using Rask.Data;
using Rask.Testing;
using Rask.Wire;

#pragma warning disable RASK014 // the page below is a test's root, built with its user's id

namespace Rask.Auth.SignInName.Tests;

/// <summary>
///     The user's own entries — <c>User.Create(new() { Name = …, Password = …, FullName = … })</c>,
///     <c>User.Update(id, new() { … })</c>, <c>User.Delete(id)</c> — as an admin page calls them, on the app that asked: keyed by text, signing in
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

        var made = await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = " kovacs ", Password = Password, FullName = "Kovács Anna" }, Cancel));

        var stored = await harness.UserAsync("kovacs");
        Assert.Equal(made.Id, stored.Id);
        Assert.Equal("Kovács Anna", stored.FullName);
        Assert.Equal(Acme, stored.TenantId);
        Assert.Equal(new[] { Role.User.Name }, stored.Roles);
        Assert.True((await harness.Accounts.ValidateAsync("kovacs", Password, client: null, Cancel)).Result.Succeeded);
    }

    // The lines https://rask.sh/docs/guides/authentication/ shows, with no token: `new()` names the request though a user would do as well.
    [Fact]
    public async Task The_create_and_the_update_the_guide_shows_compile_as_written_and_save()
    {
        await using var harness = await AdministeredAsync();
        const string password = Password;

        var saved = await AsAdminAsync(harness, Acme, async () =>
        {
#pragma warning disable xUnit1051 // as the guide writes them
            User user = await User.Create(new() { Name = "kovacs", Password = password, FullName = "Kovács Anna" });
            var id = user.Id;
            await User.Update(id, new() { FullName = "Kovács Anna Mária" });   // what is not said stays: the name, the password, …
#pragma warning restore xUnit1051
            return await User.Find(id, Cancel);
        });

        Assert.Equal("Kovács Anna Mária", saved.FullName);
        Assert.True((await harness.Accounts.ValidateAsync("kovacs", Password, client: null, Cancel)).Result.Succeeded);
    }

    [Fact]
    public async Task A_taken_name_is_refused_under_name_and_a_short_password_under_password()
    {
        await using var harness = await AdministeredAsync();
        await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password }, Cancel));

        var taken = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => AsAdminAsync(harness, Globex, () => User.Create(new() { Name = "kovacs", Password = Password }, Cancel)));
        var weak = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "nagy", Password = "short" }, Cancel)));
        var blank = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "  ", Password = Password }, Cancel)));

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
        await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password, FullName = "Kovács Anna" }, Cancel));
        var read = await harness.UserAsync("kovacs");

        var changed = await AsAdminAsync(harness, Acme, () => User.Update(read.Id, new() { Version = read.Version, Name = "szabo", Password = NewPassword, FullName = "Szabó Anna" }, Cancel));
        var kept = await AsAdminAsync(harness, Acme, () => User.Update(read.Id, new() { Name = "szabo", Password = "  ", FullName = "Szabó Anna Mária" }, Cancel));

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
        await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password, FullName = "Kovács Anna" }, Cancel));
        await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "nagy", Password = Password, FullName = "Nagy Éva" }, Cancel));
        var nagy = await harness.UserAsync("nagy");
        await AsAdminAsync(harness, Acme, () => User.Update(nagy.Id, new() { Name = "nagy", FullName = "Nagy Éva Mária" }, Cancel));

        var taken = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => AsAdminAsync(harness, Acme, () => User.Update(nagy.Id, new() { Name = "kovacs", FullName = "Changed" }, Cancel)));
        var stale = await Record.ExceptionAsync(() => AsAdminAsync(harness, Acme, () => User.Update(nagy.Id, new() { Version = nagy.Version, Name = "nagy", FullName = "Changed" }, Cancel)));

        Assert.Equal(new[] { "Name" }, Assert.Single(taken.Failures).Fields);
        Assert.IsAssignableFrom<Conflict>(stale);
        Assert.Equal("Nagy Éva Mária", (await harness.UserAsync("nagy")).FullName);
    }

    [Fact]
    public async Task An_update_that_says_one_member_changes_that_one_and_leaves_the_name_the_password_and_the_rest()
    {
        await using var harness = await AdministeredAsync();
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password, FullName = "Kovács Anna" }, Cancel));

        await AsAdminAsync(harness, Acme, () => User.Update(kovacs.Id, new() { Password = NewPassword }, Cancel));
        var repassworded = await harness.UserAsync("kovacs");
        await AsAdminAsync(harness, Acme, () => User.Update(kovacs.Id, new() { FullName = "Kovács Anna Mária" }, Cancel));

        Assert.Equal("Kovács Anna", repassworded.FullName);
        Assert.Equal("Kovács Anna Mária", (await harness.UserAsync("kovacs")).FullName);
        Assert.True((await harness.Accounts.ValidateAsync("kovacs", NewPassword, client: null, Cancel)).Result.Succeeded);
    }

    [Fact]
    public async Task A_new_password_ends_the_users_sign_ins_and_a_blank_one_leaves_them()
    {
        await using var harness = await AdministeredAsync();
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password }, Cancel));
        var session = await harness.Sessions.StartAsync(Guid.Parse(kovacs.Id), null, null, persistent: false, Cancel);

        await AsAdminAsync(harness, Acme, () => User.Update(kovacs.Id, new() { Password = "", FullName = "Kovács Anna" }, Cancel));
        var kept = await harness.Sessions.ResumeAsync(session, Cancel);
        await AsAdminAsync(harness, Acme, () => User.Update(kovacs.Id, new() { Password = NewPassword }, Cancel));

        Assert.NotNull(kept);
        Assert.Null(await harness.Sessions.ResumeAsync(session, Cancel));
    }

    [Fact]
    public async Task A_request_read_off_a_user_holds_its_name_and_its_columns_and_no_password()
    {
        await using var harness = await AdministeredAsync();
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password, FullName = "Kovács Anna" }, Cancel));

        var read = await AsAdminAsync(harness, Acme, () => User.UpdateRequest.Of(kovacs.Id, Cancel));

        Assert.Equal(("kovacs", "Kovács Anna"), (read.Name, read.FullName));
        Assert.True(string.IsNullOrEmpty(read.Password));
    }

    [Fact]
    public void A_password_is_read_from_JSON_and_never_written_to_it_nor_told_by_the_request_s_text()
    {
        var create = JsonSerializer.Deserialize<User.CreateRequest>("""{ "Name": "kovacs", "Password": "Password1" }""")!;
        var update = new User.UpdateRequest { Name = "kovacs", Password = Password };

        Assert.Equal(Password, create.Password);
        Assert.Contains("kovacs", JsonSerializer.Serialize(create), StringComparison.Ordinal);
        Assert.DoesNotContain("Password", JsonSerializer.Serialize(create), StringComparison.Ordinal);
        Assert.DoesNotContain("Password", JsonSerializer.Serialize(update), StringComparison.Ordinal);
        Assert.DoesNotContain(Password, create.ToString() + update, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Roles_and_a_tenant_in_a_JSON_body_do_nothing()
    {
        await using var harness = await AdministeredAsync();
        var create = JsonSerializer.Deserialize<User.CreateRequest>(
            $$"""{ "Name": "kovacs", "Password": "Password1", "Roles": ["admin"], "TenantId": "{{Globex}}", "PasswordHash": "x" }""")!;

        var made = await AsAdminAsync(harness, Acme, () => User.Create(create, Cancel));
        var update = JsonSerializer.Deserialize<User.UpdateRequest>("""{ "FullName": "Kovács Anna", "Roles": ["admin"], "TenantId": null }""")!;
        await AsAdminAsync(harness, Acme, () => User.Update(made.Id, update, Cancel));

        var stored = await harness.UserAsync("kovacs");
        Assert.Equal("Kovács Anna", stored.FullName);
        Assert.Equal(new[] { Role.User.Name }, stored.Roles);
        Assert.Equal(Acme, stored.TenantId);
        Assert.True((await harness.Accounts.ValidateAsync("kovacs", Password, client: null, Cancel)).Result.Succeeded);
    }

    [Fact]
    public async Task A_typed_password_is_in_no_page_no_log_and_no_refusal()
    {
        const string Weak = "xQ7#";
        const string Strong = "xQ7#wertz-9L";
        var logged = new LoggedLines();
        await using var harness = await AdministeredAsync(services => services.AddLogging(l => l.SetMinimumLevel(LogLevel.Trace).AddProvider(logged)));
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password }, Cancel));

        var pages = await AsAdminAsync(harness, Acme, async () =>
        {
            var page = Rendered.Render(new UserEditPage(kovacs.Id), harness.Services);
            await page.Settled();
            var shown = page.Html;
            await page.On("#password").Change(Weak);
            await page.On("form").Submit();
            await page.Settled();
            page.Shows("open");
            shown += page.Html;
            await page.On("#password").Change(Strong);
            await page.On("form").Submit();
            await page.Settled();
            page.Shows("saved");
            return shown + page.Html;
        });
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => AsAdminAsync(harness, Acme, () => User.Update(kovacs.Id, new() { Password = Weak }, Cancel)));

        Assert.True((await harness.Accounts.ValidateAsync("kovacs", Strong, client: null, Cancel)).Result.Succeeded);
        Assert.NotEmpty(logged.Lines);
        Assert.DoesNotContain(Weak, pages + refused + string.Join('\n', logged.Lines), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_deleted_account_takes_its_sessions_and_another_tenant_s_account_is_not_found()
    {
        await using var harness = await AdministeredAsync();
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password }, Cancel));
        var nagy = await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "nagy", Password = Password }, Cancel));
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
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password, FullName = "Kovács Anna" }, Cancel));

        var (afterTheFirst, afterTheSecond) = await AsAdminAsync(harness, Acme, async () =>
        {
            var page = await UserPageAsync(harness, kovacs.Id);
            await User.Update(kovacs.Id, new() { Name = "kovacs", FullName = "Kovács Anna Mária" }, Cancel);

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
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password, FullName = "Kovács Anna" }, Cancel));

        var stored = await AsAdminAsync(harness, Acme, async () =>
        {
            var page = await UserPageAsync(harness, kovacs.Id);
            await User.Update(kovacs.Id, new() { Name = "kovacs", FullName = "Changed" }, Cancel);
            await User.Update(kovacs.Id, new() { Name = "kovacs", FullName = "Kovács Anna" }, Cancel);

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
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password }, Cancel));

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
    public async Task A_delete_tried_of_a_user_somebody_deleted_already_says_what_the_delete_says()
    {
        await using var harness = await AdministeredAsync();
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password }, Cancel));

        var said = await AsAdminAsync(harness, Acme, async () =>
        {
            var page = await UserPageAsync(harness, kovacs.Id);
            await User.Delete(kovacs.Id, Cancel);

            await page.Click("Try");

            return page.Html;
        });

        Assert.Contains("Someone deleted this in the meantime.", said, StringComparison.Ordinal);
    }

    // The password still empty, the entry cannot be tried yet: the name is told all the same, as its field is left.
    [Fact]
    public async Task A_taken_name_is_told_as_its_field_is_left_and_the_users_own_is_not_taken()
    {
        await using var harness = await AdministeredAsync();
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password }, Cancel));
        await AsAdminAsync(harness, Globex, () => User.Create(new() { Name = "nagy", Password = Password }, Cancel));

        var (taken, freed, own, others) = await AsAdminAsync(harness, Acme, async () =>
        {
            var page = Rendered.Render(new NewUserPage(), harness.Services);
            await page.On("#name").Change("kovacs");
            var asLeft = page.TextOf("#name-error");
            await page.On("#name").Change("szabo");
            var corrected = page.Exists("#name-error");

            var edit = Rendered.Render(new UserEditPage(kovacs.Id), harness.Services);
            await edit.Settled();
            await edit.On("#name").Change("nagy");
            var another = edit.TextOf("#name-error");
            await edit.On("#name").Change("kovacs");
            return (asLeft, corrected, edit.Exists("#name-error"), another);
        });

        Assert.Equal("Another account already signs in with this name.", taken);
        Assert.False(freed);
        Assert.Equal("Another account already signs in with this name.", others);
        Assert.False(own);
    }

    // "Taken" says who has an account: to nobody but those who may manage them, whoever draws the form.
    [Fact]
    public async Task Whoever_may_not_manage_accounts_learns_no_name_from_the_form_nor_who_may_be_deleted()
    {
        await using var harness = await AdministeredAsync();
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password }, Cancel));
        await using var scope = harness.Services.CreateAsyncScope();
        using var work = Db.UseScope(scope.ServiceProvider);
        using var tenant = TenantInFlight.Use(Acme);

        async Task<(bool Taken, bool Free)> Told()
        {
            var page = Rendered.Render(new NewUserPage(), harness.Services);
            await page.On("#name").Change("kovacs");
            var taken = page.Exists("#name-error");
            await page.On("#name").Change("nobody");
            return (taken, page.Exists("#name-error"));
        }

        var signedOut = await Told();
        var triedSignedOut = await Record.ExceptionAsync(() => User.DryRunDelete(kovacs.Id, Cancel));
        (bool, bool) signedIn;
        Exception? triedSignedIn;
        using (Current.UseUser(Guid.Parse(kovacs.Id)))
        {
            signedIn = await Told();
            triedSignedIn = await Record.ExceptionAsync(() => User.DryRunDelete(Guid.NewGuid().ToString(), Cancel));
        }

        Assert.Equal((false, false), signedOut);
        Assert.Equal((false, false), signedIn);
        Assert.IsAssignableFrom<Forbidden>(triedSignedOut);
        Assert.IsAssignableFrom<Forbidden>(triedSignedIn);
    }

    [Fact]
    public async Task A_delete_tried_says_what_would_refuse_it_and_deletes_nobody()
    {
        await using var harness = await AdministeredAsync();
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password }, Cancel));
        var read = await harness.UserAsync("kovacs");
        await AsAdminAsync(harness, Acme, () => User.Update(kovacs.Id, new() { FullName = "Kovács Anna" }, Cancel));

        var free = await AsAdminAsync(harness, Acme, () => User.DryRunDelete(kovacs.Id, Cancel));
        var stale = await AsAdminAsync(harness, Acme, () => User.DryRunDelete(kovacs.Id, read.Version, Cancel));
        var elsewhere = await AsAdminAsync(harness, Globex, () => User.DryRunDelete(kovacs.Id, Cancel));

        Assert.Empty(free);
        Assert.Single(stale);
        Assert.Single(elsewhere);
        Assert.Equal(kovacs.Id, (await harness.UserAsync("kovacs")).Id);
    }

    [Fact]
    public async Task A_signed_in_user_who_is_not_an_administrator_is_forbidden_to_create_one()
    {
        await using var harness = await AdministeredAsync();
        var kovacs = await AsAdminAsync(harness, Acme, () => User.Create(new() { Name = "kovacs", Password = Password }, Cancel));
        await using var scope = harness.Services.CreateAsyncScope();

        Exception? refused;
        using (Db.UseScope(scope.ServiceProvider))
        using (Current.UseUser(Guid.Parse(kovacs.Id)))
        using (TenantInFlight.Use(Acme))
        {
            refused = await Record.ExceptionAsync(() => User.Create(new() { Name = "nagy", Password = Password }, Cancel));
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

    /// <summary>A new user's form.</summary>
    private sealed class NewUserPage : Component
    {
        private readonly User.CreateRequest _model = new();

        protected override Component? Render() =>
            Markup.Form.Model(_model).OnSubmit(static r => User.Create(r))[
                Markup.Input.Bind(() => _model.Name).Id("name"),
                Validation.Message.Template(static messages => Markup.P.Id("name-error")[messages[0]]).For(() => _model.Name),
                Markup.Input.Bind(() => _model.Password).Id("password")
            ];
    }

    /// <summary>A user's form, its password field one that shows what is typed, as a "show password" button makes it.</summary>
    private sealed class UserEditPage(string id) : Component
    {
        private bool _saved;

        private Query<User.UpdateRequest> Model => Query(() => User.UpdateRequest.Of(id));

        protected override Component? Render() =>
            Markup.Form.Model(Model).OnSubmit(Save)[r =>
            [
                Markup.Input.Bind(() => r.Name).Id("name"),
                Validation.Message.Template(static messages => Markup.P.Id("name-error")[messages[0]]).For(() => r.Name),
                Markup.Input.Bind(() => r.Password).Type(InputType.Text).Id("password"),
                Markup.P[_saved ? "saved" : "open"],
            ]];

        private async Task Save(User.UpdateRequest request)
        {
            await User.Update(id, request);
            _saved = true;
        }
    }

    // Every line logged, whatever its level, with its exception as text.
    private sealed class LoggedLines : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Enqueue(formatter(state, exception) + exception);

        public void Dispose()
        {
        }
    }

    /// <summary>One user as an administrator's page shows them, with a Delete.</summary>
    private sealed class UserPage(string id) : Component
    {
        private string? _name;
        private string? _tried;

        protected override async Task OnMount() => _name = (await User.Find(id)).FullName;

        protected override Component? Render() =>
            Markup.Div[
                Markup.P[_name ?? "no name"],
                Markup.P[_tried],
                Markup.Button.OnClick(() => User.Delete(id))["Delete"],
                Markup.Button.OnClick(async () => { _tried = string.Join(' ', (await User.DryRunDelete(id)).Select(static f => f.Message)); })["Try"]
            ];
    }
}
